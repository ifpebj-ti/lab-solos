import assert from 'node:assert/strict';
import test from 'node:test';
import { mkdtempSync, rmSync, writeFileSync } from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { buildRemoteSeedInvocation, resolveRemoteSeedConfig } from './remote-seed.mjs';

const temporaryDirectory = mkdtempSync(path.join(os.tmpdir(), 'lab-solos-seed-unit-'));
const keyPath = path.join(temporaryDirectory, 'test-only-ssh-key');
writeFileSync(keyPath, 'unit-test-key-material');

test.after(() => {
  const resolved = path.resolve(temporaryDirectory);
  assert.ok(resolved.startsWith(path.resolve(os.tmpdir()) + path.sep));
  rmSync(resolved, { recursive: true, force: true });
});

const project = 'lab-solos-demo-t004-20261202-7f3c9a1e';
const baseEnvironment = () => ({
  E2E_COMPOSE_PROJECT: project,
  E2E_SEED_SSH_TARGET: 'ubuntu@192.0.2.10',
  E2E_SEED_SSH_KEY: keyPath,
  E2E_SEED_SSH_REPO: `/tmp/${project}`,
});

test('keeps the existing local seed mode when remote variables are absent', () => {
  assert.equal(resolveRemoteSeedConfig({}), null);
});

test('builds a remote seed command with only the synthetic project and scenario', () => {
  const config = resolveRemoteSeedConfig(baseEnvironment());
  const invocation = buildRemoteSeedInvocation(config, 'auth-linked-access');

  assert.equal(invocation.command, 'ssh');
  assert.ok(invocation.args.includes(keyPath));
  assert.ok(invocation.args.includes('IdentitiesOnly=yes'));
  assert.ok(invocation.args.includes('ubuntu@192.0.2.10'));
  assert.match(invocation.remoteCommand, /docker compose/);
  assert.match(invocation.remoteCommand, /--file docker-compose-e2e\.yml/);
  assert.match(invocation.remoteCommand, /--file compose\.override\.yml/);
  assert.match(invocation.remoteCommand, /--profile seed run --no-build --rm --no-deps e2e-seed/);
  assert.match(invocation.remoteCommand, /--scenario 'auth-linked-access'/);
  assert.doesNotMatch(
    invocation.remoteCommand,
    /synthetic-admin|@example\.invalid|unit-test-key-material/i
  );
});

test('rejects a partially configured remote mode rather than falling back locally', () => {
  const environment = baseEnvironment();
  delete environment.E2E_SEED_SSH_KEY;
  assert.throws(() => resolveRemoteSeedConfig(environment), /remote seed configuration is incomplete/i);
});

test('requires a literal IPv4 SSH target and rejects public DNS names', () => {
  const environment = baseEnvironment();
  environment.E2E_SEED_SSH_TARGET = 'ubuntu@labon.nmvr.me';
  assert.throws(() => resolveRemoteSeedConfig(environment), /remote seed configuration is invalid/i);
});

test('binds the remote repository path to the exact disposable project name', () => {
  const environment = baseEnvironment();
  environment.E2E_SEED_SSH_REPO = '/tmp/lab-solos-demo-other';
  assert.throws(() => resolveRemoteSeedConfig(environment), /remote seed configuration is invalid/i);

  environment.E2E_SEED_SSH_REPO = '/opt/labon';
  assert.throws(() => resolveRemoteSeedConfig(environment), /remote seed configuration is invalid/i);
});

test('rejects shell syntax in the project or scenario', () => {
  const environment = baseEnvironment();
  environment.E2E_COMPOSE_PROJECT = 'lab-solos-demo-test;rm';
  assert.throws(() => resolveRemoteSeedConfig(environment), /remote seed configuration is invalid/i);

  const config = resolveRemoteSeedConfig(baseEnvironment());
  assert.throws(() => buildRemoteSeedInvocation(config, 'scenario;cat /etc/passwd'), /scenario is invalid/i);
});

test('requires an existing absolute SSH key path', () => {
  const environment = baseEnvironment();
  environment.E2E_SEED_SSH_KEY = path.join(temporaryDirectory, 'missing-key');
  assert.throws(() => resolveRemoteSeedConfig(environment), /remote seed configuration is invalid/i);
});
