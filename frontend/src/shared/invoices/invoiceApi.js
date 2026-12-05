import { ApiError, apiRequest } from '../apiClient.js';
import { apiRequest as authenticatedRequest } from '../auth/api.js';

const id = value => Number.isSafeInteger(value) && value > 0;
const moneyValue = value => Number.isSafeInteger(value) && value >= 0;
const timestamp = value => typeof value === 'string' && /(?:Z|[+-]\d{2}:\d{2})$/i.test(value) && Number.isFinite(Date.parse(value));
const validPaymentTimes = payment => {
  if (payment.providerOccurredAt != null && !timestamp(payment.providerOccurredAt)) return false;
  if (payment.status !== 'Succeeded') return true;
  return timestamp(payment.paymentTime) && timestamp(payment.confirmedAt)
    && ['Source', 'Confirmation'].includes(payment.paymentTimeBasis)
    && (payment.paymentTimeBasis !== 'Confirmation' || Date.parse(payment.paymentTime) === Date.parse(payment.confirmedAt));
};
const invalid = () => new ApiError('Dữ liệu hóa đơn không hợp lệ hoặc vượt giới hạn hiển thị chính xác. Vui lòng tải lại và liên hệ nhân viên.', 200);
const vietnamDayFormatter = new Intl.DateTimeFormat('en-CA', {
  timeZone: 'Asia/Ho_Chi_Minh', year: 'numeric', month: '2-digit', day: '2-digit',
});
const normalizeSearch = value => String(value ?? '').normalize('NFD').replace(/[\u0300-\u036f]/g, '')
  .replace(/đ/g, 'd').replace(/Đ/g, 'D').toLowerCase().replace(/\s+/g, ' ').trim();

export function validateInvoice(row) {
  if (!row || !id(row.id) || !id(row.customerId) || typeof row.customerName !== 'string'
    || !Array.isArray(row.orderIds) || !row.orderIds.every(id) || typeof row.issuedBy !== 'string'
    || (row.gamingSessionId !== null && !id(row.gamingSessionId))
    || !['Staff', 'System'].includes(row.actorType)
    || (row.actorType === 'Staff' ? !id(row.employeeId) : row.employeeId !== null)
    || !Number.isFinite(Date.parse(row.issuedAt)) || !['Pending', 'Paid', 'Cancelled'].includes(row.status)
    || !['subtotal', 'discount', 'grossAmount', 'cancelledAmount', 'refundAmount', 'paidAmount', 'amountDue', 'overpaidAmount'].every(key => moneyValue(row[key]))
    || !Array.isArray(row.lines) || !Array.isArray(row.payments)) throw invalid();
  if (row.lines.some(line => !id(line.id) || typeof line.description !== 'string' || !id(line.quantity)
    || !['unitPrice', 'subtotal', 'discountAmount', 'amount', 'cancelledAmount'].every(key => moneyValue(line[key]))
    || line.amount + line.discountAmount !== line.subtotal || line.cancelledAmount > line.amount)) throw invalid();
  if (row.payments.some(payment => !id(payment.id) || !['Payment', 'Refund'].includes(payment.type)
    || !['Wallet', 'Cash', 'ZaloPay'].includes(payment.method)
    || !['Pending', 'Succeeded', 'Failed', 'Expired'].includes(payment.status) || !moneyValue(payment.amount)
    || !validPaymentTimes(payment))) throw invalid();
  if (row.grossAmount !== row.subtotal - row.discount) throw invalid();
  return row;
}

export function buildInvoiceQuery(filters = {}, admin = false) {
  if (!filters) return '';
  const params = new URLSearchParams();
  if (filters.status && filters.status !== 'all') params.set('status', filters.status);
  if (filters.kind && filters.kind !== 'all') params.set('kind', filters.kind);
  if (filters.from) params.set('from', filters.from);
  if (filters.to) params.set('to', filters.to);
  if (filters.hasRefund === true || filters.hasRefund === 'yes') params.set('hasRefund', 'true');
  else if (filters.hasRefund === false || filters.hasRefund === 'no') params.set('hasRefund', 'false');
  if (admin && id(Number(filters.customerId))) params.set('customerId', String(Number(filters.customerId)));
  const q = typeof filters.query === 'string' ? filters.query.trim() : '';
  if (q) params.set('query', q);
  const encoded = params.toString();
  return encoded ? `?${encoded}` : '';
}

async function apiTextRequest(path, { signal } = {}) {
  try {
    const result = await authenticatedRequest(path, { method: 'GET', signal });
    if (typeof result !== 'string') throw new ApiError('Dữ liệu xuất từ máy chủ không hợp lệ.', 200);
    return result;
  } catch (error) {
    if (error.name === 'AbortError' || error instanceof ApiError || error.code === 'AUTH_SESSION_UNVERIFIED') throw error;
    let details = error.body;
    if (typeof details === 'string') {
      try { details = JSON.parse(details); } catch { details = null; }
    }
    const status = error.status ?? 0;
    const message = status === 401 ? 'Phiên đăng nhập đã hết hạn. Vui lòng đăng nhập lại.'
      : status === 403 ? 'Bạn không có quyền xuất hóa đơn này.'
        : status === 404 ? 'Không tìm thấy hóa đơn để xuất.'
          : status >= 500 ? 'Máy chủ đang gặp lỗi. Vui lòng thử lại sau.'
            : status === 0 ? 'Không thể kết nối máy chủ. Vui lòng thử lại.'
              : details?.detail || details?.message || details?.title || 'Không thể xuất hóa đơn. Vui lòng thử lại.';
    throw new ApiError(message, status, details?.code);
  }
}

export async function listInvoices(admin, signal, filters) {
  const rows = await apiRequest(`/${admin ? 'admin' : 'client'}/invoices${buildInvoiceQuery(filters, admin)}`, { signal });
  if (!Array.isArray(rows)) throw invalid();
  return rows.map(validateInvoice);
}
export async function getInvoice(admin, invoiceId, signal) {
  if (!id(invoiceId)) throw invalid();
  return validateInvoice(await apiRequest(`/${admin ? 'admin' : 'client'}/invoices/${invoiceId}`, { signal }));
}
export async function issueInvoice(body, operationKey) {
  return validateInvoice(await apiRequest('/admin/invoices', {
    method: 'POST', body, headers: { 'Idempotency-Key': operationKey },
  }));
}
export async function exportInvoiceText(admin, invoiceId, signal) {
  if (!id(invoiceId)) throw invalid();
  return apiTextRequest(`/${admin ? 'admin' : 'client'}/invoices/${invoiceId}/export`, { signal });
}
export async function exportInvoicesCsv(filters, signal) {
  return apiTextRequest(`/admin/invoices/export${buildInvoiceQuery(filters, true)}`, { signal });
}
export function invoiceDateKey(value) {
  const parsed = new Date(value);
  if (!Number.isFinite(parsed.getTime())) return '';
  const parts = Object.fromEntries(vietnamDayFormatter.formatToParts(parsed).map(part => [part.type, part.value]));
  return `${parts.year}-${parts.month}-${parts.day}`;
}
export function filterInvoices(rows, { status = 'all', kind = 'all', from = '', to = '', hasRefund = 'all', query = '' } = {}) {
  if (from && to && from > to) return [];
  const search = normalizeSearch(query);
  return rows.filter(row => {
    if (status !== 'all' && row.status !== status) return false;
    const isOrders = row.orderIds.length > 0;
    if (kind === 'Orders' && !isOrders) return false;
    if (kind === 'Session' && (isOrders || row.gamingSessionId == null)) return false;
    const refunded = row.refundAmount > 0 || row.payments.some(p => p.type === 'Refund' && (p.status === 'Pending' || p.status === 'Succeeded'));
    if (hasRefund === 'yes' && !refunded) return false;
    if (hasRefund === 'no' && refunded) return false;
    const day = invoiceDateKey(row.issuedAt);
    if ((from && day < from) || (to && day > to)) return false;
    if (!search) return true;
    const terms = [
      `#${row.id}`, row.id, `KH${row.customerId}`, row.customerName, row.issuedBy,
      ...row.orderIds.flatMap(orderId => [`#GM${orderId}`, orderId]),
      ...(row.gamingSessionId != null ? [`#PC${row.gamingSessionId}`, row.gamingSessionId] : []),
      ...row.lines.flatMap(line => [line.description, line.voucherCode || '']),
    ];
    return normalizeSearch(terms.join(' ')).includes(search);
  });
}
export const invoiceMoney = value => `${new Intl.NumberFormat('vi-VN').format(value)} đ`;
export const invoiceDate = value => `${new Intl.DateTimeFormat('vi-VN', {
  timeZone: 'Asia/Ho_Chi_Minh', year: 'numeric', month: '2-digit', day: '2-digit',
  hour: '2-digit', minute: '2-digit', hourCycle: 'h23',
}).format(new Date(value))} UTC+07:00`;
export const invoiceStatus = value => ({ Pending: 'Còn phải thu', Paid: 'Đã thanh toán', Cancelled: 'Đã hủy' }[value] || value);
export const invoicePaymentStatus = value => ({
  Succeeded: 'Đã xác nhận', Pending: 'Đang chờ xác nhận', Failed: 'Thất bại', Expired: 'Hết hạn',
}[value] || value);

// Giữ riêng mốc ghi nhận, mốc xác nhận và thời điểm do provider cung cấp.
export function invoicePaymentTiming(payment) {
  if (payment.status !== 'Succeeded') return [];
  const format = value => `${new Intl.DateTimeFormat('vi-VN', {
    timeZone: 'Asia/Ho_Chi_Minh', year: 'numeric', month: '2-digit', day: '2-digit',
    hour: '2-digit', minute: '2-digit', second: '2-digit', hourCycle: 'h23',
  }).format(new Date(value))} UTC+07:00`;
  const lines = [
    `${payment.paymentTimeBasis === 'Confirmation' ? 'Ghi nhận theo thời điểm hệ thống xác nhận' : 'Ghi nhận theo thời điểm nguồn'}: ${format(payment.paymentTime)}`,
    `Hệ thống xác nhận: ${format(payment.confirmedAt)}`,
  ];
  if (payment.method === 'ZaloPay') {
    lines.push(payment.providerOccurredAt
      ? `Thời điểm giao dịch từ nhà cung cấp: ${format(payment.providerOccurredAt)}`
      : 'Chưa có thời điểm giao dịch từ nhà cung cấp.');
    if (payment.paymentTimeBasis === 'Confirmation')
      lines.push('Mốc ghi nhận dùng thời điểm hệ thống xác nhận; không khẳng định thời điểm giao dịch thực tế.');
  }
  return lines;
}
