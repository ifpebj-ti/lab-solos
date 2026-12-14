import { performance } from 'node:perf_hooks';
import type { PausedBinaryResponseSnapshot } from './security-passive-capture-policy.ts';

/**
 * Exact, exclusive attribution between the responses CDP paused
 * (`Fetch.requestPaused`) and the responses Playwright reports.
 *
 * A paused record is tied to its request through `networkId`, which is the
 * `requestId` of the `Network.*` events. Every `Network.requestWillBeSent`
 * opens a "hop" (a redirect opens another hop for the same `requestId`), and
 * the lifecycle events (`responseReceived`, `requestServedFromCache`,
 * `loadingFinished`, `loadingFailed`) are recorded on that hop. A Playwright
 * response is attributed to one hop, and only that hop's own paused record can
 * be handed to it. A response served from the cache therefore never consumes
 * the record of another request that happens to share its URL.
 *
 * Playwright derives `request.timing().startTime` from the same CDP events, so
 * the attribution recomputes that value from the lifecycle and compares it
 * (not the URL) to pick the hop.
 */
export const START_TIME_MATCH_TOLERANCE_MS = 0.5;
export const PAUSED_CLAIM_EVIDENCE_TIMEOUT_MS = 1_000;

export type CdpCacheFlags = {
  fromDiskCache?: boolean;
  fromServiceWorker?: boolean;
  fromPrefetchCache?: boolean;
  fromEarlyHints?: boolean;
};

export type CdpHopOutcome = 'pending' | 'finished' | 'failed' | 'redirected';

export type PausedResponseRecord<T> = {
  snapshot: PausedBinaryResponseSnapshot;
  capture: Promise<T>;
  consumed: boolean;
  /** Hop this record belongs to; undefined while `networkId` is unknown. */
  hopId?: number;
};

type CdpHop<T> = {
  id: number;
  requestId: string;
  method: string;
  url: string;
  timestampS?: number;
  wallTimeS?: number;
  responseReceived: boolean;
  status?: number;
  requestTimeS?: number;
  servedFromCache: boolean;
  cache: CdpCacheFlags;
  outcome: CdpHopOutcome;
  claimed: boolean;
  records: PausedResponseRecord<T>[];
};

export type CdpRequestWillBeSent = {
  requestId: string;
  url: string;
  method: string;
  timestamp?: number;
  wallTime?: number;
  /** Response of the previous hop when this request is a redirect. */
  redirectResponse?: {
    status: number;
    timing?: { requestTime?: number };
  } & CdpCacheFlags;
};

export type CdpResponseReceived = {
  requestId: string;
  status: number;
  requestTime?: number;
  cache?: CdpCacheFlags;
};

export type PlaywrightResponseIdentity = {
  url: string;
  method: string;
  status: number;
  /** `request.timing().startTime` of the Playwright request. */
  startTimeMs?: number;
};

export type PausedResponseUnmatchedReason =
  | 'no_candidate'
  | 'ambiguous'
  | 'start_time_mismatch'
  | 'evidence_timeout';

export type PausedResponseClaim<T> =
  /** The response owns this paused record, tied by `networkId`. */
  | { kind: 'paused'; record: PausedResponseRecord<T>; hopId: number }
  /** The response owns a request that CDP never paused (cache, no network). */
  | { kind: 'unpaused'; hopId: number }
  /** The paused record never learned its `networkId`; matched by identity. */
  | { kind: 'unlinked'; record: PausedResponseRecord<T> }
  /** The lifecycle evidence is still arriving; retry after the next event. */
  | { kind: 'pending' }
  | { kind: 'unmatched'; reason: PausedResponseUnmatchedReason };

export type PausedRecordLifecycle = {
  linked: boolean;
  outcome: CdpHopOutcome | 'unknown';
  servedFromCache: boolean;
  fromDiskCache: boolean;
};

export type CdpRequestLedger<T> = {
  requestWillBeSent(event: CdpRequestWillBeSent): void;
  responseReceived(event: CdpResponseReceived): void;
  requestServedFromCache(requestId: string): void;
  loadingFinished(requestId: string): void;
  loadingFailed(requestId: string): void;
  /** Records a paused response; `networkId` ties it to its request. */
  pause(
    networkId: string | undefined,
    snapshot: PausedBinaryResponseSnapshot,
    capture: Promise<T>
  ): PausedResponseRecord<T>;
  /** Attributes a Playwright response to one request, at most once per hop. */
  claim(response: PlaywrightResponseIdentity): PausedResponseClaim<T>;
  /** Paused responses that no Playwright response ever owned. */
  unconsumed(): PausedResponseRecord<T>[];
  lifecycleOf(record: PausedResponseRecord<T>): PausedRecordLifecycle;
  clear(): void;
};

function isPositiveNumber(value: number | undefined): value is number {
  return typeof value === 'number' && Number.isFinite(value) && value > 0;
}

function withoutFragment(url: string): string {
  const index = url.indexOf('#');
  return index < 0 ? url : url.slice(0, index);
}

function hopKey(method: string, url: string): string {
  return `${method.toUpperCase()}\u0000${withoutFragment(url)}`;
}

/**
 * The `startTime` Playwright reports for a request: the network timing when
 * there is one and the request was not served from the cache, the wall time
 * of `requestWillBeSent` otherwise. Same operations, same order.
 */
export function expectedPlaywrightStartTimeMs(hop: {
  timestampS?: number;
  wallTimeS?: number;
  requestTimeS?: number;
  servedFromCache: boolean;
}): number | undefined {
  if (!isPositiveNumber(hop.wallTimeS)) return undefined;
  if (
    !hop.servedFromCache &&
    typeof hop.requestTimeS === 'number' &&
    Number.isFinite(hop.requestTimeS) &&
    typeof hop.timestampS === 'number' &&
    Number.isFinite(hop.timestampS)
  ) {
    return (hop.requestTimeS - hop.timestampS + hop.wallTimeS) * 1e3;
  }
  return hop.wallTimeS * 1e3;
}

function toFiniteOrUndefined(value: number | undefined): number | undefined {
  return typeof value === 'number' && Number.isFinite(value)
    ? value
    : undefined;
}

type LedgerState<T> = {
  nextHopId: number;
  currentHopByRequestId: Map<string, CdpHop<T>>;
  hopsById: Map<number, CdpHop<T>>;
  hopsByKey: Map<string, CdpHop<T>[]>;
  servedFromCache: Set<string>;
  unlinked: PausedResponseRecord<T>[];
  all: PausedResponseRecord<T>[];
};

function createLedgerState<T>(): LedgerState<T> {
  return {
    nextHopId: 1,
    currentHopByRequestId: new Map(),
    hopsById: new Map(),
    hopsByKey: new Map(),
    servedFromCache: new Set(),
    unlinked: [],
    all: [],
  };
}

function applyResponseEvidence<T>(
  state: LedgerState<T>,
  hop: CdpHop<T>,
  evidence: {
    status: number;
    requestTime?: number;
    cache?: CdpCacheFlags;
  }
): void {
  hop.responseReceived = true;
  hop.status = evidence.status;
  hop.requestTimeS = toFiniteOrUndefined(evidence.requestTime);
  hop.cache = { ...evidence.cache };
  hop.servedFromCache = state.servedFromCache.has(hop.requestId);
}

function openHop<T>(
  state: LedgerState<T>,
  event: CdpRequestWillBeSent
): CdpHop<T> {
  const previous = state.currentHopByRequestId.get(event.requestId);
  if (previous) {
    previous.outcome = 'redirected';
    if (event.redirectResponse && !previous.responseReceived) {
      applyResponseEvidence(state, previous, {
        status: event.redirectResponse.status,
        requestTime: event.redirectResponse.timing?.requestTime,
        cache: event.redirectResponse,
      });
    }
  }
  const hop: CdpHop<T> = {
    id: state.nextHopId++,
    requestId: event.requestId,
    method: event.method.toUpperCase(),
    url: withoutFragment(event.url),
    timestampS: toFiniteOrUndefined(event.timestamp),
    wallTimeS: toFiniteOrUndefined(event.wallTime),
    responseReceived: false,
    servedFromCache: false,
    cache: {},
    outcome: 'pending',
    claimed: false,
    records: [],
  };
  state.currentHopByRequestId.set(event.requestId, hop);
  state.hopsById.set(hop.id, hop);
  const key = hopKey(hop.method, hop.url);
  const hops = state.hopsByKey.get(key) ?? [];
  hops.push(hop);
  state.hopsByKey.set(key, hops);
  return hop;
}

function attachWaitingRecords<T>(state: LedgerState<T>, hop: CdpHop<T>): void {
  const waiting = state.unlinked.filter(
    (record) =>
      !record.consumed &&
      record.snapshot.networkId === hop.requestId &&
      hopKey(record.snapshot.method, record.snapshot.url) ===
        hopKey(hop.method, hop.url)
  );
  for (const record of waiting) {
    record.hopId = hop.id;
    hop.records.push(record);
  }
  state.unlinked = state.unlinked.filter(
    (record) => record.hopId === undefined
  );
}

function candidateHops<T>(
  state: LedgerState<T>,
  response: PlaywrightResponseIdentity
): CdpHop<T>[] {
  const hops = state.hopsByKey.get(hopKey(response.method, response.url));
  return (hops ?? []).filter(
    (hop) =>
      !hop.claimed &&
      (hop.status === undefined || hop.status === response.status)
  );
}

function pickHopByStartTime<T>(
  hops: CdpHop<T>[],
  startTimeMs: number
): { hop?: CdpHop<T>; reason?: PausedResponseUnmatchedReason } {
  let best: CdpHop<T> | undefined;
  let bestDelta = Number.POSITIVE_INFINITY;
  for (const hop of hops) {
    if (!hop.responseReceived) continue;
    const expected = expectedPlaywrightStartTimeMs(hop);
    if (expected === undefined) continue;
    const delta = Math.abs(expected - startTimeMs);
    if (delta <= START_TIME_MATCH_TOLERANCE_MS && delta < bestDelta) {
      best = hop;
      bestDelta = delta;
    }
  }
  return best ? { hop: best } : { reason: 'start_time_mismatch' };
}

function pickHop<T>(
  hops: CdpHop<T>[],
  startTimeMs: number | undefined
): { hop?: CdpHop<T>; reason?: PausedResponseUnmatchedReason } {
  if (isPositiveNumber(startTimeMs)) {
    return pickHopByStartTime(hops, startTimeMs);
  }
  // Without a start time only elimination is exact: a single candidate left.
  const complete = hops.filter((hop) => hop.responseReceived);
  return complete.length === 1 ? { hop: complete[0] } : { reason: 'ambiguous' };
}

function takeHopRecord<T>(
  hop: CdpHop<T>,
  status: number
): PausedResponseRecord<T> | undefined {
  const record = hop.records.find(
    (candidate) => !candidate.consumed && candidate.snapshot.status === status
  );
  if (record) record.consumed = true;
  return record;
}

function takeUnlinkedRecord<T>(
  state: LedgerState<T>,
  response: PlaywrightResponseIdentity
): PausedResponseRecord<T> | undefined {
  const key = hopKey(response.method, response.url);
  const matches = state.unlinked.filter(
    (record) =>
      !record.consumed &&
      record.snapshot.status === response.status &&
      hopKey(record.snapshot.method, record.snapshot.url) === key
  );
  let best: PausedResponseRecord<T> | undefined;
  let bestDelta = Number.POSITIVE_INFINITY;
  for (const record of matches) {
    const started = record.snapshot.startTimeMs;
    const delta =
      isPositiveNumber(started) && isPositiveNumber(response.startTimeMs)
        ? Math.abs(started - response.startTimeMs)
        : Number.POSITIVE_INFINITY;
    if (!best || delta < bestDelta) {
      best = record;
      bestDelta = delta;
    }
  }
  if (best) best.consumed = true;
  return best;
}

function claimFromLedger<T>(
  state: LedgerState<T>,
  response: PlaywrightResponseIdentity
): PausedResponseClaim<T> {
  const candidates = candidateHops(state, response);
  const picked = pickHop(
    candidates.filter((hop) => hop.responseReceived),
    response.startTimeMs
  );
  if (picked.hop) {
    picked.hop.claimed = true;
    const record = takeHopRecord(picked.hop, response.status);
    return record
      ? { kind: 'paused', record, hopId: picked.hop.id }
      : { kind: 'unpaused', hopId: picked.hop.id };
  }
  const unlinked = takeUnlinkedRecord(state, response);
  if (unlinked) return { kind: 'unlinked', record: unlinked };
  if (
    candidates.length === 0 ||
    candidates.some((hop) => !hop.responseReceived)
  ) {
    return { kind: 'pending' };
  }
  return { kind: 'unmatched', reason: picked.reason ?? 'no_candidate' };
}

export function createCdpRequestLedger<T>(): CdpRequestLedger<T> {
  let state = createLedgerState<T>();
  const finish = (requestId: string, outcome: CdpHopOutcome) => {
    const hop = state.currentHopByRequestId.get(requestId);
    if (hop) hop.outcome = outcome;
    state.servedFromCache.delete(requestId);
  };
  return {
    requestWillBeSent(event) {
      attachWaitingRecords(state, openHop(state, event));
    },
    responseReceived(event) {
      const hop = state.currentHopByRequestId.get(event.requestId);
      if (hop) applyResponseEvidence(state, hop, event);
    },
    requestServedFromCache(requestId) {
      state.servedFromCache.add(requestId);
    },
    loadingFinished(requestId) {
      finish(requestId, 'finished');
    },
    loadingFailed(requestId) {
      finish(requestId, 'failed');
    },
    pause(networkId, snapshot, capture) {
      const record: PausedResponseRecord<T> = {
        snapshot: { ...snapshot, ...(networkId ? { networkId } : {}) },
        capture,
        consumed: false,
      };
      state.all.push(record);
      const hop =
        networkId === undefined
          ? undefined
          : state.currentHopByRequestId.get(networkId);
      if (
        hop &&
        hopKey(hop.method, hop.url) === hopKey(snapshot.method, snapshot.url)
      ) {
        record.hopId = hop.id;
        hop.records.push(record);
      } else {
        state.unlinked.push(record);
      }
      return record;
    },
    claim(response) {
      return claimFromLedger(state, response);
    },
    unconsumed() {
      return state.all.filter(({ consumed }) => !consumed);
    },
    lifecycleOf(record) {
      const hop =
        record.hopId === undefined
          ? undefined
          : state.hopsById.get(record.hopId);
      return {
        linked: hop !== undefined,
        outcome: hop?.outcome ?? 'unknown',
        servedFromCache: hop?.servedFromCache ?? false,
        fromDiskCache: hop?.cache.fromDiskCache === true,
      };
    },
    clear() {
      state = createLedgerState<T>();
    },
  };
}

type EvidenceSignal = {
  getVersion: () => number;
  waitForChange: (version: number, timeoutMs: number) => Promise<void>;
};

/**
 * Attributes a Playwright response, waiting for the CDP lifecycle events of the
 * candidate requests when they have not arrived yet. Never guesses: a response
 * that cannot be tied to one request is `unmatched` and consumes nothing.
 */
export async function resolvePausedClaim<T>(
  ledger: Pick<CdpRequestLedger<T>, 'claim'>,
  response: PlaywrightResponseIdentity,
  signal: EvidenceSignal,
  options: { timeoutMs?: number; now?: () => number } = {}
): Promise<Exclude<PausedResponseClaim<T>, { kind: 'pending' }>> {
  const now = options.now ?? (() => performance.now());
  const deadline =
    now() + (options.timeoutMs ?? PAUSED_CLAIM_EVIDENCE_TIMEOUT_MS);
  while (true) {
    const observed = signal.getVersion();
    const claim = ledger.claim(response);
    if (claim.kind !== 'pending') return claim;
    const remaining = deadline - now();
    if (remaining <= 0)
      return { kind: 'unmatched', reason: 'evidence_timeout' };
    await signal.waitForChange(observed, remaining);
  }
}
