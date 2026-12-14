// Capturas sanitizadas da T007 (issue #558): Grafana e Portainer da producao.
//
// Nao rode este arquivo diretamente: use Invoke-T007Captures.ps1, que abre o tunel SSH,
// valida o ambiente e passa a configuracao por variaveis de ambiente do processo.
//
// Variaveis lidas (as quatro primeiras sao segredos; nunca sao impressas nem gravadas):
//   GRAFANA_ADMIN_USER, GRAFANA_ADMIN_PASSWORD, PORTAINER_ADMIN_USER, PORTAINER_ADMIN_PASSWORD
//   T007_GRAFANA_URL     ex.: http://127.0.0.1:13000
//   T007_PORTAINER_URL   ex.: https://127.0.0.1:19443 (certificado autoassinado)
//   T007_OUTPUT_DIR      pasta de saida dos PNG
//   T007_TRACE_ID        opcional; sem ele o script descobre um trace_id recente nos logs do backend
//
// Playwright vem do frontend (devDependency @playwright/test): `npm ci` em frontend/ e
// `npx playwright install chromium`.

import { createRequire } from 'node:module';
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const here = path.dirname(fileURLToPath(import.meta.url));
const repoRoot = path.resolve(here, '../../..');
const frontendRequire = createRequire(path.join(repoRoot, 'frontend', 'package.json'));

let chromium;
try {
  ({ chromium } = frontendRequire('@playwright/test'));
} catch {
  fail('Playwright nao encontrado. Rode `npm ci` em frontend/ e `npx playwright install chromium`.');
}

const env = (name) => process.env[name] ?? '';
const required = [
  'GRAFANA_ADMIN_USER',
  'GRAFANA_ADMIN_PASSWORD',
  'PORTAINER_ADMIN_USER',
  'PORTAINER_ADMIN_PASSWORD',
  'T007_GRAFANA_URL',
  'T007_PORTAINER_URL',
  'T007_OUTPUT_DIR',
];
const missing = required.filter((name) => !env(name));
if (missing.length > 0) {
  fail(`Variaveis ausentes: ${missing.join(', ')}.`);
}

const grafanaUrl = env('T007_GRAFANA_URL').replace(/\/+$/, '');
const portainerUrl = env('T007_PORTAINER_URL').replace(/\/+$/, '');
const outputDir = env('T007_OUTPUT_DIR');
const requestedTraceId = env('T007_TRACE_ID').trim().toLowerCase();
const viewport = { width: 1600, height: 1000 };
const stepTimeout = 60_000;

fs.mkdirSync(outputDir, { recursive: true });

// Mensagens de erro nunca incluem corpo de resposta, URL com credencial nem valores de ambiente.
function fail(message) {
  console.error(`ERRO: ${message}`);
  process.exit(1);
}

function log(message) {
  console.log(`[t007] ${message}`);
}

function outFile(name) {
  return path.join(outputDir, name);
}

async function step(label, action) {
  try {
    return await action();
  } catch (error) {
    const reason = error instanceof Error ? error.message.split('\n')[0] : 'falha desconhecida';
    // O primeiro trecho da mensagem do Playwright descreve o seletor, nunca o valor digitado.
    throw new Error(`${label}: ${reason}`);
  }
}

const basicAuth = `Basic ${Buffer.from(
  `${env('GRAFANA_ADMIN_USER')}:${env('GRAFANA_ADMIN_PASSWORD')}`,
).toString('base64')}`;

async function grafanaApi(apiPath) {
  const response = await fetch(`${grafanaUrl}${apiPath}`, {
    headers: { Authorization: basicAuth },
    signal: AbortSignal.timeout(30_000),
  });
  if (!response.ok) {
    throw new Error(`GET ${apiPath.split('?')[0]} respondeu HTTP ${response.status}`);
  }
  return response.json();
}

function lokiRange(hours) {
  const end = Date.now();
  const start = end - hours * 3_600_000;
  return `start=${start}000000&end=${end}000000`;
}

async function lokiQuery(expr, hours, limit) {
  const query = encodeURIComponent(expr);
  const result = await grafanaApi(
    `/api/datasources/proxy/uid/labon-loki/loki/api/v1/query_range?query=${query}&limit=${limit}&direction=backward&${lokiRange(hours)}`,
  );
  return result?.data?.result ?? [];
}

const traceIdPattern = /^[0-9a-f]{32}$/;

function traceIdsFrom(streams) {
  const found = [];
  for (const stream of streams) {
    const fromLabels = stream.stream?.trace_id;
    if (typeof fromLabels === 'string' && traceIdPattern.test(fromLabels)) found.push(fromLabels);
    for (const entry of stream.values ?? []) {
      const metadata = entry[2]?.structuredMetadata?.trace_id;
      if (typeof metadata === 'string' && traceIdPattern.test(metadata)) found.push(metadata);
      const match = /trace_id[=":\s]+([0-9a-f]{32})/i.exec(entry[1] ?? '');
      if (match) found.push(match[1].toLowerCase());
    }
  }
  return [...new Set(found)];
}

async function traceExistsInTempo(traceId) {
  const response = await fetch(
    `${grafanaUrl}/api/datasources/proxy/uid/labon-tempo/api/traces/${traceId}`,
    { headers: { Authorization: basicAuth }, signal: AbortSignal.timeout(30_000) },
  );
  return response.ok;
}

// Descobre um trace_id recente do backend que tambem exista no Tempo.
async function discoverTraceId() {
  for (const hours of [1, 6, 24]) {
    const streams = await lokiQuery('{service_name="labon-backend"}', hours, 500);
    for (const candidate of traceIdsFrom(streams).slice(0, 30)) {
      if (await traceExistsInTempo(candidate)) return candidate;
    }
  }
  throw new Error('nenhum trace_id recente do labon-backend foi encontrado no Loki e no Tempo');
}

// Escolhe a forma da consulta que realmente devolve linhas (metadata estruturada ou texto).
async function pickLokiExpr(traceId) {
  const candidates = [
    `{service_name="labon-backend"} | trace_id="${traceId}"`,
    `{service_name="labon-backend"} |= "${traceId}"`,
  ];
  for (const expr of candidates) {
    const streams = await lokiQuery(expr, 24, 20);
    if (streams.some((stream) => (stream.values ?? []).length > 0)) return expr;
  }
  throw new Error('o Loki nao devolveu linhas para o trace_id informado');
}

function exploreUrl(datasourceUid, datasourceType, query, from = 'now-6h') {
  const panes = {
    a: {
      datasource: datasourceUid,
      queries: [
        { refId: 'A', datasource: { type: datasourceType, uid: datasourceUid }, ...query },
      ],
      range: { from, to: 'now' },
    },
  };
  return `${grafanaUrl}/explore?schemaVersion=1&orgId=1&panes=${encodeURIComponent(JSON.stringify(panes))}`;
}

async function grafanaLogin(page) {
  await page.goto(`${grafanaUrl}/login`, { waitUntil: 'domcontentloaded' });
  await page.locator('input[name="user"]').fill(env('GRAFANA_ADMIN_USER'));
  await page.locator('input[name="password"]').fill(env('GRAFANA_ADMIN_PASSWORD'));
  await page.locator('input[name="password"]').press('Enter');
  await page.waitForURL((url) => !url.pathname.startsWith('/login'), { timeout: stepTimeout });
  // Desfaz o aviso de troca de senha, se houver, sem alterar nada.
  const skip = page.getByRole('button', { name: /^(skip|pular)$/i });
  if (await skip.isVisible().catch(() => false)) await skip.click();
}

async function capture(page, name) {
  await page.waitForTimeout(1500);
  await page.screenshot({ path: outFile(name), fullPage: false });
  log(`salvo ${name}`);
}

async function grafanaCaptures(browser) {
  const context = await browser.newContext({ viewport });
  context.setDefaultTimeout(stepTimeout);
  const page = await context.newPage();
  try {
    await step('login no Grafana', () => grafanaLogin(page));

    await step('lista de regras de alerta', async () => {
      await page.goto(`${grafanaUrl}/alerting/list`, { waitUntil: 'domcontentloaded' });
      await page.getByText('labon-disponibilidade').first().waitFor({ timeout: stepTimeout });
      // Expande o grupo para exibir as quatro regras.
      const group = page.getByText('labon-disponibilidade').first();
      await group.click().catch(() => undefined);
      await page.getByText('API indisponível').first().waitFor({ timeout: stepTimeout });
      await page.waitForLoadState('networkidle').catch(() => undefined);
      await capture(page, 'T007-01-grafana-regras-de-alerta.png');
    });

    const traceId = requestedTraceId || (await step('descoberta do trace_id', discoverTraceId));
    if (!traceIdPattern.test(traceId)) {
      throw new Error('trace_id deve ter 32 caracteres hexadecimais');
    }
    log(`trace_id usado: ${traceId}`);

    const expr = await step('consulta ao Loki', () => pickLokiExpr(traceId));
    await step('Explore do Loki por trace_id', async () => {
      await page.goto(exploreUrl('labon-loki', 'loki', { expr, queryType: 'range' }), {
        waitUntil: 'domcontentloaded',
      });
      await page.getByText(traceId.slice(0, 16)).first().waitFor({ timeout: stepTimeout });
      await page.waitForLoadState('networkidle').catch(() => undefined);
      await capture(page, 'T007-02-grafana-loki-explore-trace-id.png');
    });

    await step('trace correlacionado no Tempo', async () => {
      await page.goto(
        exploreUrl('labon-tempo', 'tempo', { queryType: 'traceql', query: traceId }),
        { waitUntil: 'domcontentloaded' },
      );
      await page.getByText(/labon-backend/i).first().waitFor({ timeout: stepTimeout });
      await page.waitForLoadState('networkidle').catch(() => undefined);
      await capture(page, 'T007-03-grafana-tempo-trace.png');
    });
  } finally {
    await context.close();
  }
}

async function portainerCaptures(browser) {
  const context = await browser.newContext({ viewport, ignoreHTTPSErrors: true });
  context.setDefaultTimeout(stepTimeout);
  const page = await context.newPage();
  try {
    await step('login no Portainer', async () => {
      await page.goto(`${portainerUrl}/`, { waitUntil: 'domcontentloaded' });
      await page.locator('#username').fill(env('PORTAINER_ADMIN_USER'));
      await page.locator('#password').fill(env('PORTAINER_ADMIN_PASSWORD'));
      await page.locator('#password').press('Enter');
      await page.waitForURL((url) => !url.hash.startsWith('#!/auth'), { timeout: stepTimeout });
    });

    await step('lista de contêineres do Portainer', async () => {
      // O ambiente local do Docker tem id variavel: pergunta a API com a sessao do navegador.
      const endpointId = await page.evaluate(async () => {
        const raw = window.localStorage.getItem('portainer.JWT');
        const headers = raw ? { Authorization: `Bearer ${JSON.parse(raw)}` } : {};
        const response = await fetch('/api/endpoints', { headers, credentials: 'include' });
        if (!response.ok) return null;
        const endpoints = await response.json();
        return endpoints.length > 0 ? endpoints[0].Id : null;
      });
      if (endpointId === null) throw new Error('nenhum ambiente Docker encontrado no Portainer');
      await page.goto(`${portainerUrl}/#!/${endpointId}/docker/containers`, {
        waitUntil: 'domcontentloaded',
      });
      await page.getByText(/labon-backend-1/).first().waitFor({ timeout: stepTimeout });
      await page.waitForLoadState('networkidle').catch(() => undefined);
      await capture(page, 'T007-04-portainer-containers.png');
    });
  } finally {
    await context.close();
  }
}

const browser = await chromium.launch({ headless: true }).catch(() => {
  fail('Nao foi possivel iniciar o Chromium. Rode `npx playwright install chromium` em frontend/.');
});

let failed = false;
try {
  await grafanaCaptures(browser).catch((error) => {
    failed = true;
    console.error(`ERRO (Grafana): ${error.message}`);
  });
  await portainerCaptures(browser).catch((error) => {
    failed = true;
    console.error(`ERRO (Portainer): ${error.message}`);
  });
} finally {
  await browser.close();
}

process.exit(failed ? 1 : 0);
