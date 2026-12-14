import http from 'k6/http';
import { sleep } from 'k6';
import { configure, summarize, latencyThresholds, SUMMARY_TREND_STATS } from './config.js';

const config = configure(__ENV);

export const options = {
  scenarios: {
    [config.scenario]: {
      executor: 'constant-vus',
      vus: config.vus,
      duration: `${config.seconds}s`,
      gracefulStop: '0s',
    },
  },
  thresholds: {
    http_req_failed: [{ threshold: 'rate<0.05', abortOnFail: true, delayAbortEval: '5s' }],
    ...latencyThresholds(config),
  },
  summaryTrendStats: SUMMARY_TREND_STATS,
  systemTags: ['status', 'scenario', 'method', 'name', 'error_code', 'expected_response'],
  discardResponseBodies: true,
};

// 3xx também é erro: nunca seguir redirecionamento com credencial.
http.setResponseCallback(http.expectedStatuses({ min: 200, max: 299 }));

export default function () {
  const path = config.scenario === 'products' ? '/api/Produtos?pagina=1&tamanhoPagina=10' : '/api/System/health';
  const headers = config.scenario === 'products' ? { Authorization: `Bearer ${config.token}` } : {};
  http.get(`${config.origin}${path}`, {
    headers,
    redirects: 0,
    timeout: '5s',
    responseType: 'none',
    tags: { name: config.scenario },
  });
  sleep(1);
}

// Somente agregados explícitos: não escrever URL, cabeçalhos, resposta ou variáveis.
export function handleSummary(data) {
  return { stdout: `${JSON.stringify(summarize(data.metrics))}\n` };
}
