import assert from 'node:assert/strict';
import { afterEach, beforeEach, test } from 'node:test';
import { clearStoredSession, markSessionVerified, storeSession } from '../auth/api.js';
import {
  ADMIN_ORDER_FILTERS,
  approveOrderRefund,
  buildCashCollectionPayload,
  buildCancellationPayload,
  buildCreateOrderPayload,
  buildOrderItems,
  buildOrderVersionPayload,
  buildStaffCancellationPayload,
  buildVoucherPreviewPayload,
  cancelOrder,
  collectCashForOrder,
  confirmOrderItem,
  createOrder,
  fetchAdminOrder,
  fetchAdminOrders,
  fetchClientOrder,
  fetchClientOrders,
  fetchOrderRefund,
  fetchOrderRefunds,
  isValidIdempotencyKey,
  normalizeOrderStatus,
  normalizePaymentMethod,
  orderAwaitingPayment,
  orderCanCancel,
  orderCanCollectCash,
  orderCanConfirmItems,
  orderCanRequestCancellation,
  orderHasPendingCancellation,
  previewVoucher,
  rejectOrderCancellation,
  replaceOrderRefund,
  requestOrderCancellation,
  validateOrder,
} from './orderApi.js';

const original = { fetch: globalThis.fetch, storage: globalThis.localStorage, window: globalThis.window };

const payment = {
  method: 'Wallet', paymentStatus: 'Paid', collectedAmount: 60000, refundedAmount: 0,
  refundPendingAmount: 0, refundUnresolvedAmount: 0, outstandingAmount: 0,
  paymentId: 5, paymentUrl: null, expiresAtUtc: null, requiresReconciliation: false,
};
const order = {
  id: 12, customerId: 3, gamingSessionId: 7, createdByEmployeeId: null,
  createdAtUtc: '2026-12-01T03:00:00Z', status: 'Pending', version: 'AAAAAAAAAAE=',
  subtotal: 60000, discountAmount: 0, originalPayable: 60000, cancelledAmount: 0, payableAmount: 60000,
  voucher: null,
  items: [{ id: 21, productId: 4, productNameSnapshot: 'Mì xào bò', quantity: 2, unitPrice: 30000, discountAmount: 0, netAmount: 60000, status: 'Pending', cancelReason: null }],
  payment,
  cancellationRequests: [],
};
const page = items => ({ items, page: 1, pageSize: 20, totalCount: items.length });

let requests;
beforeEach(() => {
  const storage = new Map();
  globalThis.localStorage = { getItem: key => storage.get(key) ?? null, setItem: (key, value) => storage.set(key, value), removeItem: key => storage.delete(key) };
  globalThis.window = { dispatchEvent() {} };
  const session = { accountType: 'customer', accessToken: 'order-test-only-verified-token' };
  storeSession(session); markSessionVerified(session);
  requests = [];
});
afterEach(() => {
  clearStoredSession(); globalThis.fetch = original.fetch;
  if (original.storage === undefined) delete globalThis.localStorage; else globalThis.localStorage = original.storage;
  if (original.window === undefined) delete globalThis.window; else globalThis.window = original.window;
});
function respond(body, status = 200) {
  globalThis.fetch = async (url, config) => { requests.push({ url, config }); return Response.json(body, { status }); };
}

test('payment methods and statuses only accept the values the server allows', () => {
  assert.equal(normalizePaymentMethod('wallet'), 'Wallet');
  assert.equal(normalizePaymentMethod(' CASH '), 'Cash');
  assert.equal(normalizePaymentMethod('zalopay'), 'ZaloPay');
  assert.equal(normalizePaymentMethod('card'), null);
  assert.equal(normalizePaymentMethod(null), null);
  assert.equal(normalizeOrderStatus('Mixed'), 'Mixed');
  assert.equal(normalizeOrderStatus('Preparing'), null);
  assert.deepEqual(ADMIN_ORDER_FILTERS.includes('AwaitingPayment'), true);
  assert.deepEqual(ADMIN_ORDER_FILTERS.includes('Preparing'), false);
});

test('idempotency keys follow the 8-100 ASCII scope rule of the checkout contract', () => {
  assert.equal(isValidIdempotencyKey('checkout:550e8400'), true);
  assert.equal(isValidIdempotencyKey('short'), false);
  assert.equal(isValidIdempotencyKey('x'.repeat(101)), false);
  assert.equal(isValidIdempotencyKey('has space here'), false);
  assert.equal(isValidIdempotencyKey('mã-đặt-món'), false);
  assert.equal(isValidIdempotencyKey(null), false);
});

test('cart lines drop invalid rows, duplicate products and quantities outside the server range', () => {
  assert.deepEqual(buildOrderItems([
    { productId: 4, quantity: 2 }, { productId: 4, quantity: 3 }, { productId: 0, quantity: 1 },
    { productId: 9, quantity: 0 }, { productId: 9, quantity: 100 }, null, { productId: 11, quantity: 1 },
  ]), [{ productId: 4, quantity: 2 }, { productId: 11, quantity: 1 }]);
  assert.deepEqual(buildOrderItems('nope'), []);
});

test('create order payload requires an active session, valid items and a known payment method', () => {
  const valid = buildCreateOrderPayload({ gamingSessionId: 7, items: [{ productId: 4, quantity: 2 }], paymentMethod: 'Wallet', voucherCode: ' FOOD20 ' });
  assert.equal(valid.ok, true);
  assert.deepEqual(valid.payload, { gamingSessionId: 7, items: [{ productId: 4, quantity: 2 }], paymentMethod: 'Wallet', voucherCode: 'FOOD20' });
  assert.equal(buildCreateOrderPayload({ gamingSessionId: 0, items: [{ productId: 4, quantity: 1 }], paymentMethod: 'Wallet' }).ok, false);
  assert.equal(buildCreateOrderPayload({ gamingSessionId: 7, items: [], paymentMethod: 'Wallet' }).ok, false);
  assert.equal(buildCreateOrderPayload({ gamingSessionId: 7, items: [{ productId: 4, quantity: 1 }], paymentMethod: 'Card' }).ok, false);
  assert.equal('voucherCode' in buildCreateOrderPayload({ gamingSessionId: 7, items: [{ productId: 4, quantity: 1 }], paymentMethod: 'Cash' }).payload, false);
});

test('staff mutations carry the rowversion and only confirm cash after money arrived', () => {
  assert.deepEqual(buildOrderVersionPayload({ expectedVersion: 'AAAAAAAAAAE=' }).payload, { expectedVersion: 'AAAAAAAAAAE=' });
  assert.equal(buildOrderVersionPayload({}).ok, false);
  assert.equal(buildCashCollectionPayload({ expectedVersion: 'AAAAAAAAAAE=', cashReceived: true }).ok, true);
  assert.equal(buildCashCollectionPayload({ expectedVersion: 'AAAAAAAAAAE=', cashReceived: false }).ok, false);
  assert.equal(buildCashCollectionPayload({ expectedVersion: 'AAAAAAAAAAE=' }).ok, false);
});

test('voucher preview sends the code with the cart and never a price or total', () => {
  const built = buildVoucherPreviewPayload({ code: ' FOOD20 ', items: [{ productId: 4, quantity: 2 }] });
  assert.deepEqual(built.payload, { code: 'FOOD20', items: [{ productId: 4, quantity: 2 }] });
  assert.equal(buildVoucherPreviewPayload({ code: ' ', items: [{ productId: 4, quantity: 1 }] }).ok, false);
  assert.equal(buildVoucherPreviewPayload({ code: 'FOOD20', items: [] }).ok, false);
});

test('create order posts the contract body with an idempotency header', async () => {
  respond(order, 201);
  assert.deepEqual(await createOrder({ gamingSessionId: 7, items: [{ productId: 4, quantity: 2 }], paymentMethod: 'Wallet' }, { idempotencyKey: 'checkout:550e8400-e29b-41d4-a716-446655440000' }), order);
  assert.equal(requests[0].url, '/api/client/orders');
  assert.equal(requests[0].config.method, 'POST');
  assert.equal(requests[0].config.headers.get('Idempotency-Key'), 'checkout:550e8400-e29b-41d4-a716-446655440000');
  assert.deepEqual(JSON.parse(requests[0].config.body), { gamingSessionId: 7, items: [{ productId: 4, quantity: 2 }], paymentMethod: 'Wallet' });
});

test('a client order never sends prices, totals or a customer id to the server', async () => {
  respond(order, 201);
  await createOrder({
    gamingSessionId: 7, items: [{ productId: 4, quantity: 2, unitPrice: 1, netAmount: 1 }],
    paymentMethod: 'Cash', customerId: 99, subtotal: 1, total: 1, status: 'Paid',
  }, { idempotencyKey: 'checkout:550e8400-e29b-41d4-a716-446655440000' });
  assert.deepEqual(JSON.parse(requests[0].config.body), {
    gamingSessionId: 7, items: [{ productId: 4, quantity: 2 }], paymentMethod: 'Cash',
  });
});

test('reading orders uses the paged routes and rejects malformed snapshots', async () => {
  respond(page([order]));
  assert.deepEqual((await fetchClientOrders()).items[0].id, 12);
  assert.equal(requests[0].url, '/api/client/orders?page=1&pageSize=20');
  respond(order);
  assert.equal((await fetchClientOrder(12)).id, 12);
  assert.equal(requests[1].url, '/api/client/orders/12');
  respond(page([order]));
  assert.equal((await fetchAdminOrders({ status: 'Pending' })).items.length, 1);
  assert.equal(requests[2].url, '/api/admin/orders?page=1&pageSize=20&status=Pending');
  respond(order);
  assert.equal((await fetchAdminOrder(12)).id, 12);
  await assert.rejects(fetchAdminOrders({ status: 'Preparing' }), /không hợp lệ/);
  await assert.rejects(fetchAdminOrders({ customerId: 0 }), /không hợp lệ/);
  await assert.rejects(fetchClientOrders({ pageSize: 500 }), /không hợp lệ/);
});

test('order snapshots must keep the server totals consistent', () => {
  assert.equal(validateOrder(order).id, 12);
  assert.throws(() => validateOrder({ ...order, subtotal: 70000 }), /không hợp lệ/);
  assert.throws(() => validateOrder({ ...order, payableAmount: 1 }), /không hợp lệ/);
  assert.throws(() => validateOrder({ ...order, status: 'Preparing' }), /không hợp lệ/);
  assert.throws(() => validateOrder({ ...order, items: [{ ...order.items[0], netAmount: 1 }] }), /không hợp lệ/);
  assert.throws(() => validateOrder({ ...order, payment: { ...payment, outstandingAmount: -1 } }), /không hợp lệ/);
  assert.throws(() => validateOrder({ ...order, version: '' }), /không hợp lệ/);
});

test('staff confirm and cash collection post the expected version and never invent an amount', async () => {
  respond(order);
  await confirmOrderItem(12, 21, { expectedVersion: 'AAAAAAAAAAE=' });
  assert.equal(requests[0].url, '/api/admin/orders/12/items/21/confirm');
  assert.deepEqual(JSON.parse(requests[0].config.body), { expectedVersion: 'AAAAAAAAAAE=' });
  respond(order);
  await collectCashForOrder(12, { expectedVersion: 'AAAAAAAAAAE=', cashReceived: true });
  assert.equal(requests[1].url, '/api/admin/orders/12/cash-collections');
  assert.deepEqual(JSON.parse(requests[1].config.body), { expectedVersion: 'AAAAAAAAAAE=', cashReceived: true });
  await assert.rejects(confirmOrderItem(12, 21, {}), /expectedVersion/);
  await assert.rejects(collectCashForOrder(12, { expectedVersion: 'AAAAAAAAAAE=', cashReceived: false }), /đã nhận đủ tiền/);
  assert.equal(requests.length, 2);
});

test('voucher preview keeps the server discount arithmetic', async () => {
  respond({ code: 'FOOD20', subtotal: 60000, discountAmount: 12000, totalAmount: 48000 });
  assert.deepEqual(await previewVoucher({ code: 'FOOD20', items: [{ productId: 4, quantity: 2 }] }), {
    code: 'FOOD20', subtotal: 60000, discountAmount: 12000, totalAmount: 48000,
  });
  assert.equal(requests[0].url, '/api/client/vouchers/preview');
  respond({ code: 'FOOD20', subtotal: 60000, discountAmount: 12000, totalAmount: 60000 });
  await assert.rejects(previewVoucher({ code: 'FOOD20', items: [{ productId: 4, quantity: 2 }] }), /không hợp lệ/);
});

test('client rules only allow confirming paid orders and collecting unpaid cash', () => {
  assert.equal(orderCanConfirmItems(order), true);
  assert.equal(orderCanConfirmItems({ ...order, payment: { ...payment, paymentStatus: 'PendingCollection' } }), false);
  assert.equal(orderCanConfirmItems({ ...order, status: 'AwaitingPayment' }), false);
  assert.equal(orderCanConfirmItems({ ...order, items: [{ ...order.items[0], status: 'Confirmed' }] }), false);
  const cashOrder = { ...order, payment: { ...payment, method: 'Cash', paymentStatus: 'PendingCollection', collectedAmount: 0, outstandingAmount: 60000 } };
  assert.equal(orderCanCollectCash(cashOrder), true);
  assert.equal(orderCanCollectCash(order), false);
  assert.equal(orderCanCollectCash({ ...cashOrder, payment: { ...cashOrder.payment, outstandingAmount: 0 } }), false);
  assert.equal(orderAwaitingPayment({ ...order, status: 'AwaitingPayment' }), true);
  assert.equal(orderAwaitingPayment(order), false);
});

const cancellation = {
  id: 31, orderId: 12, itemIds: [21], status: 'Pending', reason: 'Khách đổi ý',
  resolutionReason: null, requestedAtUtc: '2026-12-01T04:00:00Z', resolvedAtUtc: null,
};
const refund = {
  id: 41, orderId: 12, refundOfPaymentId: 5, orderDetailId: 21,
  sourceItems: [{ orderDetailId: 21, amount: 60000 }], amount: 60000, method: 'ZaloPay',
  status: 'Pending', reason: 'Hủy món', createdAtUtc: '2026-12-01T04:00:00Z',
  approvedByEmployeeId: null, approvedAtUtc: null, failureReason: null,
  replacementOfRefundId: null, replacedByRefundId: null,
  canApprove: true, canReplace: false, orderVersion: 'AAAAAAAAAAE=',
};

test('cancellation payloads require a reason and a valid item set', () => {
  assert.deepEqual(buildCancellationPayload({ reason: '  Khách đổi ý  ' }).payload, { reason: 'Khách đổi ý' });
  assert.equal(buildCancellationPayload({ reason: '   ' }).ok, false);
  assert.equal(buildCancellationPayload({ reason: 'x'.repeat(251) }).ok, false);
  assert.deepEqual(buildCancellationPayload({ reason: 'Hủy', itemIds: [3, 1] }).payload, { reason: 'Hủy', itemIds: [1, 3] });
  assert.equal(buildCancellationPayload({ reason: 'Hủy', itemIds: [] }).ok, false);
  assert.equal(buildCancellationPayload({ reason: 'Hủy', itemIds: [0] }).ok, false);
  assert.equal(buildCancellationPayload({ reason: 'Hủy', itemIds: [1, 1] }).ok, false);
  // Không gửi itemIds nghĩa là hủy toàn đơn.
  assert.equal('itemIds' in buildCancellationPayload({ reason: 'Hủy' }).payload, false);
});

test('staff cancellation payloads carry the rowversion and the request id', () => {
  const built = buildStaffCancellationPayload({ reason: 'Hủy', expectedVersion: 'AAAAAAAAAAE=', cancellationRequestId: 31 });
  assert.deepEqual(built.payload, { reason: 'Hủy', expectedVersion: 'AAAAAAAAAAE=', cancellationRequestId: 31 });
  assert.equal(buildStaffCancellationPayload({ reason: 'Hủy' }).ok, false);
  assert.equal(buildStaffCancellationPayload({ reason: '', expectedVersion: 'AAAAAAAAAAE=' }).ok, false);
  assert.equal(buildStaffCancellationPayload({ reason: 'Hủy', expectedVersion: 'AAAAAAAAAAE=', cancellationRequestId: 0 }).ok, false);
});

test('client cancellation request posts the reason with an idempotency header', async () => {
  respond(cancellation, 201);
  assert.deepEqual(await requestOrderCancellation(12, { reason: 'Khách đổi ý' }, { idempotencyKey: 'cancel:550e8400-e29b-41d4' }), cancellation);
  assert.equal(requests[0].url, '/api/client/orders/12/cancellation-requests');
  assert.equal(requests[0].config.method, 'POST');
  assert.equal(requests[0].config.headers.get('Idempotency-Key'), 'cancel:550e8400-e29b-41d4');
  assert.deepEqual(JSON.parse(requests[0].config.body), { reason: 'Khách đổi ý' });
  await assert.rejects(requestOrderCancellation(12, { reason: '' }), /lý do hủy/i);
  await assert.rejects(requestOrderCancellation(0, { reason: 'Hủy' }), /không hợp lệ/);
});

test('staff cancel and reject post the rowversion on the contract routes', async () => {
  respond(order);
  await cancelOrder(12, { reason: 'Hủy tại quầy', expectedVersion: 'AAAAAAAAAAE=' }, { idempotencyKey: 'admin-cancel:550e8400' });
  assert.equal(requests[0].url, '/api/admin/orders/12/cancellations');
  assert.deepEqual(JSON.parse(requests[0].config.body), { reason: 'Hủy tại quầy', expectedVersion: 'AAAAAAAAAAE=' });
  respond(order);
  await rejectOrderCancellation(12, 31, { reason: 'Khách vẫn cần món', expectedVersion: 'AAAAAAAAAAE=' }, { idempotencyKey: 'admin-reject:550e8400' });
  assert.equal(requests[1].url, '/api/admin/orders/12/cancellation-requests/31/reject');
  assert.deepEqual(JSON.parse(requests[1].config.body), { expectedVersion: 'AAAAAAAAAAE=', reason: 'Khách vẫn cần món' });
  await assert.rejects(cancelOrder(12, { reason: 'Hủy' }), /expectedVersion/);
  await assert.rejects(rejectOrderCancellation(12, 31, { reason: '' , expectedVersion: 'AAAAAAAAAAE=' }), /từ chối/i);
});

test('refund administration reads the paged list and approves without sending an amount', async () => {
  respond({ items: [refund], page: 1, pageSize: 20, totalCount: 1 });
  assert.deepEqual((await fetchOrderRefunds(12)).items[0].id, 41);
  assert.equal(requests[0].url, '/api/admin/orders/12/refunds?page=1&pageSize=20');
  respond(refund);
  assert.equal((await fetchOrderRefund(12, 41)).id, 41);
  assert.equal(requests[1].url, '/api/admin/orders/12/refunds/41');
  respond(refund);
  await approveOrderRefund(12, 41, { expectedVersion: 'AAAAAAAAAAE=' }, { idempotencyKey: 'refund-approve:550e8400' });
  assert.equal(requests[2].url, '/api/admin/orders/12/refunds/41/approve');
  assert.deepEqual(JSON.parse(requests[2].config.body), { expectedVersion: 'AAAAAAAAAAE=' });
  respond(refund);
  await replaceOrderRefund(12, 41, { expectedVersion: 'AAAAAAAAAAE=', reason: 'Gửi lại link hoàn' }, { idempotencyKey: 'refund-replace:550e8400' });
  assert.equal(requests[3].url, '/api/admin/orders/12/refunds/41/replacements');
  assert.deepEqual(JSON.parse(requests[3].config.body), { expectedVersion: 'AAAAAAAAAAE=', reason: 'Gửi lại link hoàn' });
  await assert.rejects(approveOrderRefund(12, 41, {}), /expectedVersion/);
  await assert.rejects(fetchOrderRefunds(12, { pageSize: 500 }), /không hợp lệ/);
});

test('client rules block cancellation of collected cash or orders already claimed', () => {
  assert.equal(orderCanRequestCancellation(order), true);
  assert.equal(orderCanRequestCancellation({ ...order, status: 'Cancelled' }), false);
  assert.equal(orderCanRequestCancellation({ ...order, items: [{ ...order.items[0], status: 'Confirmed' }] }), false);
  assert.equal(orderCanRequestCancellation({ ...order, cancellationRequests: [cancellation] }), false);
  const collectedCash = { ...order, payment: { ...payment, method: 'Cash', paymentStatus: 'Paid' } };
  assert.equal(orderCanRequestCancellation(collectedCash), false);
  assert.equal(orderCanCancel(collectedCash), false);
  assert.equal(orderCanCancel(order), true);
  assert.equal(orderHasPendingCancellation({ ...order, cancellationRequests: [cancellation] }), true);
  assert.equal(orderHasPendingCancellation(order), false);
});
