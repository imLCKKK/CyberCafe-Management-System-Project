import test from 'node:test';
import { readFileSync } from 'node:fs';
import { createHash } from 'node:crypto';
import { captureStats } from './capture.js';
import assert from 'node:assert/strict';
import { createOpggService, findStatsAction, flightRecords, normalizeStatistics, parseProfile } from './opgg.js';
import { createStatsMiddleware } from './statsMiddleware.js';
import { opggUrl } from './shared.js';

const seasonId = '8102cd81-43a0-d0d7-bd59-47b8fe9bed1b';
const profile = { gameName: 'Player', tagLine: 'VN1', policy: 'PUBLIC', platform: 'pc', competitiveTier: 14, lastUpdatedAt: '2026-10-04T10:55:31Z' };
const raw = { gameName: 'Player', tagLine: 'VN1', platform: 'pc', playerStatistics: { gameCount: 48, wins: 25, draws: 1, defeats: 22, rounds: 1012, damage: 166157, headShots: 523, bodyShots: 1497, legShots: 112, kills: 858, deaths: 667, assists: 192 } };
const context = { profile, scope: 'V26 - ACT5 · Competitive' };
const actionId = 'a'.repeat(40);
const script = `createServerReference)("${'b'.repeat(40)}",x.callServer,void 0,x.findSourceMapURL,"getPlayerProfile"),a=(0,x.createServerReference)("${actionId}",x.callServer,void 0,x.findSourceMapURL,"getPlayerStatistics")`;
const cdn = 'https://c-valorant-web-v2.op.gg/prod/_next/static/chunks/';
function html(record = profile) {
  const tree = ['$', 'div', null, { profile: record, children: { queueId: 'competitive', seasonId, seasonOptions: [{ label: 'V26 - ACT5', value: seasonId }] } }];
  // Include a byte-counted text row directly before JSON, as the live page does.
  const text = 'Tiếng Việt';
  const flight = `:HL["style"]\n2:T${Buffer.byteLength(text).toString(16)},${text}3:${JSON.stringify(tree)}\n`;
  return `<script src="${cdn}shared-test.js"></script><script src="${cdn}app/%5Blocale%5D/valorant/profile/%5Bplayer%5D/page-test.js"></script><script>self.__next_f.push(${JSON.stringify([1, flight])})</script>`;
}

test('parses public page identity and season without evaluating script; rejects private and mismatched identity', () => {
  const result = parseProfile(html(), 'Player#VN1');
  assert.equal(result.seasonId, seasonId);
  assert.equal(result.scope, context.scope);
  assert.equal(result.scripts.length, 2);
  assert.throws(() => parseProfile(html({ ...profile, policy: 'PRIVATE' }), 'Player#VN1'), { status: 403 });
  assert.throws(() => parseProfile(html(), 'Other#VN1'), { status: 409 });
  assert.throws(() => parseProfile('<html>login or challenge</html>', 'Player#VN1'), { status: 502 });
  assert.deepEqual(flightRecords('1:{"x":4}\n2:not-json\n'), [{ x: 4 }]);
  assert.equal(findStatsAction(script), actionId, 'must not select the adjacent profile action');
  assert.equal(findStatsAction('createServerReference)("abc",x,"patchPlayerPolicy")'), null);
});

test('calculates all four metrics from aggregate totals with draw included and correct KDA', () => {
  const result = normalizeStatistics(raw, context, 'Player#VN1', new Date('2026-10-09T00:00:00Z'));
  assert.equal(result.winRate, 52.08);
  assert.equal(result.headshotRate, 24.53);
  assert.equal(result.damagePerRound, 164.19);
  assert.equal(result.kda, 1.57);
  assert.equal(result.source, 'opgg');
  assert.notEqual(result.fetchedAt, result.sourceUpdatedAt);
  const missing = normalizeStatistics({ ...raw, playerStatistics: { gameCount: 1, wins: 0, deaths: 0, kills: 1, assists: 0 } }, context, 'Player#VN1');
  assert.equal(missing.winRate, 0);
  assert.equal(missing.kda, null);
  assert.equal(missing.damagePerRound, null);
  assert.equal(missing.headshotRate, null);
  const empty = normalizeStatistics({ ...raw, playerStatistics: { gameCount: 0 } }, context, 'Player#VN1');
  for (const key of ['winRate', 'headshotRate', 'damagePerRound', 'kda']) assert.equal(empty[key], null);
  assert.throws(() => normalizeStatistics({ ...raw, playerStatistics: { ...raw.playerStatistics, wins: 999 } }, context, 'Player#VN1'));
  assert.throws(() => normalizeStatistics(raw, context, 'Wrong#VN1'));
});

test('discovers streamed import/string chunks missing from HTML script tags and reads referenced rank metadata', () => {
  const tier = { id: 14, name: 'Gold', division: 3, i18n: 'tiers:gold' };
  const tree = { profile, queueId: 'competitive', seasonId, seasonOptions: [{ label: 'V26 - ACT5', value: seasonId }], meta: { tiers: '$8' } };
  const flight = `1:I[123,["$2","$3"],"default"]\n2:"static/chunks/shared-test.js"\n3:"static/chunks/app/%5Blocale%5D/valorant/profile/%5Bplayer%5D/page-current.js"\n4:${JSON.stringify(tree)}\n8:${JSON.stringify([tier])}\n`;
  const page = `<script src="${cdn}main-app.js"></script><script>self.__next_f.push(${JSON.stringify([1, flight])})</script>`;
  const parsed = parseProfile(page, 'Player#VN1');
  assert.ok(parsed.scripts[0].endsWith('page-current.js'));
  assert.ok(parsed.scripts.some(url => url.endsWith('shared-test.js')));
  assert.deepEqual(parsed.rank, { tier: 14, name: 'Gold', division: 3, label: 'Gold 3' });
  assert.equal(normalizeStatistics(raw, parsed, 'Player#VN1').rank.label, 'Gold 3');
  const absent = normalizeStatistics({ ...raw, playerStatistics: null }, parsed, 'Player#VN1');
  assert.equal(absent.rank.label, 'Gold 3');
  assert.equal(absent.matches, null, 'Missing statistics must not imply zero games');
  for (const key of ['winRate', 'headshotRate', 'damagePerRound', 'kda']) assert.equal(absent[key], null);
});

test('full adapter flow discovers read-only action, caches results, deduplicates work and refreshes after TTL', async () => {
  let calls = [], now = Date.parse('2026-10-09T00:00:00Z');
  const service = createOpggService({ clock: () => now, fetcher: async (url, options) => {
    calls.push(url);
    assert.equal(options.redirect, 'error');
    if (url.startsWith(cdn)) return new Response(script);
    assert.equal(url, opggUrl('Player#VN1'));
    if (options.method === 'POST') {
      assert.equal(options.headers['Next-Action'], actionId);
      assert.deepEqual(JSON.parse(options.body), [{ gameName: 'Player', tagLine: 'VN1', seasonId, queueId: 'competitive' }]);
      return new Response(`0:{"a":"$@1"}\n1:${JSON.stringify(raw)}\n`);
    }
    return new Response(html());
  } });
  const [a, b] = await Promise.all([service.get('Player#VN1'), service.get('player#vn1')]);
  assert.deepEqual(b, { ...a, riotId: 'player#vn1' });
  assert.equal(calls.length, 3);
  assert.equal((await service.get('PLAYER#VN1')).fetchedAt, a.fetchedAt);
  assert.equal(calls.length, 3);
  now += 600001;
  await service.get('Player#VN1'); assert.equal(calls.length, 5, 'reuse action for unchanged asset version');
});

test('upstream denial is surfaced and briefly cached; no authentication bypass or retry loop', async () => {
  let calls = 0;
  const service = createOpggService({ fetcher: async () => { calls++; return new Response('', { status: 403 }); } });
  await assert.rejects(service.get('Player#VN1'), { status: 403 });
  await assert.rejects(service.get('Player#VN1'), { status: 403 });
  assert.equal(calls, 1);
  await assert.rejects(service.get('https://evil.example'), { status: 400 });
  assert.equal(calls, 1);
});

test('temporary profile failure retries once within the lookup, then caches the error for 30 seconds', async () => {
  let now = 0, calls = 0;
  const service = createOpggService({ clock: () => now, fetcher: async () => {
    calls++;
    return new Response(null, { status: 503 });
  } });
  for (const id of ['Player#VN1', 'PLAYER#vn1']) await assert.rejects(service.get(id), { status: 502 });
  assert.equal(calls, 2);
  now = 30000;
  await assert.rejects(service.get('Player#VN1'), { status: 502 });
  assert.equal(calls, 4);
});

test('provider cooldown and rate limit never trigger an automatic retry', async () => {
  for (const status of [429, 503]) {
    let calls = 0;
    const service = createOpggService({ fetcher: async () => {
      calls++;
      return new Response(null, { status, headers: { 'Retry-After': '60' } });
    } });
    await assert.rejects(service.get('Player#VN1'), { status: status === 429 ? 429 : 502 });
    assert.equal(calls, 1);
  }
});

test('a 120-second provider cooldown survives the ordinary error TTL and casing changes', async () => {
  const start = Date.UTC(2026, 11, 3, 12);
  for (const header of ['120', new Date(start + 120000).toUTCString(), 'Thu Dec  3 12:02:00 2026']) {
    let now = start;
    const calls = [];
    const service = createOpggService({ clock: () => now, fetcher: async () => {
      calls.push(now - start);
      return new Response(null, { status: 429, headers: { 'Retry-After': header } });
    } });
    const middleware = createStatsMiddleware(service);
    async function refresh(id) {
      const headers = {};
      const res = { setHeader: (name, value) => { headers[name] = value; }, end() {} };
      await middleware({ url: '/api/valorant/opgg/stats?' + new URLSearchParams({ riotId: id }), method: 'GET' },
        res, () => assert.fail());
      assert.equal(res.statusCode, 429);
      return Date.parse(headers['Retry-After']);
    }
    assert.equal(await refresh('Player#VN1'), start + 120000);
    now = start + 31000;
    assert.equal(await refresh('player#vn1'), start + 120000);
    now = start + 119999;
    assert.equal(await refresh('PLAYER#VN1'), start + 120000);
    assert.deepEqual(calls, [0]);
    now = start + 120000;
    await refresh('Player#VN1');
    assert.deepEqual(calls, [0, 120000]);
  }
});

test('missing or invalid provider Retry-After falls back to a 60-second cooldown', async () => {
  for (const headers of [{}, { 'Retry-After': 'invalid' }, { 'Retry-After': 'Jan 1' }]) {
    let now = 0, calls = 0;
    const service = createOpggService({ clock: () => now, fetcher: async () => {
      calls++;
      return new Response(null, { status: 429, headers });
    } });
    await assert.rejects(service.get('Player#VN1'), { status: 429, retryAt: 60000 });
    now = 59999;
    await assert.rejects(service.get('Player#VN1'), { status: 429, retryAt: 60000 });
    assert.equal(calls, 1);
    now = 60000;
    await assert.rejects(service.get('Player#VN1'), { status: 429, retryAt: 120000 });
    assert.equal(calls, 2);
  }
});

test('filling the bounded cache does not evict an active provider cooldown', async () => {
  let now = 0, calls = 0;
  const service = createOpggService({ clock: () => now, fetcher: async () => {
    calls++;
    return new Response(null, { status: 429, headers: { 'Retry-After': '600' } });
  } });
  for (let i = 0; i < 200; i++) {
    now = Math.floor(i / 30) * 60000;
    await assert.rejects(service.get(`Player${i}#VN1`), { status: 429 });
  }
  await assert.rejects(service.get('Other#VN1'), { status: 429, retryAt: 600000 });
  await assert.rejects(service.get('player0#vn1'), { status: 429, retryAt: 600000 });
  assert.equal(calls, 200);
  now = 600000;
  await assert.rejects(service.get('Player0#VN1'), { status: 429, retryAt: 1200000 });
  assert.equal(calls, 201);
});

test('HTTP handler returns normalized JSON, validation errors, and disallows mutation methods', async () => {
  const middleware = createStatsMiddleware({ get: async (id) => {
    assert.equal(id, 'Player#VN1'); return { source: 'opgg' };
  } });
  const response = () => ({ headers: {}, statusCode: 200, setHeader(k, v) { this.headers[k] = v; }, end(body) { this.body = body; } });
  const ok = response();
  await middleware({ url: '/api/valorant/opgg/stats?riotId=Player%23VN1', method: 'GET' }, ok, () => assert.fail());
  assert.equal(JSON.parse(ok.body).source, 'opgg');
  assert.equal(ok.headers['Cache-Control'], 'no-store');
  const denied = response();
  await middleware({ url: '/api/valorant/opgg/stats', method: 'POST' }, denied, () => assert.fail());
  assert.equal(denied.statusCode, 405);
  const invalid = response();
  await createStatsMiddleware()({ url: '/api/valorant/opgg/stats', method: 'GET' }, invalid, () => assert.fail());
  assert.equal(invalid.statusCode, 400);
});

test('fixture matches the shared Node/.NET canonical snapshot hash vector', () => {
  const vector = JSON.parse(readFileSync(new URL('./fixtures/snapshot-hash.json', import.meta.url)));
  const { stats, provenance: proof } = vector.canonical;
  const canonical = captureStats({ ...stats, rank: { label: stats.rank.label, ...stats.rank } },
    stats.riotId, proof.origin, proof.snapshotId, proof.capturedAtUtc);
  assert.equal(canonical, JSON.stringify(vector.canonical));
  assert.equal('sha256:' + createHash('sha256').update(canonical).digest('hex'), vector.snapshotSha256);
});
