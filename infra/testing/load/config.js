const MAX_VUS = 10;
const MAX_SECONDS = 120;

function boundedInteger(raw, fallback, minimum, maximum, name) {
  const value = raw === undefined ? String(fallback) : raw;
  if (typeof value !== 'string' || !/^[0-9]+$/.test(value)) {
    throw new Error(`${name} deve ser inteiro`);
  }
  const number = Number(value);
  if (!Number.isSafeInteger(number) || number < minimum || number > maximum) {
    throw new Error(`${name} fora dos limites permitidos`);
  }
  return number;
}

export function configure(env) {
  const url = env.BASE_URL;
  const match = typeof url === 'string' && /^(https?):\/\/(localhost|127\.0\.0\.1|\[::1\]|[a-z0-9](?:[a-z0-9.-]*[a-z0-9])?)(?::([0-9]{1,5}))?$/i.exec(url);
  if (!match || (match[3] && (Number(match[3]) < 1 || Number(match[3]) > 65535))) {
    throw new Error('BASE_URL deve ser uma origem HTTP(S) explícita, sem caminho, credenciais ou parâmetros');
  }
  const local = ['localhost', '127.0.0.1', '[::1]'].includes(match[2].toLowerCase());
  if (!local && env.ALLOW_REMOTE !== 'yes') {
    throw new Error('Destino não local exige ALLOW_REMOTE=yes');
  }
  const scenario = env.SCENARIO === undefined ? 'health' : env.SCENARIO;
  if (!['health', 'products'].includes(scenario)) {
    throw new Error('SCENARIO deve ser health ou products');
  }
  const token = env.TOKEN === undefined ? '' : env.TOKEN;
  if (typeof token !== 'string' || (token && !/^[A-Za-z0-9._~+\/-]+=*$/.test(token))) {
    throw new Error('TOKEN possui formato inválido');
  }
  if (scenario === 'products' && !token) throw new Error('products exige TOKEN sintético');
  if (token && !local && match[1].toLowerCase() !== 'https') {
    throw new Error('TOKEN para destino não local exige HTTPS');
  }
  return {
    origin: url,
    scenario,
    token,
    vus: boundedInteger(env.VUS, 1, 1, MAX_VUS, 'VUS'),
    seconds: boundedInteger(env.DURATION_SECONDS, 30, 15, MAX_SECONDS, 'DURATION_SECONDS'),
  };
}

export function summarize(metrics) {
  const number = (metric, key) => {
    const value = metrics && metrics[metric] && metrics[metric].values && metrics[metric].values[key];
    return typeof value === 'number' && Number.isFinite(value) ? value : null;
  };
  return {
    requests: number('http_reqs', 'count'),
    p95_ms: number('http_req_duration', 'p(95)'),
    error_rate: number('http_req_failed', 'rate'),
  };
}
