import assert from 'node:assert/strict';
import test from 'node:test';
import {
  buildCancellationPayload,
  buildCreateOrderPayload,
  buildStaffCancellationPayload,
  buildVoucherPreviewPayload,
  cancellationStatusLabel,
  orderCanCancel,
  orderCanRequestCancellation,
  orderHasPendingCancellation,
  orderStatusLabel,
} from '../../shared/orders/orderApi.js';
import { reconcileCart } from '../../shared/catalog/catalogModel.js';
import { beginOrderIntent } from './orderIntent.js';
import { pickWeightedProduct, remainingStock } from './recommendation.js';

// SCRUM-42: menu, cart and ordering rules for the customer-facing ordering page.
const catalog = {
  products: [
    { id: 1, name: 'Mì xào bò', category_id: 10, current_price: 32000, stock_quantity: 4, is_active: true },
    { id: 2, name: 'Coca-Cola', category_id: 20, current_price: 15000, stock_quantity: 9, is_active: true },
    { id: 3, name: 'Mì đã hết', category_id: 10, current_price: 32000, stock_quantity: 0, is_active: true },
    { id: 4, name: 'Mì ngừng bán', category_id: 10, current_price: 32000, stock_quantity: 5, is_active: false },
  ],
  product_categories: [
    { id: 10, name: 'Mì', is_active: true },
    { id: 20, name: 'Nước', is_active: true },
    { id: 30, name: 'Ẩn', is_active: false },
  ],
  order_items: [],
};

test('cart keeps only active items in active categories and clamps to remaining stock', () => {
  const cart = reconcileCart(catalog, { 1: 2, 3: 1, 4: 1, 99: 1 });
  assert.deepEqual(cart, { 1: 2 });
  assert.deepEqual(reconcileCart(catalog, { 1: 99 }), { 1: 4 }, 'Quantity is clamped to the remaining stock');
  assert.deepEqual(reconcileCart(catalog, { 1: 0 }), {}, 'A zero quantity removes the line');
  assert.deepEqual(reconcileCart(catalog, { 1: 1.5 }), {}, 'A fractional quantity is rejected');
  assert.deepEqual(reconcileCart(catalog, { 1: -3 }), {}, 'A negative quantity is rejected');
});

test('a product in an inactive category drops out of the cart', () => {
  const inactive = {
    ...catalog,
    products: [...catalog.products, { id: 5, name: 'Món ẩn', category_id: 30, current_price: 10000, stock_quantity: 5, is_active: true }],
  };
  assert.deepEqual(reconcileCart(inactive, { 5: 1 }), {});
});

test('the suggestion wheel only offers items that still have stock', () => {
  assert.equal(remainingStock(catalog, catalog.products[0]), 4);
  assert.equal(remainingStock(catalog, catalog.products[2]), 0);
  assert.equal(pickWeightedProduct(catalog, 'all', () => 0)?.id, 1);
  assert.equal(pickWeightedProduct(catalog, 20, () => 0)?.id, 2);
  assert.equal(pickWeightedProduct(catalog, 30, () => 0), null, 'A category without stock yields no suggestion');
});

test('checkout payload keeps a unique product set and rejects an empty cart', () => {
  const built = buildCreateOrderPayload({ gamingSessionId: 7, paymentMethod: 'Wallet', items: [{ productId: 1, quantity: 2 }] });
  assert.equal(built.ok, true);
  assert.deepEqual(built.payload.items, [{ productId: 1, quantity: 2 }]);
  assert.equal(buildCreateOrderPayload({ gamingSessionId: 7, paymentMethod: 'Wallet', items: [] }).ok, false);
  assert.equal(buildCreateOrderPayload({ gamingSessionId: 0, paymentMethod: 'Wallet', items: [{ productId: 1, quantity: 1 }] }).ok, false);
  assert.equal(buildCreateOrderPayload({ gamingSessionId: 7, paymentMethod: 'Card', items: [{ productId: 1, quantity: 1 }] }).ok, false);
  const duplicated = buildCreateOrderPayload({ gamingSessionId: 7, paymentMethod: 'Wallet', items: [{ productId: 1, quantity: 1 }, { productId: 1, quantity: 2 }] });
  assert.deepEqual(duplicated.payload.items, [{ productId: 1, quantity: 1 }], 'A duplicated product is sent once');
});

test('HTTP checkout creates a distinct key per payment method and reuses it on retry', t => {
  const getRandomValues = globalThis.crypto.getRandomValues.bind(globalThis.crypto);
  t.mock.getter(globalThis, 'crypto', () => ({ getRandomValues }));
  const entries = new Map();
  const storage = { getItem: key => entries.get(key), setItem: (key, value) => entries.set(key, value) };
  const keys = new Set();
  for (const paymentMethod of ['Cash', 'Wallet', 'ZaloPay']) {
    const input = { gamingSessionId: 7, items: [{ productId: 1, quantity: 2 }], paymentMethod };
    const { idempotencyKey } = beginOrderIntent(input, { storage });
    assert.match(idempotencyKey, /^checkout:[\da-f]{8}-[\da-f]{4}-4[\da-f]{3}-[89ab][\da-f]{3}-[\da-f]{12}$/);
    assert.equal(beginOrderIntent(input, { storage }).idempotencyKey, idempotencyKey);
    keys.add(idempotencyKey);
  }
  assert.equal(keys.size, 3);
});

test('voucher preview needs a code and a non-empty cart', () => {
  assert.equal(buildVoucherPreviewPayload({ code: 'NEXORA10', items: [{ productId: 1, quantity: 1 }] }).ok, true);
  assert.equal(buildVoucherPreviewPayload({ code: '  ', items: [{ productId: 1, quantity: 1 }] }).ok, false);
  assert.equal(buildVoucherPreviewPayload({ code: 'NEXORA10', items: [] }).ok, false);
});

test('a cancellation request needs a reason and a valid order id', () => {
  assert.equal(buildCancellationPayload({ reason: 'Khách đổi ý' }).ok, true);
  assert.equal(buildCancellationPayload({ reason: '   ' }).ok, false);
  assert.equal(buildCancellationPayload({ reason: 'x'.repeat(251) }).ok, false);
  const withItems = buildCancellationPayload({ reason: 'Khách đổi ý', itemIds: [3, 1, 2] });
  assert.deepEqual(withItems.payload.itemIds, [1, 2, 3], 'Selected lines are sorted');
  assert.equal(buildCancellationPayload({ reason: 'ok', itemIds: [1, 1] }).ok, false, 'A duplicated line is rejected');
  assert.equal(buildCancellationPayload({ reason: 'ok', itemIds: [] }).ok, false, 'An empty line set is rejected');
});

test('a staff cancellation needs the rowversion of the order', () => {
  const built = buildStaffCancellationPayload({ reason: 'Hủy tại quầy', expectedVersion: 'AAAAAAAAAAE=' });
  assert.equal(built.ok, true);
  assert.equal(built.payload.expectedVersion, 'AAAAAAAAAAE=');
  assert.equal(buildStaffCancellationPayload({ reason: 'Hủy tại quầy' }).ok, false, 'A missing rowversion blocks the cancel');
});

test('customer and staff cancellation rules block the states that cannot be cancelled', () => {
  const order = {
    id: 12, status: 'Pending',
    items: [{ id: 21, status: 'Pending' }],
    payment: { method: 'Wallet', paymentStatus: 'Paid' },
    cancellationRequests: [],
  };
  assert.equal(orderCanRequestCancellation(order), true);
  assert.equal(orderCanRequestCancellation({ ...order, status: 'Cancelled' }), false);
  assert.equal(orderCanRequestCancellation({ ...order, status: 'AwaitingPayment' }), false);
  assert.equal(orderCanRequestCancellation({ ...order, items: [{ id: 21, status: 'Confirmed' }] }), false);
  assert.equal(orderCanRequestCancellation({ ...order, payment: { method: 'Cash', paymentStatus: 'Paid' } }), false, 'Collected cash is handled at the counter');
  assert.equal(orderCanRequestCancellation({ ...order, cancellationRequests: [{ id: 5, status: 'Pending' }] }), false, 'A pending request blocks a second one');
  assert.equal(orderHasPendingCancellation({ ...order, cancellationRequests: [{ id: 5, status: 'Pending' }] }), true);
  assert.equal(orderHasPendingCancellation({ ...order, cancellationRequests: [{ id: 5, status: 'Rejected' }] }), false);
  assert.equal(orderCanCancel(order), true);
  assert.equal(orderCanCancel({ ...order, payment: { method: 'Cash', paymentStatus: 'Paid' } }), false);
});

test('customer and staff see the same status labels for a cancellation', () => {
  assert.equal(cancellationStatusLabel('Pending'), 'Đang chờ xử lý');
  assert.equal(cancellationStatusLabel('Approved'), 'Đã duyệt hủy');
  assert.equal(cancellationStatusLabel('Rejected'), 'Đã từ chối');
  assert.equal(orderStatusLabel('AwaitingPayment'), 'Chờ thanh toán');
});
