import { FLOW_CATALOG } from './catalog.mjs';

const SHA256 = /^[a-f0-9]{64}$/;
const SOURCE_REVISION = /^[a-f0-9]{40}$/;
const VERSION = /^\d+\.\d+\.\d+(?:-[0-9A-Za-z.-]+)?$/;
const MEDIA_TYPES = new Map([
  ['.png', 'image/png'],
  ['.webm', 'video/webm'],
]);

function assertExactKeys(value, allowedKeys, description) {
  if (!value || typeof value !== 'object' || Array.isArray(value)) {
    throw new TypeError(`${description} inválido.`);
  }
  const unexpected = Object.keys(value).filter((key) => !allowedKeys.includes(key));
  if (unexpected.length > 0) {
    throw new TypeError(`campo não permitido em ${description}: ${unexpected[0]}`);
  }
}

function validateArtifact(artifact, flowId) {
  assertExactKeys(
    artifact,
    ['file', 'sha256', 'bytes', 'mediaType'],
    'artefato'
  );
  if (
    typeof artifact.file !== 'string' ||
    artifact.file.includes('..') ||
    artifact.file.includes('/') ||
    artifact.file.includes('\\') ||
    !artifact.file.startsWith(`${flowId}-`)
  ) {
    throw new TypeError('caminho de artefato inválido.');
  }

  const extension = artifact.file.slice(artifact.file.lastIndexOf('.'));
  if (
    !MEDIA_TYPES.has(extension) ||
    MEDIA_TYPES.get(extension) !== artifact.mediaType ||
    !SHA256.test(artifact.sha256) ||
    !Number.isSafeInteger(artifact.bytes) ||
    artifact.bytes < 1
  ) {
    throw new TypeError('metadados de artefato inválidos.');
  }

  return {
    file: artifact.file,
    sha256: artifact.sha256,
    bytes: artifact.bytes,
    mediaType: artifact.mediaType,
  };
}

export function buildDemoManifest(input) {
  assertExactKeys(
    input,
    ['sourceRevision', 'applicationVersion', 'generatedAt', 'flowResults'],
    'entrada do manifesto'
  );
  const { sourceRevision, applicationVersion, generatedAt, flowResults } = input;
  if (!SOURCE_REVISION.test(sourceRevision ?? '')) {
    throw new TypeError('revisão de origem deve ser um SHA completo.');
  }
  if (!VERSION.test(applicationVersion ?? '')) {
    throw new TypeError('versão da aplicação inválida.');
  }
  if (
    typeof generatedAt !== 'string' ||
    Number.isNaN(Date.parse(generatedAt)) ||
    new Date(generatedAt).toISOString() !== generatedAt
  ) {
    throw new TypeError('data de geração deve estar em ISO UTC.');
  }
  if (!Array.isArray(flowResults) || flowResults.length !== FLOW_CATALOG.length) {
    throw new TypeError('o manifesto deve declarar os seis fluxos.');
  }

  const resultsById = new Map();
  for (const result of flowResults) {
    assertExactKeys(result, ['flowId', 'status', 'artifacts'], 'resultado');
    if (resultsById.has(result.flowId)) {
      throw new TypeError('fluxo duplicado no manifesto.');
    }
    resultsById.set(result.flowId, result);
  }

  const flows = FLOW_CATALOG.map((flow) => {
    const result = resultsById.get(flow.id);
    if (!result) throw new TypeError(`fluxo ausente: ${flow.id}`);
    if (!Array.isArray(result.artifacts)) {
      throw new TypeError(`artefatos inválidos para ${flow.id}.`);
    }

    if (flow.id === 'team-class') {
      if (result.status !== 'not-covered' || result.artifacts.length > 0) {
        throw new TypeError(
          'evidência real de E2E não identificada para equipe e turma.'
        );
      }
      return {
        ...flow,
        status: 'not-covered',
        visualEvidence: false,
        artifacts: [],
        reasonCode: 'no-real-e2e',
      };
    }

    if (!['passed', 'failed', 'not-run'].includes(result.status)) {
      throw new TypeError(`status inválido para ${flow.id}.`);
    }
    const artifacts = result.artifacts.map((artifact) =>
      validateArtifact(artifact, flow.id)
    );
    return {
      ...flow,
      status: result.status,
      visualEvidence: artifacts.some(
        (artifact) => artifact.mediaType === 'image/png' || artifact.mediaType === 'video/webm'
      ),
      artifacts,
    };
  });

  if ([...resultsById.keys()].some((id) => !FLOW_CATALOG.some((flow) => flow.id === id))) {
    throw new TypeError('fluxo não catalogado no manifesto.');
  }

  return {
    schemaVersion: 1,
    environment: 'synthetic-compose-loopback',
    sourceRevision,
    applicationVersion,
    generatedAt,
    flows,
  };
}
