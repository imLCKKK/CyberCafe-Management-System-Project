import { ApiError, apiRequest } from '../../shared/apiClient.js';

const positiveId = value => Number.isSafeInteger(value) && value > 0;
const nonNegInt = value => Number.isSafeInteger(value) && value >= 0;
const validTimestamp = value => typeof value === 'string' && Number.isFinite(Date.parse(value));
const invalid = () => new ApiError('Dữ liệu kho trả về không hợp lệ. Vui lòng tải lại.', 200);

export const MAX_MANUAL_DELTA = 1_000_000;

export function validateInventoryItem(row) {
  if (!row || !positiveId(row.id) || typeof row.name !== 'string'
    || !nonNegInt(row.stockQuantity) || typeof row.isActive !== 'boolean'
    || !nonNegInt(row.currentPrice) || !positiveId(row.categoryId)) {
    throw invalid();
  }
  return row;
}

export function validateInventoryMovement(row) {
  if (!row || !positiveId(row.id) || !positiveId(row.productId)
    || !['Receive', 'Adjust', 'Sale', 'Return'].includes(row.type)
    || !Number.isSafeInteger(row.quantityDelta) || row.quantityDelta === 0
    || !nonNegInt(row.stockAfter) || typeof row.reason !== 'string'
    || (row.orderItemId != null && !positiveId(row.orderItemId))
    || (row.orderId != null && !positiveId(row.orderId))
    || (row.employeeId != null && !positiveId(row.employeeId))
    || !validTimestamp(row.recordedAt)) {
    throw invalid();
  }
  const stockBefore = nonNegInt(row.stockBefore) ? row.stockBefore : Math.max(0, row.stockAfter - row.quantityDelta);
  return { ...row, stockBefore };
}

export function buildMovementQuery(filters = {}) {
  if (!filters) return '';
  const params = new URLSearchParams();
  if (positiveId(Number(filters.productId))) params.set('productId', String(Number(filters.productId)));
  if (filters.type && filters.type !== 'all') params.set('type', filters.type);
  if (positiveId(Number(filters.orderId))) params.set('orderId', String(Number(filters.orderId)));
  if (positiveId(Number(filters.orderItemId))) params.set('orderItemId', String(Number(filters.orderItemId)));
  if (filters.from) params.set('from', filters.from);
  if (filters.to) params.set('to', filters.to);
  const q = typeof filters.query === 'string' ? filters.query.trim() : '';
  if (q) params.set('query', q);
  const encoded = params.toString();
  return encoded ? `?${encoded}` : '';
}

export async function getInventory(signal) {
  const items = await apiRequest('/admin/inventory', { signal });
  if (!Array.isArray(items)) throw invalid();
  return items.map(validateInventoryItem);
}

export async function getInventoryMovements(filters, signal) {
  const rows = await apiRequest(`/admin/inventory/movements${buildMovementQuery(filters)}`, { signal });
  if (!Array.isArray(rows)) throw invalid();
  return rows.map(validateInventoryMovement);
}

export async function createInventoryMovement(body, idempotencyKey) {
  if (!idempotencyKey || typeof idempotencyKey !== 'string') {
    throw new ApiError('Thiếu khóa chống lặp Idempotency-Key.', 400);
  }
  const saved = await apiRequest('/admin/inventory/movements', {
    method: 'POST',
    body,
    headers: { 'Idempotency-Key': idempotencyKey },
  });
  return validateInventoryMovement(saved);
}

export async function updateProductStatus(productId, isActive) {
  if (!positiveId(productId)) throw new ApiError('ID sản phẩm không hợp lệ.', 400);
  const updated = await apiRequest(`/admin/products/${productId}/status`, {
    method: 'PUT',
    body: { isActive: Boolean(isActive) },
  });
  return validateInventoryItem(updated);
}

export function movementTypeLabel(type) {
  return ({
    Receive: 'Nhập kho',
    Adjust: 'Điều chỉnh',
    Sale: 'Xuất theo đơn',
    Return: 'Hoàn từ đơn',
  })[type] || type;
}

export function movementStatusTone(type) {
  return ({
    Receive: 'In',
    Adjust: 'Adjust',
    Sale: 'Out',
    Return: 'Return',
  })[type] || type;
}

export function inventoryDateTime(value) {
  return `${new Intl.DateTimeFormat('vi-VN', {
    timeZone: 'Asia/Ho_Chi_Minh',
    year: 'numeric',
    month: '2-digit',
    day: '2-digit',
    hour: '2-digit',
    minute: '2-digit',
    second: '2-digit',
    hourCycle: 'h23',
  }).format(new Date(value))} UTC+07:00`;
}
