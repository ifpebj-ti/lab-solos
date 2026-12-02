import { createHash, randomUUID } from 'node:crypto';
import { spawnSync } from 'node:child_process';
import { createRequire } from 'node:module';
import {
  copyFile,
  mkdir,
  readFile,
  rm,
  stat,
  writeFile,
} from 'node:fs/promises';
import os from 'node:os';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { DEMO_CASES, FLOW_CATALOG } from './catalog.mjs';
import { buildDemoManifest } from './manifest.mjs';
import { resolveRemoteSeedConfig } from './remote-seed.mjs';

const demoDirectory = path.dirname(fileURLToPath(import.meta.url));
const frontendDirectory = path.resolve(demoDirectory, '../../..');
const repositoryRoot = path.resolve(frontendDirectory, '..');
const artifactsDirectory = path.join(demoDirectory, 'artifacts');
const require = createRequire(path.join(frontendDirectory, 'package.json'));

function fail(message) {
  throw new Error(message);
}

function gitOutput(args) {
  const result = spawnSync('git', args, {
    cwd: repositoryRoot,
    encoding: 'utf8',
    windowsHide: true,
  });
  if (result.status !== 0) fail('Não foi possível determinar a revisão Git.');
  return result.stdout.trim();
}

function assertLoopbackUrl(name, value) {
  let parsed;
  try {
    parsed = new URL(value);
  } catch {
    fail(`${name} deve ser uma URL HTTP local.`);
  }
  if (
    parsed.protocol !== 'http:' ||
    !['127.0.0.1', 'localhost', '[::1]', '::1'].includes(parsed.hostname) ||
    parsed.username ||
    parsed.password ||
    parsed.search ||
    parsed.hash
  ) {
    fail(`${name} deve apontar somente para loopback HTTP, sem credenciais.`);
  }
  return parsed;
}

function assertSafeEnvironment() {
  const project = process.env.E2E_COMPOSE_PROJECT ?? '';
  if (!/^lab-solos-demo-[a-z0-9-]{1,48}$/.test(project)) {
    fail('Defina E2E_COMPOSE_PROJECT com um nome isolado lab-solos-demo-*.');
  }

  const applicationVersion = process.env.E2E_DEMO_VERSION ?? '';
  if (!/^\d+\.\d+\.\d+(?:-[0-9A-Za-z.-]+)?$/.test(applicationVersion)) {
    fail('Defina E2E_DEMO_VERSION com a versão executada (ex.: 2.9.0).');
  }

  for (const name of [
    'E2E_SEED_ADMIN_EMAIL',
    'E2E_SEED_ADMIN_PASSWORD',
    'E2E_SEED_MENTOR_EMAIL',
    'E2E_SEED_MENTOR_PASSWORD',
    'E2E_SEED_BORROWER_EMAIL',
    'E2E_SEED_BORROWER_PASSWORD',
  ]) {
    if (process.env[name])
      fail(`${name} não pode sobrescrever credenciais sintéticas.`);
  }
  resolveRemoteSeedConfig(process.env);

  const base = assertLoopbackUrl(
    'E2E_BASE_URL',
    process.env.E2E_BASE_URL ?? 'http://127.0.0.1:4173'
  );
  assertLoopbackUrl(
    'E2E_API_URL',
    process.env.E2E_API_URL ??
      `http://127.0.0.1:${process.env.E2E_BACKEND_PORT ?? '18080'}/api`
  );
  assertLoopbackUrl(
    'E2E_SMTP_API_URL',
    process.env.E2E_SMTP_API_URL ??
      `http://127.0.0.1:${process.env.E2E_SMTP_PORT ?? '18025'}`
  );

  return { project, applicationVersion, base };
}

async function assertFrontendHealth(base) {
  let response;
  try {
    response = await fetch(new URL('/', base), {
      signal: AbortSignal.timeout(5_000),
      redirect: 'error',
    });
  } catch {
    fail(
      'Preflight bloqueado: frontend E2E não respondeu no endereço loopback.'
    );
  }
  if (
    !response.ok ||
    !(response.headers.get('content-type') ?? '').includes('text/html')
  ) {
    fail(
      'Preflight bloqueado: a resposta do frontend E2E não parece saudável.'
    );
  }
}

function escapeRegex(text) {
  return text.replace(/[.*+?^${}()|[\]\\]/g, '\\$&');
}

function flattenSpecs(suites, result = []) {
  for (const suite of suites ?? []) {
    result.push(...(suite.specs ?? []));
    flattenSpecs(suite.suites, result);
  }
  return result;
}

function isInside(parent, target) {
  const relative = path.relative(parent, target);
  return (
    relative !== '' &&
    !relative.startsWith(`..${path.sep}`) &&
    relative !== '..' &&
    !path.isAbsolute(relative)
  );
}

async function removeGeneratedDirectory(parent, target) {
  const resolvedParent = path.resolve(parent);
  const resolvedTarget = path.resolve(target);
  if (!isInside(resolvedParent, resolvedTarget)) {
    fail('Recusa remover um diretório fora do destino temporário esperado.');
  }
  await rm(resolvedTarget, { recursive: true, force: true });
}

async function captureArtifacts(
  flowId,
  results,
  playwrightOutputDirectory,
  runDirectory
) {
  const captured = [];
  const candidates = results.flatMap((result) => result.attachments ?? []);
  let index = 0;

  for (const attachment of candidates) {
    const mediaType = attachment.contentType;
    if (!['video/webm', 'image/png'].includes(mediaType) || !attachment.path)
      continue;
    const sourcePath = path.resolve(frontendDirectory, attachment.path);
    if (!isInside(playwrightOutputDirectory, sourcePath)) continue;
    let sourceStat;
    try {
      sourceStat = await stat(sourcePath);
    } catch {
      continue;
    }
    if (!sourceStat.isFile() || sourceStat.size < 1) continue;

    const extension = mediaType === 'video/webm' ? '.webm' : '.png';
    const kind = mediaType === 'video/webm' ? 'video' : 'screenshot';
    index += 1;
    const suffix = index === 1 ? '' : `-${String(index).padStart(2, '0')}`;
    const file = `${flowId}-${kind}${suffix}${extension}`;
    const targetPath = path.join(runDirectory, file);
    await copyFile(sourcePath, targetPath);
    const content = await readFile(targetPath);
    captured.push({
      file,
      sha256: createHash('sha256').update(content).digest('hex'),
      bytes: content.byteLength,
      mediaType,
    });
  }
  return captured;
}

function summarizeCase(spec) {
  if (!spec || !Array.isArray(spec.tests) || spec.tests.length === 0)
    return 'not-run';
  const outcomes = spec.tests
    .flatMap((test) => test.results ?? [])
    .map((result) => result.status);
  if (outcomes.includes('passed')) return 'passed';
  if (
    outcomes.some((status) =>
      ['failed', 'timedOut', 'interrupted'].includes(status)
    )
  ) {
    return 'failed';
  }
  return 'not-run';
}

async function main() {
  if (path.resolve(process.cwd()) !== frontendDirectory) {
    fail('Execute o runner com o diretório atual em frontend/.');
  }

  const environment = assertSafeEnvironment();
  await assertFrontendHealth(environment.base);
  const sourceRevision = gitOutput(['rev-parse', 'HEAD']);
  if (!/^[a-f0-9]{40}$/.test(sourceRevision)) fail('SHA Git inválido.');

  const runStamp = new Date().toISOString().replace(/\D/g, '').slice(0, 14);
  const runDirectory = path.join(
    artifactsDirectory,
    `${runStamp}-${sourceRevision.slice(0, 12)}-${randomUUID().slice(0, 8)}`
  );
  const playwrightOutputDirectory = path.join(runDirectory, '.playwright');
  if (!isInside(artifactsDirectory, runDirectory)) {
    fail('Diretório de artefatos fora da pasta gerenciada.');
  }
  const reportDirectory = await import('node:fs/promises').then(({ mkdtemp }) =>
    mkdtemp(path.join(os.tmpdir(), 'lab-solos-demo-report-'))
  );
  const reportFile = path.join(reportDirectory, 'playwright.json');

  const childEnvironment = {
    ...process.env,
    E2E_COMPOSE_PROJECT: environment.project,
    E2E_SEED_ENVIRONMENT: 'E2E',
    E2E_SEED_SCENARIO: `t004-${runStamp.toLowerCase()}`,
    LAB_DEMO_PLAYWRIGHT_OUTPUT: playwrightOutputDirectory,
    LAB_DEMO_RAW_REPORT: reportFile,
  };
  const grep = DEMO_CASES.map(({ title }) => escapeRegex(title)).join('|');
  let testExitCode = 1;
  let report = null;

  try {
    await mkdir(playwrightOutputDirectory, { recursive: true });
    const cliPath = require.resolve('@playwright/test/cli');
    const execution = spawnSync(
      process.execPath,
      [
        cliPath,
        'test',
        '--config',
        path.join(demoDirectory, 'playwright.config.mjs'),
        '--project=unidade-dois-demo',
        '--grep',
        grep,
      ],
      {
        cwd: frontendDirectory,
        env: childEnvironment,
        encoding: 'utf8',
        windowsHide: true,
        timeout: 30 * 60 * 1000,
        maxBuffer: 2 * 1024 * 1024,
      }
    );
    testExitCode = execution.status ?? 1;
    if (execution.error) testExitCode = 1;
    try {
      report = JSON.parse(await readFile(reportFile, 'utf8'));
    } catch {
      report = null;
    }
  } finally {
    await removeGeneratedDirectory(os.tmpdir(), reportDirectory);
  }

  const specs = report ? flattenSpecs(report.suites) : [];
  const flowResults = [];
  try {
    for (const flow of FLOW_CATALOG) {
      const planned = DEMO_CASES.find(
        (candidate) => candidate.flowId === flow.id
      );
      const spec = specs.find((candidate) => candidate.title === planned.title);
      const testResults =
        spec?.tests?.flatMap((test) => test.results ?? []) ?? [];
      const artifacts = await captureArtifacts(
        flow.id,
        testResults,
        playwrightOutputDirectory,
        runDirectory
      );
      flowResults.push({
        flowId: flow.id,
        status: summarizeCase(spec),
        artifacts,
      });
    }
  } finally {
    await removeGeneratedDirectory(runDirectory, playwrightOutputDirectory);
  }

  const manifest = buildDemoManifest({
    sourceRevision,
    applicationVersion: environment.applicationVersion,
    generatedAt: new Date().toISOString(),
    flowResults,
  });
  await writeFile(
    path.join(runDirectory, 'manifest.json'),
    `${JSON.stringify(manifest, null, 2)}\n`,
    'utf8'
  );

  for (const flow of manifest.flows) {
    process.stdout.write(
      `${flow.id}: ${flow.status}; ${flow.artifacts.length} artefato(s) visual(is)\n`
    );
  }
  process.stdout.write(
    `Manifesto sanitizado: ${path.join(runDirectory, 'manifest.json')}\n`
  );
  process.stdout.write(
    'A stack Compose não foi iniciada nem encerrada pelo runner.\n'
  );

  const incomplete = manifest.flows.some(
    (flow) => flow.status !== 'passed' && flow.status !== 'not-covered'
  );
  process.exitCode = testExitCode === 0 && !incomplete ? 0 : 1;
}

main().catch((error) => {
  process.stderr.write(`${error.message}\n`);
  process.exitCode = 1;
});
