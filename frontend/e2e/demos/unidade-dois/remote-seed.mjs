import { statSync } from 'node:fs';
import { isIPv4 } from 'node:net';
import path from 'node:path';

const PROJECT_PATTERN = /^lab-solos-demo-[a-z0-9-]{1,48}$/;
const REMOTE_REPO_PATTERN = /^\/tmp\/(lab-solos-demo-[a-z0-9-]{1,48})$/;
const SSH_TARGET_PATTERN = /^([a-z_][a-z0-9_-]{0,31})@((?:\d{1,3}\.){3}\d{1,3})$/i;
const SCENARIO_PATTERN = /^[A-Za-z0-9][A-Za-z0-9._-]{0,127}$/;
const REMOTE_VARIABLES = [
  'E2E_SEED_SSH_TARGET',
  'E2E_SEED_SSH_KEY',
  'E2E_SEED_SSH_REPO',
];
const CREDENTIAL_VARIABLES = [
  'E2E_SEED_ADMIN_EMAIL',
  'E2E_SEED_ADMIN_PASSWORD',
  'E2E_SEED_MENTOR_EMAIL',
  'E2E_SEED_MENTOR_PASSWORD',
  'E2E_SEED_BORROWER_EMAIL',
  'E2E_SEED_BORROWER_PASSWORD',
  'E2E_SEED_SECOND_MENTOR_EMAIL',
  'E2E_SEED_SECOND_MENTOR_PASSWORD',
  'E2E_SEED_SECOND_BORROWER_EMAIL',
  'E2E_SEED_SECOND_BORROWER_PASSWORD',
];

function isExistingRegularFile(filePath) {
  try {
    return statSync(filePath).isFile();
  } catch {
    return false;
  }
}

function invalidConfiguration() {
  throw new TypeError('remote seed configuration is invalid.');
}

export function resolveRemoteSeedConfig(environment, fileExists = isExistingRegularFile) {
  const values = REMOTE_VARIABLES.map((name) => environment[name]);
  if (values.every((value) => value === undefined || value === '')) return null;
  if (values.some((value) => typeof value !== 'string' || value.trim() === '')) {
    throw new TypeError('remote seed configuration is incomplete.');
  }

  const project = environment.E2E_COMPOSE_PROJECT;
  const target = environment.E2E_SEED_SSH_TARGET;
  const keyPath = environment.E2E_SEED_SSH_KEY;
  const repository = environment.E2E_SEED_SSH_REPO;
  const targetMatch = SSH_TARGET_PATTERN.exec(target);
  const repositoryMatch = REMOTE_REPO_PATTERN.exec(repository);

  if (
    typeof project !== 'string' ||
    !PROJECT_PATTERN.test(project) ||
    !targetMatch ||
    !isIPv4(targetMatch[2]) ||
    !path.isAbsolute(keyPath) ||
    /[\r\n\0]/.test(keyPath) ||
    !fileExists(keyPath) ||
    !repositoryMatch ||
    repositoryMatch[1] !== project ||
    CREDENTIAL_VARIABLES.some((name) => environment[name] !== undefined && environment[name] !== '')
  ) {
    invalidConfiguration();
  }

  return Object.freeze({ project, target, keyPath, repository });
}

function validateScenario(scenario) {
  if (typeof scenario !== 'string' || !SCENARIO_PATTERN.test(scenario)) {
    throw new TypeError('remote seed scenario is invalid.');
  }
  return scenario;
}

function shellToken(value) {
  return `'${value}'`;
}

export function buildRemoteSeedInvocation(config, scenario) {
  const safeScenario = validateScenario(scenario);
  const safeConfig = resolveRemoteSeedConfig({
    E2E_COMPOSE_PROJECT: config?.project,
    E2E_SEED_SSH_TARGET: config?.target,
    E2E_SEED_SSH_KEY: config?.keyPath,
    E2E_SEED_SSH_REPO: config?.repository,
  });
  if (!safeConfig) invalidConfiguration();

  const unsetCredentials = CREDENTIAL_VARIABLES.map((name) => `-u ${name}`).join(' ');
  const remoteCommand = [
    `cd -- ${shellToken(safeConfig.repository)} &&`,
    `env ${unsetCredentials}`,
    `E2E_COMPOSE_PROJECT=${shellToken(safeConfig.project)}`,
    `E2E_SEED_SCENARIO=${shellToken(safeScenario)}`,
    'E2E_SEED_ENVIRONMENT=E2E',
    'docker compose',
    `--project-name ${shellToken(safeConfig.project)}`,
    '--env-file /dev/null',
    '--file docker-compose-e2e.yml',
    '--file compose.override.yml',
    '--profile seed run --rm --no-deps e2e-seed',
    `--scenario ${shellToken(safeScenario)}`,
  ].join(' ');

  return {
    command: 'ssh',
    args: buildSshArgs(safeConfig, remoteCommand),
    remoteCommand,
  };
}

export function buildRemoteGlasswareCapacityResetInvocation(config, productId) {
  if (!Number.isSafeInteger(productId) || productId < 1) {
    throw new TypeError('remote seed product identifier is invalid.');
  }

  const safeConfig = resolveRemoteSeedConfig({
    E2E_COMPOSE_PROJECT: config?.project,
    E2E_SEED_SSH_TARGET: config?.target,
    E2E_SEED_SSH_KEY: config?.keyPath,
    E2E_SEED_SSH_REPO: config?.repository,
  });
  if (!safeConfig) invalidConfiguration();

  const query = `UPDATE "Produtos" SET "Capacidade" = NULL WHERE "Id" = ${productId};`;
  const remoteCommand = [
    `cd -- ${shellToken(safeConfig.repository)} &&`,
    'docker compose',
    `--project-name ${shellToken(safeConfig.project)}`,
    '--env-file /dev/null',
    '--file docker-compose-e2e.yml',
    '--file compose.override.yml',
    'exec -T db psql -v ON_ERROR_STOP=1 -U lab_solos_e2e -d lab_solos_e2e -c',
    shellToken(query),
  ].join(' ');

  return {
    command: 'ssh',
    args: buildSshArgs(safeConfig, remoteCommand),
    remoteCommand,
  };
}

function buildSshArgs(config, remoteCommand) {
  return [
    '-i',
    config.keyPath,
    '-o',
    'BatchMode=yes',
    '-o',
    'IdentitiesOnly=yes',
    '-o',
    'StrictHostKeyChecking=yes',
    '-o',
    'ConnectTimeout=10',
    config.target,
    remoteCommand,
  ];
}
