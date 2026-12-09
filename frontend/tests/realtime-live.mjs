import assert from 'node:assert/strict';
import { writeFile } from 'node:fs/promises';
import path from 'node:path';
import { createSignalRClient } from '../src/shared/realtime/sharedRealtime.js';
import { cdp, evaluate, until, socket, go, input, click, sleep, origin, outputDir, screenshot } from './cdp.mjs';

// Real browser SDK -> Vite WebSocket proxy -> Kestrel -> isolated SQL. No Fetch interception.
const api = process.env.REALTIME_LIVE_API_URL;
if (!api) throw Error('Run through tests/run-realtime-live.mjs.');
async function request(route, token, method = 'GET', body, key) {
  const response = await fetch(api + route, { method, headers: {
    ...(token ? { Authorization: `Bearer ${token}` } : {}),
    ...(body ? { 'Content-Type': 'application/json' } : {}),
    ...(key ? { 'Idempotency-Key': key } : {}),
  }, body: body ? JSON.stringify(body) : undefined });
  const text = await response.text();
  return { status: response.status, body: text ? JSON.parse(text) : null };
}
async function login(username) {
  const result = await request('/api/auth/login', null, 'POST', { username: username === 'Waiter' ? 'waiter01' : 'admin', password: `${username}-check-password-2026!` });
  assert.equal(result.status, 200); return result.body.accessToken;
}
async function waitFor(predicate, label, timeout = 30000) {
  const deadline = Date.now() + timeout;
  while (Date.now() < deadline) { if (await predicate()) return; await sleep(40); }
  throw Error(`Timed out: ${label}`);
}
// Separate browser context so shared auth localStorage does not replace A's session.
async function openPeer() {
  const version = await fetch(`http://127.0.0.1:${process.env.FRONTEND_CDP_PORT}/json/version`).then(r => r.json());
  const browser = new WebSocket(version.webSocketDebuggerUrl);
  await new Promise((resolve, reject) => { browser.onopen = resolve; browser.onerror = reject; });
  let browserSerial = 0;
  const browserPending = new Map();
  browser.onmessage = ({ data }) => {
    const message = JSON.parse(data), task = browserPending.get(message.id);
    if (!task) return;
    browserPending.delete(message.id); clearTimeout(task.timer);
    message.error ? task.reject(Error(message.error.message)) : task.resolve(message.result);
  };
  const browserCommand = (method, params = {}) => new Promise((resolve, reject) => {
    const id = ++browserSerial;
    const timer = setTimeout(() => { browserPending.delete(id); reject(Error(`Browser CDP timeout: ${method}`)); }, 15000);
    browserPending.set(id, { resolve, reject, timer }); browser.send(JSON.stringify({ id, method, params }));
  });
  const { browserContextId } = await browserCommand('Target.createBrowserContext');
  const { targetId } = await browserCommand('Target.createTarget', { url: 'about:blank', browserContextId });
  const targets = await fetch(`http://127.0.0.1:${process.env.FRONTEND_CDP_PORT}/json/list`).then(r => r.json());
  const ws = new WebSocket(targets.find(target => target.id === targetId).webSocketDebuggerUrl);
  await new Promise((resolve, reject) => { ws.onopen = resolve; ws.onerror = reject; });
  let serial = 0;
  const pending = new Map();
  ws.onmessage = ({ data }) => {
    const message = JSON.parse(data);
    const task = pending.get(message.id);
    if (!task) return;
    pending.delete(message.id); clearTimeout(task.timer);
    message.error ? task.reject(Error(message.error.message)) : task.resolve(message.result);
  };
  const send = (method, params = {}) => new Promise((resolve, reject) => {
    const id = ++serial;
    const timer = setTimeout(() => { pending.delete(id); reject(Error(`Peer CDP timeout: ${method}`)); }, 15000);
    pending.set(id, { resolve, reject, timer }); ws.send(JSON.stringify({ id, method, params }));
  });
  const read = async expression => {
    const result = await send('Runtime.evaluate', { expression, returnByValue: true, awaitPromise: true });
    if (result.exceptionDetails) throw Error(result.exceptionDetails.exception?.description || result.exceptionDetails.text);
    return result.result.value;
  };
  await send('Runtime.enable'); await send('Page.enable'); await send('Network.enable');
  return { send, read, close: async () => {
    ws.close();
    try { await browserCommand('Target.disposeBrowserContext', { browserContextId }); }
    finally { browser.close(); }
  } };
}
const connected = 'document.querySelector("[data-realtime-status]")?.dataset.realtimeStatus === "connected" && document.querySelector(".cafe-computers")?.getAttribute("aria-busy") === "false"';
const statusIs = status => `document.querySelector(".cafe-station")?.classList.contains(${JSON.stringify(status.toLowerCase())})`;
async function loginThroughUi(role) {
  if (await evaluate('location.pathname') !== '/admin/auth') {
    await go('/admin/auth', 'document.querySelector(".auth-form")');
  }
  await input('#auth-identifier', role === 'Waiter' ? 'waiter01' : 'admin');
  await input('#auth-password', `${role}-check-password-2026!`);
  await click('Đăng nhập', 'form.auth-form button[type="submit"]');
  await until('Boolean(document.querySelector(".admin-shell"))');
  if (await evaluate('location.pathname') !== '/admin/computers') {
    await evaluate(`document.querySelector('.admin-shell a[href="/admin/computers"]').click()`);
  }
  await until(connected);
}
let peer;
let patchAck = null;
let observerReads = 0;
const samples = [];
const apiSamples = {};
const observers = [];
const eventNames = ['ComputerChanged', 'SessionChanged', 'WalletChanged', 'InvoiceChanged',
  'InventoryChanged', 'MenuChanged', 'PromotionChanged', 'TournamentChanged', 'OrderChanged', 'CheckBarrier'];
async function observe(token) {
  const client = createSignalRClient(token, api + '/hubs/realtime');
  observers.push(client);
  const messages = [];
  let ready = false;
  client.subscribe({ events: eventNames, onReady() { ready = true; },
    onEvent(name, message) { messages.push({ name, message }); } });
  await waitFor(() => ready, 'observer real SDK ready');
  return messages;
}
async function measure(name, round, messages, event, mutate, verify, entityId) {
  const offset = messages.length;
  const started = performance.now();
  const saved = await mutate();
  assert.ok(saved.status >= 200 && saved.status < 300, `${name} mutation HTTP ${saved.status}`);
  await waitFor(() => messages.slice(offset).some(row => row.name === event
    && (entityId === undefined || row.message.entityId === entityId)), `${name} round ${round} event`, 5000);
  await verify(saved.body);
  const elapsed = Math.round(performance.now() - started);
  (apiSamples[name] ??= []).push(elapsed);
  return saved.body;
}
const onMessage = ({ data }) => {
  const message = JSON.parse(data);
  if (message.method === 'Network.responseReceived' && /\/api\/admin\/computers\/\d+\/status$/.test(message.params.response.url)
    && message.params.response.status === 200) patchAck = performance.now();
};
try {
  const admin = await login('Admin');
  const waiter = await login('Waiter');
  const customerLogin = await request('/api/auth/customer/login', null, 'POST', { phone: '0900000010', password: 'Customer-check-password-2026!' });
  assert.equal(customerLogin.status, 200);
  const customer = customerLogin.body.accessToken;
  const customerMessages = await observe(customer);
  const otherLogin = await request('/api/auth/customer/login', null, 'POST',
    { phone: '0900000011', password: 'Customer-check-password-2026!' });
  assert.equal(otherLogin.status, 200);
  const otherMessages = await observe(otherLogin.body.accessToken);
  const adminMessages = await observe(admin);
  const waiterMessages = await observe(waiter);
  assert.equal((await request('/api/admin/computers', customer)).status, 403);
  assert.equal((await request('/hubs/realtime/negotiate?negotiateVersion=1', null, 'POST')).status, 401);

  await cdp('Runtime.enable'); await cdp('Page.enable'); await cdp('Network.enable');
  socket.addEventListener('message', onMessage);
  await loginThroughUi('Admin');
  const rows = (await request('/api/admin/computers', admin)).body;
  assert.equal(rows.length, 1);
  const computerId = rows[0].computerId;
  peer = await openPeer();
  await peer.send('Page.navigate', { url: origin + '/admin/auth' });
  await waitFor(() => peer.read('Boolean(document.querySelector(".auth-form"))'), 'peer login form');
  await peer.read(`(() => {
    const set = Object.getOwnPropertyDescriptor(HTMLInputElement.prototype, 'value').set;
    for (const [id, value] of [['auth-identifier','waiter01'],['auth-password','Waiter-check-password-2026!']]) {
      const element = document.getElementById(id); set.call(element, value);
      element.dispatchEvent(new Event('input', {bubbles:true}));
    }
  })()`);
  await peer.read('document.querySelector("form.auth-form button[type=submit]").click()');
  await waitFor(() => peer.read('Boolean(document.querySelector(".admin-shell"))'), 'peer verified UI login');
  await peer.send('Page.navigate', { url: origin + '/admin/computers' });
  await waitFor(() => peer.read(connected), 'peer real hub connected');
  await peer.read(`globalThis.__pageMarker = 'no-f5'; globalThis.__realtimeStates = [];
    new MutationObserver(() => { const state = document.querySelector('[data-realtime-status]')?.dataset.realtimeStatus;
      if (state && globalThis.__realtimeStates.at(-1) !== state) globalThis.__realtimeStates.push(state); })
    .observe(document.querySelector('.cafe-computers'), {subtree:true,attributes:true});`);
  // Keep B's detail dialog open to verify event refetch also updates the dialog.
  await peer.read('document.querySelector(".cafe-station").click()');
  await waitFor(() => peer.read('Boolean(document.querySelector("dialog[open]"))'), 'observer dialog');
  assert.equal(await peer.read('Boolean(document.querySelector(".cafe-dialog-actions"))'), false);
  assert.equal((await request(`/api/admin/computers/${computerId}/status`, waiter, 'PATCH', { status: 'Maintenance', expectedStatus: 'Available' })).status, 403);
  // Observe authoritative reads, without wrapping/replacing fetch or the SDK.
  await peer.read(`new PerformanceObserver(list => { globalThis.__computerReads = (globalThis.__computerReads || 0)
    + list.getEntries().filter(entry => new URL(entry.name).pathname === '/api/admin/computers').length; })
    .observe({type:'resource', buffered:true});`);
  observerReads = await peer.read('globalThis.__computerReads || 0');

  for (let round = 1; round <= 10; round++) {
    const target = round % 2 ? 'Maintenance' : 'Available';
    await until(connected);
    await evaluate('document.querySelector(".cafe-station").click()');
    await until('Boolean(document.querySelector("dialog .cafe-dialog-actions button:not([disabled])"))');
    patchAck = null;
    const started = performance.now();
    await evaluate('document.querySelector("dialog .cafe-dialog-actions button").click()');
    await waitFor(() => peer.read(statusIs(target)), `observer round ${round}`);
    const visibleAt = performance.now();
    await waitFor(() => patchAck !== null, 'PATCH response');
    const sample = { round, status: target, clickToVisibleMs: Math.round(visibleAt - started),
      responseToVisibleMs: Math.max(0, Math.round(visibleAt - patchAck)) };
    samples.push(sample);
    assert.equal(await peer.read('globalThis.__pageMarker'), 'no-f5');
    assert.equal(await peer.read(`document.querySelector('dialog .cafe-badge')?.classList.contains('${target.toLowerCase()}')`), true);
    await until('!document.querySelector("dialog")');
  }
  await waitFor(async () => (await peer.read('globalThis.__computerReads || 0')) >= observerReads + 10, 'observer API refetches');

  const topUp = '/api/customers/me/wallet/counter-topups';
  const sessionRoute = '/api/admin/sessions';
  const customerId = (await request('/api/customers/me', customer)).body.customerId;
  const home = async () => (await request('/api/client/home', customer)).body;
  for (let round = 1; round <= 10; round++) {
    const topup = await request(topUp, customer, 'POST', { amount: 10000 }, crypto.randomUUID());
    assert.equal(topup.status, 201);
    await measure('wallet', round, customerMessages, 'WalletChanged',
      () => request(`/api/admin/topups/${topup.body.requestId}/approve`, admin, 'POST', { cashReceived: true, cashAmount: 10000 }),
      async data => assert.equal((await home()).walletBalance, data.balanceAfter));
  }

  const inventoryRoute = '/api/admin/inventory';
  const product = (await request(inventoryRoute, admin)).body.find(row => row.name === 'LAN check food');
  const now = Date.now();
  const timestamp = hours => new Date(now + hours * 3600000).toISOString();
  const voucher = await request('/api/admin/vouchers', admin, 'POST', {
    code: 'LAN10', name: 'LAN check voucher', discountType: 'Fixed', discountValue: 1000, minOrderAmount: 0,
    maxDiscountAmount: null, startDate: timestamp(-1), endDate: timestamp(24),
    totalUsageLimit: null, perCustomerUsageLimit: null, isActive: true,
  });
  assert.equal(voucher.status, 201);
  await waitFor(() => adminMessages.some(row => row.name === 'PromotionChanged' && row.message.entityId === voucher.body.id),
    'voucher setup event before measurements');
  const game = (await request('/api/admin/games', admin)).body.find(row => row.gameName === 'LAN check game');
  const draft = await request('/api/admin/tournaments', admin, 'POST', {
    gameId: game.gameId, name: 'LAN check tournament', entryFee: 0,
    registrationStartUtc: timestamp(-1), registrationEndUtc: timestamp(24), startTimeUtc: timestamp(48),
  }, crypto.randomUUID());
  assert.equal(draft.status, 201);
  const tournamentRoute = `/api/admin/tournaments/${draft.body.id}`;
  const customerTournamentRoute = `/api/client/tournaments/${draft.body.id}`;
  assert.equal((await request(customerTournamentRoute, customer)).status, 404);
  let version = draft.body.version;
  let voucherVersion = voucher.body.version;
  let activeSession;
  for (let round = 1; round <= 10; round++) {
    if (round % 2) {
      activeSession = await measure('session', round, customerMessages, 'SessionChanged',
        () => request(sessionRoute, admin, 'POST', { computerId, customerId }, crypto.randomUUID()),
        async data => assert.equal((await home()).session.gamingSessionId, data.gamingSessionId));
    } else {
      await measure('session', round, customerMessages, 'SessionChanged',
        () => request(`${sessionRoute}/${activeSession.gamingSessionId}/close`, admin, 'POST', {}, crypto.randomUUID()),
        async () => assert.equal((await home()).session, null));
    }
    const menuOffset = customerMessages.length;
    await measure('stock', round, adminMessages, 'InventoryChanged',
      () => request(`${inventoryRoute}/movements`, admin, 'POST',
        { productId: product.id, type: 'Receive', quantityDelta: 1, reason: 'LAN check receive' }, crypto.randomUUID()),
      async () => {
        assert.equal((await request(inventoryRoute, admin)).body.find(row => row.id === product.id).stockQuantity, round);
        await waitFor(() => customerMessages.slice(menuOffset).some(row => row.name === 'MenuChanged'), 'customer menu invalidated');
        assert.equal((await request('/api/menu', customer)).body.products.find(row => row.id === product.id).stockQuantity, round);
      });
    const isActive = round % 2 === 0;
    const voucherRoute = `/api/admin/vouchers/${voucher.body.id}`;
    const updatedVoucher = await measure('voucher', round, adminMessages, 'PromotionChanged',
      () => request(`${voucherRoute}/status`, admin, 'PUT', { isActive, expectedVersion: voucherVersion }),
      async () => assert.equal((await request(voucherRoute, admin)).body.isActive, isActive));
    voucherVersion = updatedVoucher.version;
    const toStatus = round % 2 ? 'RegistrationOpen' : 'RegistrationClosed';
    const tournament = await measure('tournament', round, customerMessages, 'TournamentChanged',
      () => request(`${tournamentRoute}/transitions`, admin, 'POST', { toStatus, expectedVersion: version }, crypto.randomUUID()),
      async () => assert.equal((await request(customerTournamentRoute, customer)).body.status, toStatus), draft.body.id);
    version = tournament.version;
  }
  assert.equal(customerMessages.filter(row => row.name === 'TournamentChanged').length, 10, 'Draft must not trigger a public event');
  const teamFixtures = (await request('/api/admin/tournaments', admin)).body.filter(row => /^LAN teams \d{2}$/.test(row.name));
  assert.equal(teamFixtures.length, 10);
  for (const [index, fixture] of teamFixtures.entries()) {
    const route = `/api/admin/tournaments/${fixture.id}/teams`;
    const preview = await request(`${route}/preview`, admin, 'POST', { strategy: 'Balanced', expectedVersion: fixture.version });
    assert.equal(preview.status, 200);
    const { planToken, version: expectedVersion, teams } = preview.body;
    const body = { planToken, expectedVersion, teams: teams.map(team => ({
      teamName: team.teamName, members: team.members.map(({ registrationId, assignedRole }) => ({ registrationId, assignedRole })),
    })) };
    assert.equal((await request(route, waiter, 'POST', body, planToken)).status, 403);
    const offset = customerMessages.length;
    await measure('teams', index + 1, adminMessages, 'TournamentChanged',
      () => request(route, admin, 'POST', body, planToken),
      async saved => {
        assert.equal(saved.totalCount, 2);
        assert.deepEqual((await request(route, admin)).body.items, saved.items);
        await waitFor(() => customerMessages.slice(offset).some(row => row.name === 'TournamentChanged'
          && row.message.entityId === fixture.id), 'public team status invalidated', 5000);
        assert.equal((await request(`/api/client/tournaments/${fixture.id}`, customer)).body.status, 'TeamsAssigned');
      }, fixture.id);
  }
  const barrier = await request('/api/admin/__checks/customer-barrier', admin, 'POST');
  assert.equal(barrier.status, 200);
  for (const messages of [customerMessages, otherMessages, waiterMessages]) {
    await waitFor(() => messages.some(entry => entry.name === 'CheckBarrier' && entry.message.eventId === barrier.body.eventId), 'ordered observer barrier');
  }
  assert.ok(customerMessages.every(row => !['ComputerChanged', 'PromotionChanged', 'InventoryChanged'].includes(row.name)));
  assert.ok(otherMessages.every(row => !['ComputerChanged', 'PromotionChanged', 'InventoryChanged', 'SessionChanged', 'WalletChanged', 'InvoiceChanged', 'OrderChanged'].includes(row.name)));
  assert.ok(waiterMessages.every(row => !['PromotionChanged', 'InventoryChanged', 'WalletChanged', 'InvoiceChanged', 'TournamentChanged', 'MenuChanged'].includes(row.name)));

  const opened = await request(sessionRoute, admin, 'POST', { computerId, customerId }, crypto.randomUUID());
  assert.equal(opened.status, 200);
  await waitFor(() => peer.read(statusIs('Occupied')), 'active session before restart');
  let order;
  for (let round = 1; round <= 10; round++) {
    const creating = round % 2 === 1;
    const menuOffset = customerMessages.length;
    const stockOffset = adminMessages.length;
    order = await measure('order', round, customerMessages, 'OrderChanged',
      () => creating ? request('/api/client/orders', customer, 'POST', {
        gamingSessionId: opened.body.gamingSessionId, paymentMethod: 'Cash',
        items: [{ productId: product.id, quantity: 1 }],
      }, crypto.randomUUID()) : request(`/api/admin/orders/${order.id}/cancellations`, admin, 'POST', {
        expectedVersion: order.version, reason: 'Realtime SQL check',
      }, crypto.randomUUID()),
      async data => {
        const status = creating ? 'Pending' : 'Cancelled';
        assert.equal((await request(`/api/client/orders/${data.id}`, customer)).body.status, status);
        await waitFor(() => customerMessages.slice(menuOffset).some(row => row.name === 'MenuChanged')
          && adminMessages.slice(stockOffset).some(row => row.name === 'InventoryChanged'), 'order stock events');
        assert.equal((await request(inventoryRoute, admin)).body.find(row => row.id === product.id).stockQuantity, creating ? 9 : 10);
      });
  }
  const orderBarrier = await request('/api/admin/__checks/customer-barrier', admin, 'POST');
  await waitFor(() => otherMessages.some(row => row.name === 'CheckBarrier'
    && row.message.eventId === orderBarrier.body.eventId), 'customer isolation after order changes');
  assert.ok(otherMessages.every(row => row.name !== 'OrderChanged'));
  // Force B offline, save while it is disconnected, then require an API refetch on reconnect.
  await peer.send('Network.emulateNetworkConditions', { offline: true, latency: 0, downloadThroughput: -1, uploadThroughput: -1 });
  // API restart closes the real WebSocket deterministically, including existing offline sockets.
  const before = (await request('/api/admin/__checks/instance', admin)).body.instanceId;
  assert.equal((await request('/api/admin/__checks/restart', admin, 'POST')).status, 202);
  await waitFor(async () => { try { const r = await request('/api/admin/__checks/instance', admin); return r.status === 200 && r.body.instanceId !== before; } catch { return false; } }, 'new Kestrel instance');
  assert.equal((await request('/api/admin/computers', admin)).body[0].status, 'Occupied', 'SQL machine state survives host restart');
  const beforeClose = (await home()).session;
  assert.equal(beforeClose.gamingSessionId, opened.body.gamingSessionId, 'active SQL session survives host restart');
  assert.equal(beforeClose.startTimeUtc, opened.body.startTimeUtc);
  await waitFor(() => Date.now() - Date.parse(opened.body.startTimeUtc) >= 1000, 'one billable second elapsed');
  const closeRoute = `${sessionRoute}/${opened.body.gamingSessionId}/close`;
  const closeKey = crypto.randomUUID();
  const closed = await request(closeRoute, admin, 'POST', {}, closeKey);
  assert.equal(closed.status, 200);
  assert.equal(closed.body.status, 'Ended');
  assert.ok(closed.body.invoiceId, 'restart session accrued a fee and issued its invoice');
  assert.deepEqual((await request(closeRoute, admin, 'POST', {}, closeKey)).body, closed.body);
  assert.equal((await request('/api/client/invoices', customer)).body
    .filter(invoice => invoice.gamingSessionId === opened.body.gamingSessionId).length, 1);
  assert.equal((await request(`/api/admin/computers/${computerId}/status`, admin, 'PATCH', { status: 'Maintenance', expectedStatus: 'Available' })).status, 200);
  await peer.send('Network.emulateNetworkConditions', { offline: false, latency: 0, downloadThroughput: -1, uploadThroughput: -1 });
  await waitFor(() => peer.read(`(${connected}) && (${statusIs('Maintenance')})`), 'restart + reconnect + missed change refetch', 45000);
  assert.equal(await peer.read('globalThis.__pageMarker'), 'no-f5');
  const states = await peer.read('globalThis.__realtimeStates');
  assert.ok(states.some(state => ['reconnecting', 'disconnected', 'connecting'].includes(state)), 'B observed an interrupted connection');
  await until(`(${connected}) && (${statusIs('Maintenance')})`);
  await evaluate('document.querySelector(".cafe-station").click()');
  await until('Boolean(document.querySelector("dialog .cafe-dialog-actions button:not([disabled])"))');
  await evaluate('document.querySelector("dialog .cafe-dialog-actions button").click()');
  await waitFor(() => peer.read(statusIs('Available')), 'post restart live event');
  await screenshot('realtime-live-admin.png');
  // Keep both browser contexts open and let the fixture observe Hub lifetimes across transports.
  assert.equal(await peer.read('globalThis.__pageMarker'), 'no-f5');
  observers.forEach(client => client.dispose());
  const adminId = (await request('/api/auth/me', admin)).body.employeeId;
  const waiterId = (await request('/api/auth/me', waiter)).body.employeeId;
  const connections = async employeeId => {
    const result = await request(`/api/admin/__checks/connections/${employeeId}`, admin);
    assert.equal(result.status, 200);
    return result.body;
  };
  await waitFor(async () => (await connections(adminId)).length === 1 && (await connections(waiterId)).length === 1,
    'one Hub connection per open browser context');
  const [oldAdminConnection] = await connections(adminId);
  const [peerConnection] = await connections(waiterId);
  await evaluate(`document.querySelector('[aria-label="Đăng xuất"]').click()`);
  await until('location.pathname === "/admin/auth" && Boolean(document.querySelector(".auth-form"))');
  await waitFor(async () => (await connections(adminId)).length === 0, 'logout closes the previous Hub connection');
  assert.equal(await evaluate("localStorage.getItem('cybermanagement.auth.v1')"), null);
  await loginThroughUi('Waiter');
  await waitFor(async () => (await connections(waiterId)).length === 2, 'new account opens its own Hub connection');
  const waiterConnections = await connections(waiterId);
  assert.ok(waiterConnections.includes(peerConnection));
  assert.ok(!waiterConnections.includes(oldAdminConnection));
  await evaluate('document.querySelector(".cafe-station").click()');
  await until('Boolean(document.querySelector("dialog[open]"))');
  assert.equal(await evaluate('Boolean(document.querySelector(".cafe-dialog-actions"))'), false);
  const flows = { computers: samples.map(sample => sample.clickToVisibleMs), ...apiSamples };
  for (const flow of ['computers', 'session', 'wallet', 'order', 'stock', 'tournament', 'teams', 'voucher']) {
    assert.equal(flows[flow]?.length, 10, `${flow}: expected ten measurements`);
    assert.ok(flows[flow].every(ms => ms <= 2000), `${flow}: maximum ${Math.max(...flows[flow])} ms exceeds 2s`);
  }
  const result = { passed: true, source: 'Two isolated browser contexts on ONE PC, real SDK/Kestrel/SQL; NOT physical LAN acceptance',
    rounds: samples, maxClickToVisibleMs: Math.max(...samples.map(sample => sample.clickToVisibleMs)),
    apiRefetchMs: apiSamples,
    restart: 'Active SQL session persisted, replay kept one invoice, B refetched missed changes without F5',
    authorization: 'Waiter PATCH 403 and no restricted events; customer/other customer event scopes checked; anonymous negotiate 401',
    authentication: 'Both accounts log in through UI; logout closes old Hub transport; new account connects with read-only permissions',
    reconnectStates: states, lanAccepted: false };
  await writeFile(path.join(outputDir, 'realtime-live.json'), JSON.stringify(result, null, 2));
  console.log(JSON.stringify(result));
} catch (error) {
  await writeFile(path.join(outputDir, 'realtime-live.json'), JSON.stringify({
    passed: false, rounds: samples, apiRefetchMs: apiSamples, reason: error.message, lanAccepted: false,
  }, null, 2));
  throw error;
} finally {
  observers.forEach(client => client.dispose());
  socket.removeEventListener('message', onMessage);
  await peer?.send('Network.emulateNetworkConditions', { offline: false, latency: 0, downloadThroughput: -1, uploadThroughput: -1 }).catch(() => {});
  await peer?.close();
  await evaluate(`document.querySelector('[aria-label="Đăng xuất"]')?.click()`).catch(() => {});
  socket.close();
}
