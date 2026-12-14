import assert from 'node:assert/strict';
import test from 'node:test';
import {
  createCdpRequestLedger,
  expectedPlaywrightStartTimeMs,
  resolvePausedClaim,
  type CdpRequestLedger,
} from './security-passive-capture-correlation.ts';
import { createCdpActivitySignal } from './security-passive-capture-policy.ts';
import type { PausedBinaryResponseSnapshot } from './security-passive-capture-policy.ts';

const origin = 'https://localhost:18444';
const fontUrl = `${origin}/assets/inter-latin-4a1b2c3d.woff2`;

type Ledger = CdpRequestLedger<string>;

function snapshot(
  url: string,
  status = 200,
  startTimeMs?: number
): PausedBinaryResponseSnapshot {
  return {
    url,
    method: 'GET',
    status,
    statusText: 'OK',
    requestHeaders: {},
    responseHeaders: [{ name: 'content-type', value: 'font/woff2' }],
    binary: true,
    ...(startTimeMs === undefined ? {} : { startTimeMs }),
  };
}

type Lifecycle = {
  id: string;
  url?: string;
  /** requestWillBeSent `timestamp`, seconds on the monotonic clock. */
  timestamp: number;
  /** requestWillBeSent `wallTime`, epoch seconds. */
  wallTime: number;
  /** Network time `requestTime`, seconds on the monotonic clock. */
  requestTime: number;
  status?: number;
};

/** Request that went through the network: CDP paused it, then it finished. */
function networkRequest(ledger: Ledger, life: Lifecycle, body: string) {
  const url = life.url ?? fontUrl;
  const status = life.status ?? 200;
  ledger.requestWillBeSent({
    requestId: life.id,
    url,
    method: 'GET',
    timestamp: life.timestamp,
    wallTime: life.wallTime,
  });
  const record = ledger.pause(
    life.id,
    snapshot(url, status, life.wallTime * 1e3),
    Promise.resolve(body)
  );
  ledger.responseReceived({
    requestId: life.id,
    status,
    requestTime: life.requestTime,
  });
  ledger.loadingFinished(life.id);
  return {
    record,
    playwright: {
      url,
      method: 'GET',
      status,
      startTimeMs: (life.requestTime - life.timestamp + life.wallTime) * 1e3,
    },
  };
}

/** Request answered from the memory cache: CDP never pauses it. */
function cachedRequest(ledger: Ledger, life: Lifecycle) {
  const url = life.url ?? fontUrl;
  const status = life.status ?? 200;
  ledger.requestWillBeSent({
    requestId: life.id,
    url,
    method: 'GET',
    timestamp: life.timestamp,
    wallTime: life.wallTime,
  });
  ledger.requestServedFromCache(life.id);
  ledger.responseReceived({
    requestId: life.id,
    status,
    requestTime: life.requestTime,
    cache: { fromDiskCache: true },
  });
  ledger.loadingFinished(life.id);
  return {
    playwright: {
      url,
      method: 'GET',
      status,
      // Playwright reports the wall time of a request served from the cache.
      startTimeMs: life.wallTime * 1e3,
    },
  };
}

const first: Lifecycle = {
  id: '100.1',
  timestamp: 5000.1,
  wallTime: 1_765_000_000.1,
  requestTime: 5000.112,
};
const second: Lifecycle = {
  id: '100.2',
  timestamp: 5000.13,
  wallTime: 1_765_000_000.13,
  requestTime: 5000.141,
};

test('keeps the cached response from consuming the paused record of another request with the same URL', () => {
  const ledger: Ledger = createCdpRequestLedger();
  const network = networkRequest(ledger, first, 'network-body');
  const cached = cachedRequest(ledger, second);

  // The cached response reaches Playwright first and shares URL, method and status.
  const cachedClaim = ledger.claim(cached.playwright);
  assert.equal(cachedClaim.kind, 'unpaused');
  assert.equal(ledger.unconsumed().length, 1);

  const networkClaim = ledger.claim(network.playwright);
  assert.equal(networkClaim.kind, 'paused');
  assert.ok(networkClaim.kind === 'paused');
  assert.equal(networkClaim.record, network.record);
  assert.equal(ledger.unconsumed().length, 0);
});

test('attributes each response to its own request whichever arrives first', () => {
  const ledger: Ledger = createCdpRequestLedger();
  const cached = cachedRequest(ledger, first);
  const network = networkRequest(ledger, second, 'network-body');

  const networkClaim = ledger.claim(network.playwright);
  const cachedClaim = ledger.claim(cached.playwright);

  assert.ok(networkClaim.kind === 'paused');
  assert.equal(networkClaim.record.snapshot.startTimeMs, second.wallTime * 1e3);
  assert.equal(cachedClaim.kind, 'unpaused');
  assert.equal(ledger.unconsumed().length, 0);
});

test('leaves the record of a response Playwright never reported unconsumed', () => {
  const ledger: Ledger = createCdpRequestLedger();
  const lost = networkRequest(ledger, first, 'lost-body');
  const cached = cachedRequest(ledger, second);

  // Only the cached response is reported; it must not take the lost record.
  assert.equal(ledger.claim(cached.playwright).kind, 'unpaused');

  const orphans = ledger.unconsumed();
  assert.deepEqual(orphans, [lost.record]);
  assert.equal(orphans[0].consumed, false);
  assert.deepEqual(ledger.lifecycleOf(orphans[0]), {
    linked: true,
    outcome: 'finished',
    servedFromCache: false,
    fromDiskCache: false,
  });
});

test('does not give the record of a cached request to a later Playwright response for the network one', () => {
  const ledger: Ledger = createCdpRequestLedger();
  const network = networkRequest(ledger, first, 'network-body');
  const cached = cachedRequest(ledger, second);

  assert.ok(ledger.claim(network.playwright).kind === 'paused');
  assert.equal(ledger.claim(cached.playwright).kind, 'unpaused');
  assert.equal(ledger.unconsumed().length, 0);
});

test('hands a record to one Playwright response at most', () => {
  const ledger: Ledger = createCdpRequestLedger();
  const network = networkRequest(ledger, first, 'network-body');

  assert.equal(ledger.claim(network.playwright).kind, 'paused');
  const again = ledger.claim(network.playwright);

  assert.notEqual(again.kind, 'paused');
  assert.notEqual(again.kind, 'unlinked');
  assert.equal(ledger.unconsumed().length, 0);
});

test('pairs repeated network requests one-to-one by their own timing', () => {
  const ledger: Ledger = createCdpRequestLedger();
  const a = networkRequest(ledger, first, 'a');
  const b = networkRequest(ledger, second, 'b');

  // Playwright reports only the later request; the earlier one stays orphaned.
  const claim = ledger.claim(b.playwright);

  assert.ok(claim.kind === 'paused');
  assert.equal(claim.record, b.record);
  assert.deepEqual(ledger.unconsumed(), [a.record]);
});

test('does not match a response whose timing belongs to no request', () => {
  const ledger: Ledger = createCdpRequestLedger();
  const network = networkRequest(ledger, first, 'a');

  const claim = ledger.claim({
    ...network.playwright,
    startTimeMs: network.playwright.startTimeMs + 25,
  });

  assert.deepEqual(claim, { kind: 'unmatched', reason: 'start_time_mismatch' });
  assert.equal(ledger.unconsumed().length, 1);
});

test('refuses to guess between several requests when the start time is unknown', () => {
  const ledger: Ledger = createCdpRequestLedger();
  const a = networkRequest(ledger, first, 'a');
  networkRequest(ledger, second, 'b');

  const claim = ledger.claim({ ...a.playwright, startTimeMs: undefined });

  assert.deepEqual(claim, { kind: 'unmatched', reason: 'ambiguous' });
  assert.equal(ledger.unconsumed().length, 2);
});

test('takes the only remaining request by elimination when the start time is unknown', () => {
  const ledger: Ledger = createCdpRequestLedger();
  const a = networkRequest(ledger, first, 'a');
  const claim = ledger.claim({ ...a.playwright, startTimeMs: -1 });

  assert.ok(claim.kind === 'paused');
  assert.equal(claim.record, a.record);
});

test('does not consume a record whose status differs from the response', () => {
  const ledger: Ledger = createCdpRequestLedger();
  const network = networkRequest(ledger, first, 'a');

  const claim = ledger.claim({ ...network.playwright, status: 404 });

  assert.equal(claim.kind, 'pending');
  assert.equal(ledger.unconsumed().length, 1);
});

test('waits for the request lifecycle before attributing a response', () => {
  const ledger: Ledger = createCdpRequestLedger();
  ledger.requestWillBeSent({
    requestId: first.id,
    url: fontUrl,
    method: 'GET',
    timestamp: first.timestamp,
    wallTime: first.wallTime,
  });
  const record = ledger.pause(
    first.id,
    snapshot(fontUrl),
    Promise.resolve('a')
  );
  const identity = {
    url: fontUrl,
    method: 'GET',
    status: 200,
    startTimeMs: (first.requestTime - first.timestamp + first.wallTime) * 1e3,
  };

  assert.deepEqual(ledger.claim(identity), { kind: 'pending' });
  assert.equal(record.consumed, false);

  ledger.responseReceived({
    requestId: first.id,
    status: 200,
    requestTime: first.requestTime,
  });
  assert.equal(ledger.claim(identity).kind, 'paused');
});

test('resolvePausedClaim retries on lifecycle events and then gives up without guessing', async () => {
  const ledger: Ledger = createCdpRequestLedger();
  const signal = createCdpActivitySignal();
  ledger.requestWillBeSent({
    requestId: first.id,
    url: fontUrl,
    method: 'GET',
    timestamp: first.timestamp,
    wallTime: first.wallTime,
  });
  ledger.pause(first.id, snapshot(fontUrl), Promise.resolve('a'));
  const identity = {
    url: fontUrl,
    method: 'GET',
    status: 200,
    startTimeMs: (first.requestTime - first.timestamp + first.wallTime) * 1e3,
  };

  const pending = resolvePausedClaim(ledger, identity, signal, {
    timeoutMs: 2_000,
  });
  ledger.responseReceived({
    requestId: first.id,
    status: 200,
    requestTime: first.requestTime,
  });
  signal.notify();
  assert.equal((await pending).kind, 'paused');

  const silent: Ledger = createCdpRequestLedger();
  silent.requestWillBeSent({
    requestId: second.id,
    url: fontUrl,
    method: 'GET',
    timestamp: second.timestamp,
    wallTime: second.wallTime,
  });
  silent.pause(second.id, snapshot(fontUrl), Promise.resolve('b'));
  const timedOut = await resolvePausedClaim(silent, identity, signal, {
    timeoutMs: 20,
  });
  assert.deepEqual(timedOut, { kind: 'unmatched', reason: 'evidence_timeout' });
  assert.equal(silent.unconsumed().length, 1);
});

test('ties the paused record of each redirect hop to that hop', () => {
  const ledger: Ledger = createCdpRequestLedger();
  const redirectUrl = `${origin}/old.png`;
  ledger.requestWillBeSent({
    requestId: 'r1',
    url: redirectUrl,
    method: 'GET',
    timestamp: 7000.1,
    wallTime: 1_765_000_100.1,
  });
  const redirectRecord = ledger.pause(
    'r1',
    snapshot(redirectUrl, 301),
    Promise.resolve('redirect')
  );
  ledger.requestWillBeSent({
    requestId: 'r1',
    url: fontUrl,
    method: 'GET',
    timestamp: 7000.2,
    wallTime: 1_765_000_100.2,
    redirectResponse: { status: 301, timing: { requestTime: 7000.11 } },
  });
  const finalRecord = ledger.pause(
    'r1',
    snapshot(fontUrl, 200),
    Promise.resolve('final')
  );
  ledger.responseReceived({
    requestId: 'r1',
    status: 200,
    requestTime: 7000.21,
  });

  const redirectClaim = ledger.claim({
    url: redirectUrl,
    method: 'GET',
    status: 301,
    startTimeMs: (7000.11 - 7000.1 + 1_765_000_100.1) * 1e3,
  });
  const finalClaim = ledger.claim({
    url: fontUrl,
    method: 'GET',
    status: 200,
    startTimeMs: (7000.21 - 7000.2 + 1_765_000_100.2) * 1e3,
  });

  assert.ok(redirectClaim.kind === 'paused');
  assert.equal(redirectClaim.record, redirectRecord);
  assert.ok(finalClaim.kind === 'paused');
  assert.equal(finalClaim.record, finalRecord);
});

test('links a paused record that arrives before its request, and never steals a linked one', () => {
  const ledger: Ledger = createCdpRequestLedger();
  const early = ledger.pause(
    first.id,
    snapshot(fontUrl, 200, first.wallTime * 1e3),
    Promise.resolve('early')
  );
  const other = networkRequest(ledger, second, 'other');
  assert.equal(early.hopId, undefined);

  ledger.requestWillBeSent({
    requestId: first.id,
    url: fontUrl,
    method: 'GET',
    timestamp: first.timestamp,
    wallTime: first.wallTime,
  });
  ledger.responseReceived({
    requestId: first.id,
    status: 200,
    requestTime: first.requestTime,
  });

  // A response that fits no request must not take the linked records.
  assert.equal(
    ledger.claim({ ...other.playwright, startTimeMs: 1 }).kind,
    'unmatched'
  );
  const claim = ledger.claim({
    url: fontUrl,
    method: 'GET',
    status: 200,
    startTimeMs: (first.requestTime - first.timestamp + first.wallTime) * 1e3,
  });
  assert.ok(claim.kind === 'paused');
  assert.equal(claim.record, early);
});

test('falls back to identity only for records that have no request to link to', () => {
  const ledger: Ledger = createCdpRequestLedger();
  const orphan = ledger.pause(
    undefined,
    snapshot(fontUrl, 200, 1_765_000_000_000),
    Promise.resolve('no-network-id')
  );

  const claim = ledger.claim({
    url: fontUrl,
    method: 'GET',
    status: 200,
    startTimeMs: 1_765_000_000_003,
  });

  assert.ok(claim.kind === 'unlinked');
  assert.equal(claim.record, orphan);
  assert.equal(ledger.unconsumed().length, 0);
});

test('mirrors how Playwright derives the request start time', () => {
  const hop = {
    timestampS: 10,
    wallTimeS: 1_765_000_000.5,
    requestTimeS: 10.25,
    servedFromCache: false,
  };
  assert.equal(
    expectedPlaywrightStartTimeMs(hop),
    (10.25 - 10 + 1_765_000_000.5) * 1e3
  );
  assert.equal(
    expectedPlaywrightStartTimeMs({ ...hop, servedFromCache: true }),
    1_765_000_000.5 * 1e3
  );
  assert.equal(
    expectedPlaywrightStartTimeMs({ ...hop, requestTimeS: undefined }),
    1_765_000_000.5 * 1e3
  );
  assert.equal(
    expectedPlaywrightStartTimeMs({ ...hop, wallTimeS: undefined }),
    undefined
  );
});

test('clear forgets every request and record', () => {
  const ledger: Ledger = createCdpRequestLedger();
  const network = networkRequest(ledger, first, 'a');
  ledger.clear();

  assert.equal(ledger.unconsumed().length, 0);
  assert.equal(ledger.claim(network.playwright).kind, 'pending');
});
