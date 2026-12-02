import assert from 'node:assert/strict';
import test from 'node:test';
import { buildDemoManifest } from './manifest.mjs';

const sourceRevision = 'af48cea07677a459d776f3355f17864fde359cbe';
const generatedAt = '2026-12-02T15:00:00.000Z';

function completedFlow(flowId, file) {
  return {
    flowId,
    status: 'passed',
    artifacts: file
      ? [
          {
            file,
            sha256: 'a'.repeat(64),
            bytes: 128,
            mediaType: 'video/webm',
          },
        ]
      : [],
  };
}

const validInput = () => ({
  sourceRevision,
  applicationVersion: '2.9.0',
  generatedAt,
  flowResults: [
    completedFlow('access-registration', 'access-registration-video.webm'),
    completedFlow('loan-return', 'loan-return-video.webm'),
    completedFlow('materials-stock', 'materials-stock-video.webm'),
    completedFlow('consultation-follow-up', 'consultation-follow-up-video.webm'),
    completedFlow('team-class', 'team-class-video.webm'),
    completedFlow('account-credentials', 'account-credentials-video.webm'),
  ],
});

test('builds a sanitized manifest for six fixed flows and marks visual evidence', () => {
  const manifest = buildDemoManifest(validInput());

  assert.equal(manifest.sourceRevision, sourceRevision);
  assert.equal(manifest.applicationVersion, '2.9.0');
  assert.deepEqual(
    manifest.flows.map(({ id }) => id),
    [
      'access-registration',
      'loan-return',
      'materials-stock',
      'consultation-follow-up',
      'team-class',
      'account-credentials',
    ]
  );
  assert.equal(manifest.flows[0].visualEvidence, true);
  assert.equal(manifest.flows[3].evidenceType, 'real-playwright-ui-e2e');
  assert.equal(manifest.flows[3].visualEvidence, true);
  assert.equal(manifest.flows[4].status, 'passed');
  assert.equal(manifest.flows[4].visualEvidence, true);
});

test('rejects an artifact path that escapes the demo output directory', () => {
  const input = validInput();
  input.flowResults[0].artifacts[0].file = '../private-capture.webm';

  assert.throws(
    () => buildDemoManifest(input),
    /caminho de artefato inválido/i
  );
});

test('rejects arbitrary fields that could carry logs or credentials into the manifest', () => {
  const input = validInput();
  input.flowResults[0].rawLog = 'synthetic-admin-password';

  assert.throws(() => buildDemoManifest(input), /campo não permitido/i);

  const extraTopLevelField = validInput();
  extraTopLevelField.rawLog = 'private output';
  assert.throws(
    () => buildDemoManifest(extraTopLevelField),
    /campo não permitido/i
  );
});

test('rejects invalid class-flow media while accepting real E2E evidence', () => {
  const input = validInput();
  input.flowResults[4].artifacts[0].file = '../private-capture.webm';

  assert.throws(
    () => buildDemoManifest(input),
    /caminho de artefato inválido/i
  );
});
