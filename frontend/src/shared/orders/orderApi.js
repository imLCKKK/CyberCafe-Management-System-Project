import { ApiError, apiRequest } from '../apiClient.js';

export const ORDER_STATUSES = Object.freeze({
  Pending: 'Pending',
  Confirmed: 'Confirmed',
  Mixed: 'Mixed',
  Cancelled: 'Cancelled',
  AwaitingPayment: 'AwaitingPayment',
  Expired: 'Expired',
});

export const PAYMENT_METHODS = Object.freeze({
  Wallet: 'Wallet',
  Cash: 'Cash',
  ZaloPay: 'ZaloPay',
});

export const PAYMENT_STATUSES = Object.freeze([
  'Paid', 'NotRequired', 'PendingCollection', 'Pending', 'Failed', 'Expired',
  'RefundPending', 'Refunded', 'PartiallyRefunded',
]);

export const ORDER_STATUS_VALUES = Object.freeze(Object.values(ORDER_STATUSES));
export const PAYMENT_METHOD_VALUES = Object.freeze(Object.values(PAYMENT_METHODS));

// Server chỉ chấp nhận bộ lọc trạng thái đơn đã chốt trong contract đơn món.
export const ADMIN_ORDER_FILTERS = Object.freeze(['Pending', 'Confirmed', 'Mixed', 'Cancelled', 'AwaitingPayment', 'Expired']);

const ITEM_STATUSES = Object.freeze(['Pending', 'Confirmed', 'Cancelled']);

const IDEMPOTENCY_MIN = 8;
const IDEMPOTENCY_MAX = 100;

const positiveId = value => Number.isSafeInteger(value) && value > 0;
const moneyValue = value => Number.isSafeInteger(value) && value >= 0 && value <= 999999999;
const date = value => typeof value === 'string' && Number.isFinite(Date.parse(value));
const optionalDate = value => value == null || date(value);
const optionalText = value => value == null || typeof value === 'string';
const invalid = () => new ApiError('Dữ liệu đơn món từ máy chủ không hợp lệ. Vui lòng tải lại.', 200);

export function isValidIdempotencyKey(value) {
  if (typeof value !== 'string') return false;
  const key = value.trim();
  if (key.length < IDEMPOTENCY_MIN || key.length > IDEMPOTENCY_MAX) return false;
  return /^[A-Za-z0-9._:-]+$/.test(key);
}

export function normalizePaymentMethod(value) {
  if (typeof value !== 'string') return null;
  const method = value.trim().toLowerCase();
  if (method === 'wallet') return PAYMENT_METHODS.Wallet;
  if (method === 'cash') return PAYMENT_METHODS.Cash;
  if (method === 'zalopay') return PAYMENT_METHODS.ZaloPay;
  return null;
}

export function normalizeOrderStatus(value) {
  if (typeof value !== 'string') return null;
  const status = value.trim();
  return ORDER_STATUS_VALUES.includes(status) ? status : null;
}

export function buildOrderItems(items) {
  if (!Array.isArray(items)) return [];
  const seen = new Set();
  const result = [];
  for (const item of items) {
    if (!item || typeof item !== 'object') continue;
    const productId = Number(item.productId);
    const quantity = Number(item.quantity);
    if (!positiveId(productId)) continue;
    if (!Number.isSafeInteger(quantity) || quantity < 1 || quantity > 99) continue;
    if (seen.has(productId)) continue;
    seen.add(productId);
    result.push({ productId, quantity });
  }
  return result;
}

export function buildCreateOrderPayload(input = {}) {
  const items = buildOrderItems(input.items);
  if (!items.length) return { ok: false, error: 'Chưa có món nào hợp lệ để đặt.' };
  if (items.length > 100) return { ok: false, error: 'Giỏ món chỉ nhận tối đa 100 món khác nhau.' };
  const gamingSessionId = Number(input.gamingSessionId);
  if (!positiveId(gamingSessionId)) {
    return { ok: false, error: 'Không tìm thấy phiên chơi đang hoạt động để gọi món.' };
  }
  const paymentMethod = normalizePaymentMethod(input.paymentMethod);
  if (!paymentMethod) return { ok: false, error: 'Phương thức thanh toán không hợp lệ.' };
  const payload = { gamingSessionId, items, paymentMethod };
  const voucherCode = typeof input.voucherCode === 'string' ? input.voucherCode.trim() : '';
  if (voucherCode) payload.voucherCode = voucherCode;
  return { ok: true, payload };
}

export function buildOrderVersionPayload(input = {}) {
  const expectedVersion = input.expectedVersion;
  if (typeof expectedVersion !== 'string' || !expectedVersion.trim()) {
    return { ok: false, error: 'Thiếu phiên bản đơn (expectedVersion). Vui lòng tải lại đơn.' };
  }
  return { ok: true, payload: { expectedVersion } };
}

export function buildCashCollectionPayload(input = {}) {
  const version = buildOrderVersionPayload(input);
  if (!version.ok) return version;
  if (input.cashReceived !== true) {
    return { ok: false, error: 'Chỉ ghi nhận thu tiền mặt sau khi đã nhận đủ tiền.' };
  }
  return { ok: true, payload: { ...version.payload, cashReceived: true } };
}

export function buildVoucherPreviewPayload(input = {}) {
  const code = typeof input.code === 'string' ? input.code.trim() : '';
  if (!code) return { ok: false, error: 'Nhập mã voucher để tính thử.' };
  const items = buildOrderItems(input.items);
  if (!items.length) return { ok: false, error: 'Giỏ món đang trống nên chưa thể tính thử voucher.' };
  return { ok: true, payload: { code, items } };
}

function readOrderItem(row) {
  if (!row || !positiveId(row.id) || !positiveId(row.productId) || typeof row.productNameSnapshot !== 'string'
    || !Number.isSafeInteger(row.quantity) || row.quantity < 1
    || !moneyValue(row.unitPrice) || !moneyValue(row.discountAmount) || !moneyValue(row.netAmount)
    || !ITEM_STATUSES.includes(row.status) || !optionalText(row.cancelReason)) throw invalid();
  if (row.netAmount + row.discountAmount !== row.unitPrice * row.quantity) throw invalid();
  return row;
}

function readOrderPayment(row) {
  if (!row || !optionalText(row.method) || !PAYMENT_STATUSES.includes(row.paymentStatus)
    || !moneyValue(row.collectedAmount) || !moneyValue(row.refundedAmount)
    || !moneyValue(row.refundPendingAmount) || !moneyValue(row.refundUnresolvedAmount)
    || !moneyValue(row.outstandingAmount)
    || (row.paymentId != null && !positiveId(row.paymentId))
    || !optionalText(row.paymentUrl) || !optionalDate(row.expiresAtUtc)
    || typeof row.requiresReconciliation !== 'boolean') throw invalid();
  return row;
}

function readVoucherSnapshot(row) {
  if (row === null || row === undefined) return null;
  if (!row || !positiveId(row.promotionId) || typeof row.code !== 'string'
    || !['Percent', 'Fixed'].includes(row.discountType)
    || !Number.isFinite(row.discountValue) || row.discountValue <= 0
    || !moneyValue(row.discountAmount)) throw invalid();
  return row;
}

export function validateOrder(row) {
  if (!row || !positiveId(row.id) || !positiveId(row.customerId)
    || (row.gamingSessionId != null && !positiveId(row.gamingSessionId))
    || (row.createdByEmployeeId != null && !positiveId(row.createdByEmployeeId))
    || !date(row.createdAtUtc) || !ORDER_STATUS_VALUES.includes(row.status)
    || typeof row.version !== 'string' || !row.version.trim()
    || !moneyValue(row.subtotal) || !moneyValue(row.discountAmount) || !moneyValue(row.originalPayable)
    || !moneyValue(row.cancelledAmount) || !moneyValue(row.payableAmount)
    || !Array.isArray(row.items) || !Array.isArray(row.cancellationRequests)) throw invalid();
  if (row.subtotal - row.discountAmount !== row.originalPayable) throw invalid();
  if (row.originalPayable - row.cancelledAmount !== row.payableAmount) throw invalid();
  if (row.items.length > 100) throw invalid();
  if (new Set(row.items.map((item) => item.id)).size !== row.items.length) throw invalid();
  row.items.forEach(readOrderItem);
  readOrderPayment(row.payment);
  readVoucherSnapshot(row.voucher);
  return row;
}

export function validateOrderPage(result, page, pageSize) {
  if (!result || result.page !== page || result.pageSize !== pageSize
    || !Number.isSafeInteger(result.totalCount) || result.totalCount < 0
    || !Array.isArray(result.items) || result.items.length > pageSize
    || result.totalCount < result.items.length) throw invalid();
  result.items.forEach(validateOrder);
  return result;
}

function newIdempotencyKey() {
  const random = globalThis.crypto?.randomUUID?.();
  if (random) return `order-${random}`;
  return `order-${Date.now()}-${Math.random().toString(36).slice(2, 12)}`;
}

export async function createOrder(input, { idempotencyKey, signal } = {}) {
  const built = buildCreateOrderPayload(input);
  if (!built.ok) throw new ApiError(built.error, 400);
  const key = isValidIdempotencyKey(idempotencyKey) ? idempotencyKey.trim() : newIdempotencyKey();
  const order = await apiRequest('/client/orders', {
    method: 'POST', signal,
    headers: { 'Idempotency-Key': key },
    body: built.payload,
  });
  return validateOrder(order);
}

export async function fetchClientOrders({ page = 1, pageSize = 20, signal } = {}) {
  if (!positiveId(page) || !positiveId(pageSize) || pageSize > 100) throw invalid();
  const result = await apiRequest(`/client/orders?page=${page}&pageSize=${pageSize}`, { signal });
  return validateOrderPage(result, page, pageSize);
}

export async function fetchClientOrder(orderId, { signal } = {}) {
  if (!positiveId(orderId)) throw invalid();
  return validateOrder(await apiRequest(`/client/orders/${orderId}`, { signal }));
}

export async function fetchAdminOrders({ page = 1, pageSize = 20, status, customerId, signal } = {}) {
  if (!positiveId(page) || !positiveId(pageSize) || pageSize > 100) throw invalid();
  if (status != null && !ADMIN_ORDER_FILTERS.includes(status)) throw invalid();
  if (customerId != null && !positiveId(customerId)) throw invalid();
  const query = new URLSearchParams({ page: String(page), pageSize: String(pageSize) });
  if (status) query.set('status', status);
  if (customerId) query.set('customerId', String(customerId));
  const result = await apiRequest(`/admin/orders?${query}`, { signal });
  return validateOrderPage(result, page, pageSize);
}

export async function fetchAdminOrder(orderId, { signal } = {}) {
  if (!positiveId(orderId)) throw invalid();
  return validateOrder(await apiRequest(`/admin/orders/${orderId}`, { signal }));
}

export async function confirmOrderItem(orderId, detailId, input = {}, { signal } = {}) {
  if (!positiveId(orderId) || !positiveId(detailId)) throw invalid();
  const built = buildOrderVersionPayload(input);
  if (!built.ok) throw new ApiError(built.error, 400);
  return validateOrder(await apiRequest(`/admin/orders/${orderId}/items/${detailId}/confirm`, {
    method: 'POST', signal, body: built.payload,
  }));
}

export async function collectCashForOrder(orderId, input = {}, { signal } = {}) {
  if (!positiveId(orderId)) throw invalid();
  const built = buildCashCollectionPayload(input);
  if (!built.ok) throw new ApiError(built.error, 400);
  return validateOrder(await apiRequest(`/admin/orders/${orderId}/cash-collections`, {
    method: 'POST', signal, body: built.payload,
  }));
}

export async function previewVoucher(input = {}, { signal } = {}) {
  const built = buildVoucherPreviewPayload(input);
  if (!built.ok) throw new ApiError(built.error, 400);
  const preview = await apiRequest('/client/vouchers/preview', { method: 'POST', signal, body: built.payload });
  if (!preview || typeof preview.code !== 'string' || !moneyValue(preview.subtotal)
    || !moneyValue(preview.discountAmount) || !moneyValue(preview.totalAmount)
    || preview.subtotal - preview.discountAmount !== preview.totalAmount) throw invalid();
  return preview;
}

export const orderMoney = value => new Intl.NumberFormat('vi-VN', {
  style: 'currency', currency: 'VND', maximumFractionDigits: 0,
}).format(value);

export const orderDate = value => (date(value)
  ? new Intl.DateTimeFormat('vi-VN', { dateStyle: 'short', timeStyle: 'short', timeZone: 'Asia/Ho_Chi_Minh' }).format(new Date(value))
  : '—');

export const orderStatusLabel = value => ({
  Pending: 'Đang chờ', Confirmed: 'Đã xác nhận', Mixed: 'Xử lý một phần', Cancelled: 'Đã hủy',
  AwaitingPayment: 'Chờ thanh toán', Expired: 'Hết hạn',
}[value] || value);

export const orderItemStatusLabel = value => ({
  Pending: 'Đang chờ', Confirmed: 'Đã xác nhận', Cancelled: 'Đã hủy',
}[value] || value);

export const orderPaymentStatusLabel = value => ({
  Paid: 'Đã thanh toán', NotRequired: 'Không cần thanh toán', PendingCollection: 'Chờ thu tiền mặt',
  Pending: 'Chờ thanh toán', Failed: 'Thanh toán chưa thành công', Expired: 'Giao dịch hết hạn',
  RefundPending: 'Đang chờ hoàn tiền', Refunded: 'Đã hoàn tiền', PartiallyRefunded: 'Đã hoàn một phần',
}[value] || value);

export const orderPaymentMethodLabel = value => ({
  Wallet: 'Ví NEXORA', Cash: 'Tiền mặt', ZaloPay: 'ZaloPay',
}[value] || value || '—');

// Đơn chờ nhân viên nhận món: server chỉ cho xác nhận khi đã đủ tiền.
export function orderCanConfirmItems(order) {
  if (!order) return false;
  if (!['Pending', 'Mixed'].includes(order.status)) return false;
  if (!order.items.some((item) => item.status === 'Pending')) return false;
  return order.payment.paymentStatus === 'Paid' || order.payment.paymentStatus === 'NotRequired';
}

export function orderCanCollectCash(order) {
  if (!order) return false;
  if (order.payment.method !== PAYMENT_METHODS.Cash) return false;
  if (!['Pending', 'Mixed'].includes(order.status)) return false;
  if (!order.items.some((item) => item.status === 'Pending')) return false;
  if (order.payment.paymentStatus !== 'PendingCollection') return false;
  return order.payment.outstandingAmount > 0;
}

export function orderAwaitingPayment(order) {
  return order?.status === ORDER_STATUSES.AwaitingPayment
    || order?.payment.paymentStatus === 'Pending';
}
