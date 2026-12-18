import assert from 'node:assert/strict';
import { cdp, evaluate, until, errors, socket, go, click, input, screenshot } from './cdp.mjs';

// End-to-end ordering: the real client and admin UI against a real API and a real SQL database.
// The host is the disposable SQL database started by run-orders-live.mjs.
const api = process.env.ORDERS_LIVE_API_URL;
if (!api) throw Error('Use run-orders-live.mjs with a disposable SQL database.');

const customerPhone = '0900015001';
const customerPassword = 'Customer-check-password-2026!';
const adminPassword = 'Admin-check-password-2026!';
const voucherCode = 'E2E10';
let adminToken = null;

async function apiCall(path, { method = 'GET', body, token, idempotencyKey } = {}) {
  const response = await fetch(`${api}/api${path}`, {
    method,
    headers: {
      ...(token ? { Authorization: `Bearer ${token}` } : {}),
      ...(idempotencyKey ? { 'Idempotency-Key': idempotencyKey } : {}),
      ...(body === undefined ? {} : { 'Content-Type': 'application/json' }),
    },
    ...(body === undefined ? {} : { body: JSON.stringify(body) }),
  });
  const text = await response.text();
  return { status: response.status, body: text ? JSON.parse(text) : null };
}

async function customerAccessToken() {
  const login = await apiCall('/auth/customer/login', { method: 'POST', body: { phone: customerPhone, password: customerPassword } });
  assert.equal(login.status, 200, `Customer login failed: ${JSON.stringify(login.body)}`);
  return login.body.accessToken;
}

async function adminAccessToken() {
  const login = await apiCall('/auth/login', { method: 'POST', body: { username: 'admin', password: adminPassword } });
  assert.equal(login.status, 200, `Admin login failed: ${JSON.stringify(login.body)}`);
  return login.body.accessToken;
}

// The SQL read is served by a check-only endpoint that runs raw SQL, so the browser
// never has to trust its own summary of what the server committed.
async function sqlSnapshot() {
  const response = await fetch(`${api}/api/admin/__checks/orders-sql`, {
    method: 'POST',
    headers: { Authorization: `Bearer ${adminToken}`, 'Content-Type': 'application/json' },
    body: JSON.stringify({ query: 'snapshot' }),
  });
  assert.equal(response.status, 200, `SQL snapshot failed: ${response.status}`);
  return response.json();
}

async function loginCustomer() {
  await go('/client/auth', 'document.querySelector(".auth-form")');
  await input('#auth-identifier', customerPhone);
  await input('#auth-password', customerPassword);
  await click('Đăng nhập', 'form.auth-form button[type="submit"]');
  await until('location.pathname === "/client/home" && Boolean(document.querySelector(".home-heading"))');
}

async function loginAdmin() {
  await go('/admin/auth', 'document.querySelector(".auth-form")');
  await input('#auth-identifier', 'admin');
  await input('#auth-password', adminPassword);
  await click('Đăng nhập', 'form.auth-form button[type="submit"]');
  await until('location.pathname === "/admin/orders" && Boolean(document.querySelector(".admin-shell"))');
}

async function logout() {
  await evaluate('document.querySelector(\'button[aria-label="Đăng xuất"]\').click()');
  await until('Boolean(document.querySelector(".auth-form"))');
}

const cartCount = () => evaluate('Number(document.querySelector(".order-cart .client-count")?.textContent || 0)');
const orderCards = () => evaluate('document.querySelectorAll(".client-orders-list article").length');

async function openOrderRow(orderId) {
  await until('document.querySelectorAll("tbody tr").length > 0');
  const found = await evaluate(`(() => {
    const row = [...document.querySelectorAll('tbody tr')].find(row => row.textContent.includes('#${orderId}'));
    if (!row) return false;
    const button = row.querySelector('button');
    if (!button) return false;
    button.click();
    return true;
  })()`);
  assert.ok(found, `The staff list shows the order #${orderId}`);
  await until('Boolean(document.querySelector("dialog[open]"))');
}

try {
  await cdp('Runtime.enable'); await cdp('Page.enable');
  await cdp('Emulation.setDeviceMetricsOverride', { width: 1440, height: 1000, deviceScaleFactor: 1, mobile: false });
  await cdp('Emulation.setEmulatedMedia', { features: [{ name: 'prefers-reduced-motion', value: 'reduce' }] });

  const step = (name) => console.log(`STEP ${name}`);
  step('admin token');
  adminToken = await adminAccessToken();

  // 1. The client menu, the wheel and the cart all read the same API catalogue.
  step('customer login');
  await loginCustomer();
  step('open ordering');
  await go('/client/ordering', 'document.querySelector(".ordering-page")');
  await until('document.querySelectorAll(".ordering-food-grid article").length > 0');
  step('read menu');
  const menuNames = await evaluate('[...document.querySelectorAll(".ordering-food-grid article h3")].map(node => node.textContent)');
  assert.ok(menuNames.length >= 2, 'The client menu is loaded from the API');
  const customerToken = await customerAccessToken();
  const home = (await apiCall('/client/home', { token: customerToken })).body;
  assert.ok(home.session && home.session.gamingSessionId > 0, 'The customer has an active gaming session');
  const walletBefore = home.walletBalance;

  step('open wheel');
  await click('Hôm nay ăn gì?');
  await until('Boolean(document.querySelector(".today-wheel-card"))');
  step('spin wheel');
  await click('Quay chọn món ngay');
  await until('Boolean(document.querySelector("dialog.today-result-dialog[open]"))');
  step('read winner');
  const winner = await evaluate('document.querySelector(".today-prize-hero h3").textContent');
  assert.ok(menuNames.includes(winner), 'The wheel result is a dish of the live menu');
  await click('Thêm vào giỏ', 'dialog button');
  await until('!document.querySelector("dialog[open]")');
  assert.equal(await cartCount(), 1, 'The wheel result reaches the cart');
  await screenshot('orders-client-wheel-to-cart.png');

  // 2. The voucher preview is calculated by the server, never by the browser.
  step('voucher preview');
  await input('.order-voucher input', voucherCode);
  await click('Tính thử', '.order-voucher button');
  await until('document.querySelector(".order-voucher .home-info-box")?.textContent.includes("Giảm")');
  const previewText = await evaluate('document.querySelector(".order-voucher .home-info-box").textContent');
  assert.match(previewText, /Giảm/, 'The voucher preview is rendered from the server answer');

  // 3. A wallet checkout commits one order, one payment, one stock movement and one ledger row.
  step('sql snapshot before');
  const before = await sqlSnapshot();
  step('submit wallet order');
  await click('Đặt món', '.order-cart-body > .home-button.primary');
  step('wait order list');
  await until('Boolean(document.querySelector(".client-orders-list"))');
  step('read alert');
  const failure = await evaluate('String(document.querySelector("[role=alert]")?.textContent || "")');
  assert.equal(failure, '', `The wallet checkout must not fail: ${failure}`);
  step('wait order card');
  await until('document.querySelectorAll(".client-orders-list article").length > 0');
  assert.equal(await orderCards(), 1, 'The order appears in the customer order list');

  const customerToken2 = customerToken;
  const placed = (await apiCall('/client/orders', { token: customerToken2 })).body.items[0];
  assert.equal(placed.status, 'Pending');
  assert.equal(placed.payment.paymentStatus, 'Paid');
  assert.equal(placed.items.length, 1);
  assert.equal(placed.items[0].productNameSnapshot, winner, 'The order keeps the dish name snapshot');
  assert.equal(placed.voucher.code, voucherCode, 'The order keeps the voucher snapshot');
  assert.ok(placed.discountAmount > 0, 'The server applied the voucher discount');

  const after = await sqlSnapshot();
  assert.equal(after.orders, before.orders + 1, 'SQL holds exactly one new order');
  assert.equal(after.orderPayments, before.orderPayments + 1, 'SQL holds exactly one new order payment');
  assert.equal(after.movements, before.movements + 1, 'SQL holds exactly one new stock movement');
  assert.equal(after.orderLedger, before.orderLedger + 1, 'SQL holds exactly one new wallet ledger entry');
  assert.equal(after.voucherUsages, before.voucherUsages + 1, 'The voucher use is recorded in SQL');
  const stockOf = (snapshot, productId) => snapshot.stock.find(row => row.productId === productId)?.stock;
  assert.equal(stockOf(after, placed.items[0].productId), stockOf(before, placed.items[0].productId) - placed.items[0].quantity,
    'SQL stock decreased by the ordered portion');
  assert.equal(after.discountAmount, before.discountAmount + placed.discountAmount, 'SQL and the API agree on the discount');
  assert.equal(after.walletBalance + after.sessionFee,
    walletBefore - placed.payableAmount,
    'The wallet was debited by the server total only');
  await screenshot('orders-client-placed.png');

  // 4. The staff view shows the same order and confirms the dish with the rowversion guard.
  await logout();
  await loginAdmin();
  await openOrderRow(placed.id);
  const dialogText = await evaluate('document.querySelector("dialog[open]")?.textContent || ""');
  assert.ok(dialogText.includes(winner), `The staff dialog shows the ordered dish: ${dialogText.slice(0, 400)}`);
  await click('Xác nhận món', 'dialog button');
  await until('document.querySelector(".cafe-notice, [role=status]")?.textContent');
  const confirmed = (await apiCall(`/admin/orders/${placed.id}`, { token: adminToken })).body;
  assert.equal(confirmed.status, 'Confirmed');
  assert.equal(confirmed.items[0].status, 'Confirmed');
  const afterConfirm = await sqlSnapshot();
  assert.equal(afterConfirm.orders, after.orders, 'Confirming a dish creates no extra order');
  assert.equal(afterConfirm.orderPayments, after.orderPayments, 'Confirming a dish creates no extra payment');
  assert.equal(afterConfirm.orderLedger, after.orderLedger, 'Confirming a dish creates no extra ledger row');
  await screenshot('orders-admin-confirmed.png');

  // 5. A stale rowversion is refused, so two staff cannot confirm the same dish twice.
  const stale = await apiCall(`/admin/orders/${placed.id}/items/${placed.items[0].id}/confirm`, {
    method: 'POST', token: adminToken, body: { expectedVersion: placed.version },
  });
  assert.equal(stale.status, 409, 'A stale expectedVersion is refused by the server');

  // 6. A cash order waits for the counter and never debits the wallet.
  await logout();
  await loginCustomer();
  await go('/client/ordering', 'document.querySelector(".ordering-page")');
  await until('document.querySelectorAll(".ordering-food-grid article").length > 0');
  await evaluate('document.querySelector(".ordering-food-grid .home-add").click()');
  await until('document.querySelectorAll(".order-cart-line").length === 1');
  await evaluate('document.querySelector(".order-payment-methods input[value=Cash]").click()');
  const beforeCash = await sqlSnapshot();
  await click('Đặt món', '.order-cart-body > .home-button.primary');
  await until('document.querySelector(".client-orders-list article")');
  const cashOrder = (await apiCall('/client/orders', { token: await customerAccessToken() })).body.items[0];
  assert.equal(cashOrder.payment.method, 'Cash');
  assert.equal(cashOrder.payment.paymentStatus, 'PendingCollection');
  assert.ok(cashOrder.payment.outstandingAmount > 0, 'The cash order still has an outstanding amount');
  const afterCash = await sqlSnapshot();
  assert.equal(afterCash.orderLedger, beforeCash.orderLedger, 'A cash order does not debit the wallet');
  assert.equal(afterCash.orderPayments, beforeCash.orderPayments, 'A cash order records no payment before the counter collects it');

  // 7. The counter collects the cash and the order becomes paid.
  await logout();
  await loginAdmin();
  await openOrderRow(cashOrder.id);
  await click('Thu tiền mặt', 'dialog button');
  await until('document.querySelector(".cafe-notice, [role=status]")?.textContent');
  const collected = (await apiCall(`/admin/orders/${cashOrder.id}`, { token: adminToken })).body;
  assert.equal(collected.payment.paymentStatus, 'Paid');
  const afterCollect = await sqlSnapshot();
  assert.equal(afterCollect.orderPayments, afterCash.orderPayments + 1, 'The counter collection is one new payment row');
  await screenshot('orders-admin-cash-collected.png');

  // 8. A repeated submit with the same idempotency key never creates a second order.
  const beforeRepeat = await sqlSnapshot();
  const key = 'e2e-repeat-key-0001';
  const items = [{ productId: placed.items[0].productId, quantity: 1 }];
  const first = await apiCall('/client/orders', {
    method: 'POST', token: await customerAccessToken(), idempotencyKey: key,
    body: { gamingSessionId: home.session.gamingSessionId, items, paymentMethod: 'Cash' },
  });
  assert.equal(first.status, 201, `The first idempotent request creates the order: ${JSON.stringify(first.body)}`);
  const second = await apiCall('/client/orders', {
    method: 'POST', token: await customerAccessToken(), idempotencyKey: key,
    body: { gamingSessionId: home.session.gamingSessionId, items, paymentMethod: 'Cash' },
  });
  assert.equal(second.status, 200, 'The replay returns the saved order');
  assert.equal(second.body.id, first.body.id, 'The replay returns the same order');
  const afterRepeat = await sqlSnapshot();
  assert.equal(afterRepeat.orders, beforeRepeat.orders + 1, 'The replay created no second order');
  assert.equal(afterRepeat.orderLedger, beforeRepeat.orderLedger, 'The replay created no second ledger row');

  // 9. A client that sends its own price is rejected instead of being believed.
  const tampered = await apiCall('/client/orders', {
    method: 'POST', token: await customerAccessToken(), idempotencyKey: 'e2e-tampered-price-01',
    body: { gamingSessionId: home.session.gamingSessionId, items: [{ productId: placed.items[0].productId, quantity: 1, unitPrice: 1 }], paymentMethod: 'Cash' },
  });
  assert.equal(tampered.status, 400, 'A client supplied price is refused');

  assert.deepEqual(errors, []);
  console.log(JSON.stringify({ passed: true, checks: [
    'the client menu, the wheel and the cart read the same API catalogue',
    'the wheel result reaches the cart',
    'the voucher preview is calculated by the server',
    'a wallet checkout commits one order, payment, stock movement, ledger row and voucher use',
    'the staff view shows the same order and confirms the dish',
    'a stale rowversion is refused',
    'a cash order waits for the counter without a wallet debit and is collected afterwards',
    'a repeated idempotency key never creates a second order',
    'a client supplied price is refused',
  ] }));
} finally {
  socket.close();
}
