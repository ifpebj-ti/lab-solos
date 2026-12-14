// Coleta retroativa de gargalos da T008 (CA-007, issue #560): carga `products` no Grafana de producao.
//
// Nao rode este arquivo diretamente: use Invoke-T008Bottlenecks.ps1, que abre o tunel SSH ao Grafana,
// valida o ambiente e passa a configuracao por variaveis de ambiente do processo.
//
// Variaveis lidas (as duas primeiras sao segredos; nunca sao impressas nem gravadas):
//   GRAFANA_ADMIN_USER, GRAFANA_ADMIN_PASSWORD
//   T008_GRAFANA_URL   ex.: http://127.0.0.1:13000
//   T008_OUTPUT_DIR    pasta de saida (JSON agregado e PNG)
//   T008_START_UTC, T008_END_UTC   janela total, ex.: 2026-12-14T12:14:00Z
//
// Saida: somente agregados (contagens, minimos, maximos, medias, percentis e um trace_id). Nenhum
// corpo de log, e-mail, token ou dado de usuario e lido ou gravado. Traces ja saem do backend sem
// url/query/ids (collector), e aqui so se usam rota, status e duracao.

import { createRequire } from 'node:module';
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const here = path.dirname(fileURLToPath(import.meta.url));
const repoRoot = path.resolve(here, '../../..');
const frontendRequire = createRequire(path.join(repoRoot, 'frontend', 'package.json'));

function fail(message) {
  console.error(`ERRO: ${message}`);
  process.exit(1);
}

function log(message) {
  console.log(`[t008] ${message}`);
}

let chromium;
try {
  ({ chromium } = frontendRequire('@playwright/test'));
} catch {
  fail('Playwright nao encontrado. Rode `npm ci` em frontend/ e `npx playwright install chromium`.');
}

const env = (name) => process.env[name] ?? '';
const missing = [
  'GRAFANA_ADMIN_USER',
  'GRAFANA_ADMIN_PASSWORD',
  'T008_GRAFANA_URL',
  'T008_OUTPUT_DIR',
  'T008_START_UTC',
  'T008_END_UTC',
].filter((name) => !env(name));
if (missing.length > 0) fail(`Variaveis ausentes: ${missing.join(', ')}.`);

const grafanaUrl = env('T008_GRAFANA_URL').replace(/\/+$/, '');
const outputDir = env('T008_OUTPUT_DIR');
const startMs = Date.parse(env('T008_START_UTC'));
const endMs = Date.parse(env('T008_END_UTC'));
if (!Number.isFinite(startMs) || !Number.isFinite(endMs) || endMs <= startMs) {
  fail('Janela invalida: confira T008_START_UTC e T008_END_UTC.');
}
const viewport = { width: 1600, height: 1100 };
const stepTimeout = 60_000;
const stepSeconds = 15; // igual ao scrape_interval do Prometheus
const dashboardUid = 'labon-operations'; // "LabOn — Operação"

// Sub-janelas da execucao `products` de 2026-12-14 (evidencias/T008.md). Sobrescreva com T008_WINDOWS
// (JSON: [{"nome":"1 VU","inicio":"...Z","fim":"...Z"}]) se precisar.
const defaultWindows = [
  { nome: 'antes (linha de base)', inicio: '2026-12-14T12:14:00Z', fim: '2026-12-14T12:15:04Z' },
  { nome: '1 VU', inicio: '2026-12-14T12:15:04Z', fim: '2026-12-14T12:16:11Z' },
  { nome: '3 VUs', inicio: '2026-12-14T12:16:11Z', fim: '2026-12-14T12:17:12Z' },
  { nome: '5 VUs', inicio: '2026-12-14T12:17:12Z', fim: '2026-12-14T12:18:13Z' },
  { nome: 'depois (recuperacao)', inicio: '2026-12-14T12:18:13Z', fim: '2026-12-14T12:19:30Z' },
];
let windows = defaultWindows;
if (env('T008_WINDOWS')) {
  try {
    windows = JSON.parse(env('T008_WINDOWS'));
  } catch {
    fail('T008_WINDOWS nao e um JSON valido.');
  }
}
windows = windows.map((w) => ({ nome: String(w.nome), startMs: Date.parse(w.inicio), endMs: Date.parse(w.fim) }));
if (windows.some((w) => !Number.isFinite(w.startMs) || !Number.isFinite(w.endMs))) {
  fail('Sub-janela com data invalida.');
}

fs.mkdirSync(outputDir, { recursive: true });
const outFile = (name) => path.join(outputDir, name);

const basicAuth = `Basic ${Buffer.from(
  `${env('GRAFANA_ADMIN_USER')}:${env('GRAFANA_ADMIN_PASSWORD')}`,
).toString('base64')}`;

// Erros nunca incluem corpo de resposta nem URL completa (a consulta pode conter so rota/servico, mas
// mantemos a regra de nao ecoar nada vindo do servidor).
async function grafanaGet(apiPath) {
  const response = await fetch(`${grafanaUrl}${apiPath}`, {
    headers: { Authorization: basicAuth },
    signal: AbortSignal.timeout(60_000),
  });
  if (!response.ok) throw new Error(`HTTP ${response.status}`);
  return response.json();
}

const iso = (ms) => new Date(ms).toISOString().replace('.000Z', 'Z');
const round = (value, digits = 3) => (Number.isFinite(value) ? Number(value.toFixed(digits)) : null);

// ---------- Prometheus ----------
const productsRoute = '.*[Pp]rodut.*'; // rota real: api/Produtos (ProdutosController)

const promQueries = [
  { id: 'cpu_host_pct', titulo: 'CPU ocupada do host (%)', unidade: '%',
    expr: '100 * (1 - avg(rate(node_cpu_seconds_total{mode="idle"}[1m])))' },
  { id: 'cpu_host_iowait_pct', titulo: 'CPU em iowait no host (%)', unidade: '%',
    expr: '100 * avg(rate(node_cpu_seconds_total{mode="iowait"}[1m]))' },
  { id: 'mem_disponivel_host_pct', titulo: 'Memoria disponivel do host (%)', unidade: '%',
    expr: '100 * node_memory_MemAvailable_bytes / node_memory_MemTotal_bytes' },
  { id: 'load1_host', titulo: 'Load average 1 min do host', unidade: '',
    expr: 'node_load1' },
  { id: 'disco_ocupado_pct', titulo: 'Disco ocupado (io_time, %)', unidade: '%',
    expr: '100 * max(rate(node_disk_io_time_seconds_total[1m]))' },
  { id: 'rede_rx_bytes_s', titulo: 'Rede recebida no host (bytes/s)', unidade: 'B/s',
    expr: 'sum(rate(node_network_receive_bytes_total{device!~"lo|docker.*|veth.*|br-.*"}[1m]))' },
  { id: 'req_s_products', titulo: 'Requisicoes/s na rota Produtos', unidade: 'req/s',
    expr: `sum by (http_route) (rate(labon_http_requests_total{http_route=~"${productsRoute}"}[1m]))` },
  { id: 'req_s_total_backend', titulo: 'Requisicoes/s no backend (todas as rotas)', unidade: 'req/s',
    expr: 'sum(rate(labon_http_requests_total[1m]))' },
  { id: 'p95_products_s', titulo: 'Latencia p95 na rota Produtos (s)', unidade: 's',
    expr: `histogram_quantile(0.95, sum by (le, http_route) (rate(labon_http_duration_seconds_bucket{http_route=~"${productsRoute}"}[1m])))` },
  { id: 'p99_products_s', titulo: 'Latencia p99 na rota Produtos (s)', unidade: 's',
    expr: `histogram_quantile(0.99, sum by (le, http_route) (rate(labon_http_duration_seconds_bucket{http_route=~"${productsRoute}"}[1m])))` },
  { id: 'p95_backend_s', titulo: 'Latencia p95 do backend (todas as rotas, s)', unidade: 's',
    expr: 'histogram_quantile(0.95, sum by (le) (rate(labon_http_duration_seconds_bucket[1m])))' },
  { id: 'erros_5xx_s', titulo: 'Respostas 5xx/s no backend', unidade: 'req/s',
    expr: 'sum(rate(labon_http_requests_total{http_response_status_code=~"5.."}[1m]))' },
  { id: 'req_s_products_por_status', titulo: 'Requisicoes/s na rota Produtos por status', unidade: 'req/s',
    expr: `sum by (http_response_status_code) (rate(labon_http_requests_total{http_route=~"${productsRoute}"}[1m]))` },
  { id: 'httpcheck_status_2xx', titulo: 'httpcheck_status (2xx; 1 = API respondendo)', unidade: '',
    expr: 'max by (http_status_class) (httpcheck_status{http_status_class="2xx"})' },
  { id: 'httpcheck_duracao_ms', titulo: 'httpcheck: duracao da sonda (ms)', unidade: 'ms',
    expr: 'max(httpcheck_duration)' },
  // Metricas de contêiner: o stack nao tem cAdvisor; a sonda confirma isso em vez de supor.
  { id: 'container_mem_bytes', titulo: 'Memoria por contêiner (cAdvisor)', unidade: 'B',
    expr: 'container_memory_working_set_bytes{name=~".*(backend|db).*"}', opcional: true },
  { id: 'container_cpu_s', titulo: 'CPU por contêiner (cAdvisor)', unidade: 'cores',
    expr: 'rate(container_cpu_usage_seconds_total{name=~".*(backend|db).*"}[1m])', opcional: true },
];

function seriesLabel(metric) {
  // So rotulos de baixa cardinalidade e sem dado pessoal.
  const allowed = ['http_route', 'http_response_status_code', 'http_status_class', 'name'];
  const parts = allowed.filter((key) => metric?.[key] !== undefined).map((key) => `${key}=${metric[key]}`);
  return parts.length > 0 ? parts.join(',') : 'total';
}

function stats(values) {
  const finite = values.filter((v) => Number.isFinite(v));
  if (finite.length === 0) return null;
  const sum = finite.reduce((acc, v) => acc + v, 0);
  return {
    amostras: finite.length,
    min: round(Math.min(...finite), 4),
    max: round(Math.max(...finite), 4),
    media: round(sum / finite.length, 4),
  };
}

async function promRange(expr) {
  const params = new URLSearchParams({
    query: expr,
    start: String(startMs / 1000),
    end: String(endMs / 1000),
    step: String(stepSeconds),
  });
  const result = await grafanaGet(
    `/api/datasources/proxy/uid/labon-prometheus/api/v1/query_range?${params.toString()}`,
  );
  if (result?.status !== 'success') throw new Error('resposta sem sucesso');
  return result.data?.result ?? [];
}

async function collectPrometheus() {
  const out = {};
  for (const q of promQueries) {
    try {
      const result = await promRange(q.expr);
      if (result.length === 0) {
        out[q.id] = { titulo: q.titulo, unidade: q.unidade, consulta: q.expr, disponivel: false, series: [] };
        continue;
      }
      const series = result.map((serie) => {
        const points = (serie.values ?? []).map(([t, v]) => [Number(t) * 1000, Number(v)]);
        const porJanela = {};
        for (const w of windows) {
          const inWindow = points.filter(([t]) => t >= w.startMs && t < w.endMs).map(([, v]) => v);
          porJanela[w.nome] = stats(inWindow);
        }
        return {
          serie: seriesLabel(serie.metric),
          janela_total: stats(points.map(([, v]) => v)),
          por_janela: porJanela,
        };
      });
      out[q.id] = { titulo: q.titulo, unidade: q.unidade, consulta: q.expr, disponivel: true, series };
    } catch (error) {
      out[q.id] = { titulo: q.titulo, unidade: q.unidade, consulta: q.expr, disponivel: false, erro: error.message };
    }
  }
  return out;
}

// ---------- Tempo ----------
function percentile(sortedAsc, p) {
  if (sortedAsc.length === 0) return null;
  const index = Math.min(sortedAsc.length - 1, Math.ceil(p * sortedAsc.length) - 1);
  return sortedAsc[Math.max(0, index)];
}

function durationStats(items) {
  if (items.length === 0) return { traces: 0 };
  const sorted = items.map((t) => t.durationMs).sort((a, b) => a - b);
  return {
    traces: items.length,
    duracao_ms_p50: round(percentile(sorted, 0.5), 2),
    duracao_ms_p95: round(percentile(sorted, 0.95), 2),
    duracao_ms_max: round(sorted[sorted.length - 1], 2),
  };
}

async function tempoSearch(traceql) {
  const params = new URLSearchParams({
    q: traceql,
    start: String(Math.floor(startMs / 1000)),
    end: String(Math.ceil(endMs / 1000)),
    limit: '2000',
  });
  const result = await grafanaGet(`/api/datasources/proxy/uid/labon-tempo/api/search?${params.toString()}`);
  return result?.traces ?? [];
}

async function collectTempo() {
  const base = 'resource.service.name = "labon-backend" && name = "http.request"';
  const productsQuery = `{ ${base} && span.http.route =~ "${productsRoute}" }`;
  const errorQuery = `{ ${base} && span.http.route =~ "${productsRoute}" && span.http.response.status_code >= 500 }`;
  const out = { consulta_traceql: productsQuery, disponivel: false };
  try {
    const traces = (await tempoSearch(productsQuery)).map((t) => ({
      traceId: String(t.traceID ?? '').toLowerCase(),
      durationMs: Number(t.durationMs ?? 0),
      startMs: Math.floor(Number(t.startTimeUnixNano ?? 0) / 1e6),
    }));
    out.disponivel = true;
    out.limite_atingido = traces.length >= 2000;
    out.total = durationStats(traces);
    out.por_janela = {};
    for (const w of windows) {
      out.por_janela[w.nome] = durationStats(traces.filter((t) => t.startMs >= w.startMs && t.startMs < w.endMs));
    }
    const slowest = traces
      .filter((t) => /^[0-9a-f]{32}$/.test(t.traceId))
      .sort((a, b) => b.durationMs - a.durationMs)[0];
    out.trace_mais_lento = slowest
      ? { trace_id: slowest.traceId, duracao_ms: round(slowest.durationMs, 2), inicio_utc: iso(slowest.startMs) }
      : null;
  } catch (error) {
    out.erro = error.message;
  }
  try {
    out.traces_5xx = { consulta_traceql: errorQuery, total: (await tempoSearch(errorQuery)).length };
  } catch (error) {
    out.traces_5xx = { consulta_traceql: errorQuery, erro: error.message };
  }
  return out;
}

// ---------- Loki ----------
// Apenas contagens (count_over_time); o texto das linhas nao e lido.
async function lokiCount(selector) {
  const seconds = Math.ceil((endMs - startMs) / 1000);
  const params = new URLSearchParams({
    query: `sum(count_over_time(${selector} [${seconds}s]))`,
    time: String(endMs * 1_000_000),
  });
  const result = await grafanaGet(`/api/datasources/proxy/uid/labon-loki/loki/api/v1/query?${params.toString()}`);
  const value = result?.data?.result?.[0]?.value?.[1];
  return value === undefined ? 0 : Number(value);
}

async function collectLoki() {
  const base = '{service_name="labon-backend"}';
  const consultas = {
    linhas_total: base,
    linhas_erro: `${base} | detected_level=~"(?i)error|fatal|critical"`,
    linhas_warn: `${base} | detected_level=~"(?i)warn.*"`,
  };
  const out = { janela: { inicio_utc: iso(startMs), fim_utc: iso(endMs) } };
  for (const [key, selector] of Object.entries(consultas)) {
    try {
      out[key] = await lokiCount(selector);
    } catch (error) {
      out[key] = { erro: error.message };
    }
  }
  out.consultas_logql = consultas;
  return out;
}

// ---------- Playwright ----------
async function step(label, action) {
  try {
    return await action();
  } catch (error) {
    const reason = error instanceof Error ? error.message.split('\n')[0] : 'falha desconhecida';
    throw new Error(`${label}: ${reason}`);
  }
}

async function grafanaLogin(page) {
  await page.goto(`${grafanaUrl}/login`, { waitUntil: 'domcontentloaded' });
  await page.locator('input[name="user"]').fill(env('GRAFANA_ADMIN_USER'));
  await page.locator('input[name="password"]').fill(env('GRAFANA_ADMIN_PASSWORD'));
  await page.locator('input[name="password"]').press('Enter');
  await page.waitForURL((url) => !url.pathname.startsWith('/login'), { timeout: stepTimeout });
  const skip = page.getByRole('button', { name: /^(skip|pular)$/i });
  if (await skip.isVisible().catch(() => false)) await skip.click();
}

function exploreUrl(query) {
  const panes = {
    a: {
      datasource: 'labon-tempo',
      queries: [{ refId: 'A', datasource: { type: 'tempo', uid: 'labon-tempo' }, ...query }],
      range: { from: String(startMs), to: String(endMs) },
    },
  };
  return `${grafanaUrl}/explore?schemaVersion=1&orgId=1&panes=${encodeURIComponent(JSON.stringify(panes))}`;
}

async function screenshots(browser, slowestTraceId) {
  const saved = [];
  const context = await browser.newContext({ viewport });
  context.setDefaultTimeout(stepTimeout);
  const page = await context.newPage();
  try {
    await step('login no Grafana', () => grafanaLogin(page));

    await step('dashboard LabOn — Operação', async () => {
      await page.goto(
        `${grafanaUrl}/d/${dashboardUid}?orgId=1&from=${startMs}&to=${endMs}&kiosk`,
        { waitUntil: 'domcontentloaded' },
      );
      await page.waitForLoadState('networkidle').catch(() => undefined);
      await page.waitForTimeout(6000); // paineis carregam depois do networkidle
      const name = 'T008-gargalos-dashboard-operacao.png';
      await page.screenshot({ path: outFile(name), fullPage: true });
      saved.push(name);
      log(`salvo ${name}`);
    });

    if (slowestTraceId) {
      await step('trace mais lento no Tempo', async () => {
        await page.goto(exploreUrl({ queryType: 'traceql', query: slowestTraceId }), {
          waitUntil: 'domcontentloaded',
        });
        await page.getByText(/labon-backend/i).first().waitFor({ timeout: stepTimeout });
        await page.waitForLoadState('networkidle').catch(() => undefined);
        await page.waitForTimeout(2000);
        const name = 'T008-gargalos-trace-mais-lento.png';
        await page.screenshot({ path: outFile(name), fullPage: false });
        saved.push(name);
        log(`salvo ${name}`);
      });
    }
  } finally {
    await context.close();
  }
  return saved;
}

// ---------- Resumo ----------
function fmt(stat, scale = 1, digits = 1) {
  if (!stat) return 'sem dados';
  const f = (v) => (v * scale).toFixed(digits);
  return `min ${f(stat.min)} / media ${f(stat.media)} / max ${f(stat.max)}`;
}

function printSummary(report) {
  console.log('');
  console.log(`== Gargalos da carga products (${report.janela.inicio_utc} a ${report.janela.fim_utc}) ==`);
  for (const w of windows) {
    console.log(`-- ${w.nome} (${iso(w.startMs)} a ${iso(w.endMs)})`);
    const pick = (id) => report.prometheus[id]?.series?.[0]?.por_janela?.[w.nome];
    console.log(`   CPU host %: ${fmt(pick('cpu_host_pct'))}`);
    console.log(`   Memoria disponivel %: ${fmt(pick('mem_disponivel_host_pct'))}`);
    console.log(`   Load 1 min: ${fmt(pick('load1_host'), 1, 2)}`);
    console.log(`   Req/s Produtos: ${fmt(pick('req_s_products'), 1, 2)}`);
    console.log(`   p95 Produtos (ms): ${fmt(pick('p95_products_s'), 1000)}`);
    console.log(`   p99 Produtos (ms): ${fmt(pick('p99_products_s'), 1000)}`);
    console.log(`   5xx/s: ${fmt(pick('erros_5xx_s'), 1, 3)}`);
    const t = report.tempo.por_janela?.[w.nome];
    if (t) console.log(`   Traces Produtos: ${t.traces}${t.traces ? `, p95 ${t.duracao_ms_p95} ms, max ${t.duracao_ms_max} ms` : ''}`);
  }
  const indisponiveis = Object.entries(report.prometheus)
    .filter(([, v]) => !v.disponivel)
    .map(([id, v]) => `${id}${v.erro ? ` (${v.erro})` : ''}`);
  console.log(`Metricas sem dados: ${indisponiveis.length ? indisponiveis.join(', ') : 'nenhuma'}`);
  if (report.tempo.disponivel) {
    console.log(`Tempo: ${report.tempo.total.traces} traces de Produtos; p95 ${report.tempo.total.duracao_ms_p95 ?? '-'} ms; max ${report.tempo.total.duracao_ms_max ?? '-'} ms; 5xx ${report.tempo.traces_5xx.total ?? 'n/d'}`);
    if (report.tempo.trace_mais_lento) {
      console.log(`Trace mais lento: ${report.tempo.trace_mais_lento.trace_id} (${report.tempo.trace_mais_lento.duracao_ms} ms)`);
    }
  } else {
    console.log(`Tempo indisponivel: ${report.tempo.erro}`);
  }
  console.log(`Loki (labon-backend): ${JSON.stringify({ total: report.loki.linhas_total, erro: report.loki.linhas_erro, warn: report.loki.linhas_warn })}`);
}

// Esquema estrito para o JSON de evidencia: so numeros finitos, booleanos, null e strings curtas
// de um alfabeto seguro. Qualquer outra coisa vinda das APIs vira null, para que nada alem de
// agregados chegue ao disco (CodeQL js/http-to-file-access).
const SAFE_STRING = /^[A-Za-z0-9 _.:,;%()!&?\-\/\[\]{}=~*|"'+<>\u00C0-\u00FF]{0,300}$/;
const SAFE_KEY = /^[A-Za-z0-9 _.:()\-\u00C0-\u00FF]{1,64}$/;
function toSafeEvidence(value, depth = 0) {
  if (depth > 8 || value === null || value === undefined) return null;
  if (typeof value === 'number') return Number.isFinite(value) ? Number(value.toFixed(4)) : null;
  if (typeof value === 'boolean') return value === true;
  if (typeof value === 'string') return SAFE_STRING.test(value) ? String(value) : null;
  if (Array.isArray(value)) return value.slice(0, 200).map((item) => toSafeEvidence(item, depth + 1));
  if (typeof value === 'object') {
    const out = {};
    for (const [key, item] of Object.entries(value)) {
      if (SAFE_KEY.test(key)) out[key] = toSafeEvidence(item, depth + 1);
    }
    return out;
  }
  return null;
}

let failed = false;
try {
  const prometheus = await collectPrometheus();
  log('Prometheus consultado');
  const tempo = await collectTempo();
  log('Tempo consultado');
  const loki = await collectLoki();
  log('Loki consultado');

  const report = {
    gerado_em_utc: iso(Date.now()),
    janela: { inicio_utc: iso(startMs), fim_utc: iso(endMs) },
    sub_janelas: windows.map((w) => ({ nome: w.nome, inicio_utc: iso(w.startMs), fim_utc: iso(w.endMs) })),
    observacoes: [
      'Somente agregados; nenhum dado de usuario, corpo de log ou token foi lido ou gravado.',
      'Rota consultada: api/Produtos (http_route casa com .*[Pp]rodut.*).',
      'Metricas de contêiner exigem cAdvisor, que o stack de observabilidade nao tem; ver prometheus.container_*.disponivel.',
      'Rotas do backend usam rate[1m] sobre scrape de 15 s; sub-janelas curtas tem poucas amostras.',
    ],
    prometheus,
    tempo,
    loki,
  };
  fs.writeFileSync(outFile('t008-gargalos.json'), `${JSON.stringify(toSafeEvidence(report), null, 2)}\n`, 'utf8');
  log('salvo t008-gargalos.json');
  printSummary(report);

  const browser = await chromium.launch({ headless: true }).catch(() => {
    fail('Nao foi possivel iniciar o Chromium. Rode `npx playwright install chromium` em frontend/.');
  });
  try {
    await screenshots(browser, tempo.trace_mais_lento?.trace_id ?? '');
  } catch (error) {
    failed = true;
    console.error(`ERRO (capturas): ${error.message}`);
  } finally {
    await browser.close();
  }
} catch (error) {
  failed = true;
  console.error(`ERRO: ${error.message}`);
}

process.exit(failed ? 1 : 0);
