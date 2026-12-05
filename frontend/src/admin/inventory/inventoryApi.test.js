import assert from 'node:assert/strict';
import { afterEach, beforeEach, test } from 'node:test';
import { clearVerifiedSession, markSessionVerified, storeSession } from '../../shared/auth/api.js';
import {
  buildMovementQuery,
  createInventoryMovement,
  getInventory,
  getInventoryMovements,
  inventoryDateTime,
  movementTypeLabel,
  updateProductStatus,
} from './inventoryApi.js';

const original = { fetch: globalThis.fetch, storage: globalThis.localStorage, window: globalThis.window };
const storage = new Map();

const itemFixture = () => ({
  id: 1, name: 'Nước suối', stockQuantity: 20, isActive: true, currentPrice: 10000, categoryId: 2,
});
const movementFixture = () => ({
  id: 10, productId: 1, type: 'Sale', quantityDelta: -2, stockAfter: 18, stockBefore: 20,
  reason: 'Xuất kho cho dòng món 99.', orderItemId: 99, orderId: 42, employeeId: null,
  referenceType: 'Order', productName: 'Nước suối', employeeName: null,
  recordedAt: '2026-11-16T17:30:00Z',
});

beforeEach(() => {
  storage.clear(); clearVerifiedSession();
  globalThis.localStorage = { getItem: key => storage.get(key) ?? null, setItem: (key, value) => storage.set(key, value), removeItem: key => storage.delete(key) };
  globalThis.window = { dispatchEvent() {} };
  const session = { accessToken: 'inventory-test-token', accountType: 'employee' };
  storeSession(session); markSessionVerified(session);
});

afterEach(() => {
  clearVerifiedSession(); globalThis.fetch = original.fetch;
  if (original.storage === undefined) delete globalThis.localStorage; else globalThis.localStorage = original.storage;
  if (original.window === undefined) delete globalThis.window; else globalThis.window = original.window;
});

test('getInventory validates SQL rows and rejects malformed payloads', async () => {
  globalThis.fetch = async () => Response.json([itemFixture()]);
  const rows = await getInventory();
  assert.equal(rows.length, 1);
  assert.equal(rows[0].stockQuantity, 20);
  globalThis.fetch = async () => Response.json([{ ...itemFixture(), stockQuantity: -1 }]);
  await assert.rejects(getInventory(), { status: 200 });
});

test('getInventoryMovements builds server filter query and preserves bare URL when empty', async () => {
  const urls = [];
  globalThis.fetch = async (url) => { urls.push(url); return Response.json([movementFixture()]); };
  await getInventoryMovements();
  const filtered = await getInventoryMovements({
    productId: 1, type: 'Sale', orderId: 42, from: '2026-11-17', to: '2026-11-17', query: 'món 99',
  });
  assert.equal(urls[0], '/api/admin/inventory/movements');
  assert.equal(urls[1], '/api/admin/inventory/movements?productId=1&type=Sale&orderId=42&from=2026-11-17&to=2026-11-17&query=m%C3%B3n+99');
  assert.equal(filtered[0].orderId, 42);
  assert.equal(filtered[0].stockBefore, 20);
  assert.equal(buildMovementQuery({ type: 'all', query: '   ' }), '');
});

test('createInventoryMovement preserves Idempotency-Key across retry and updates status cleanly', async () => {
  const calls = [];
  let failOnce = true;
  globalThis.fetch = async (url, options) => {
    calls.push({ url, method: options.method, key: options.headers.get('Idempotency-Key'), body: options.body });
    if (failOnce) { failOnce = false; throw new TypeError('Network dropped'); }
    return Response.json(url.endsWith('/status') ? { ...itemFixture(), isActive: false } : { ...movementFixture(), type: 'Receive', quantityDelta: 5, stockBefore: 20, stockAfter: 25, orderId: null, orderItemId: null });
  };
  const key = '11111111-1111-4111-8111-111111111111';
  const body = { productId: 1, type: 'Receive', quantityDelta: 5, reason: 'Nhập test' };
  await assert.rejects(createInventoryMovement(body, key), { status: 0 });
  const saved = await createInventoryMovement(body, key);
  assert.equal(saved.stockAfter, 25);
  assert.deepEqual(calls[0], calls[1]);
  const toggled = await updateProductStatus(1, false);
  assert.equal(toggled.isActive, false);
  assert.equal(calls[2].url, '/api/admin/products/1/status');
  assert.equal(calls[2].method, 'PUT');
});

test('inventory labels and Vietnam UTC+07:00 timestamp formatting match contract', () => {
  assert.equal(movementTypeLabel('Receive'), 'Nhập kho');
  assert.equal(movementTypeLabel('Adjust'), 'Điều chỉnh');
  assert.equal(movementTypeLabel('Sale'), 'Xuất theo đơn');
  assert.equal(movementTypeLabel('Return'), 'Hoàn từ đơn');
  const formatted = inventoryDateTime('2026-11-16T17:30:00Z');
  assert.ok(formatted.includes('17/11/2026') && formatted.includes('00:30:00') && formatted.includes('UTC+07:00'));
});
