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

const LEGACY_UTC_RANGE = /(\d{4})-(\d{2})-(\d{2}) (\d{2}):(\d{2})\s*[–-]\s*(\d{4})-(\d{2})-(\d{2}) (\d{2}):(\d{2})\s*UTC\b/;
const VIETNAM_RANGE = /(\d{2})\/(\d{2})\/(\d{4}) (\d{2}):(\d{2})\s*[–-]\s*(\d{2})\/(\d{2})\/(\d{4}) (\d{2}):(\d{2})\s*UTC\+07:00\b/;

function parseSessionRangeMs(description) {
  if (typeof description !== 'string') return null;
  const vn = VIETNAM_RANGE.exec(description);
  if (vn) {
    const start = Date.parse(`${vn[3]}-${vn[2]}-${vn[1]}T${vn[4]}:${vn[5]}:00+07:00`);
    const end = Date.parse(`${vn[8]}-${vn[7]}-${vn[6]}T${vn[9]}:${vn[10]}:00+07:00`);
    if (Number.isFinite(start) && Number.isFinite(end)) return { start, end };
  }
  const utc = LEGACY_UTC_RANGE.exec(description);
  if (utc) {
    const start = Date.parse(`${utc[1]}-${utc[2]}-${utc[3]}T${utc[4]}:${utc[5]}:00Z`);
    const end = Date.parse(`${utc[6]}-${utc[7]}-${utc[8]}T${utc[9]}:${utc[10]}:00Z`);
    if (Number.isFinite(start) && Number.isFinite(end)) return { start, end };
  }
  return null;
}

function formatVnRange(startMs, endMs) {
  const parts = ms => Object.fromEntries(new Intl.DateTimeFormat('en-GB', {
    timeZone: 'Asia/Ho_Chi_Minh', year: 'numeric', month: '2-digit', day: '2-digit',
    hour: '2-digit', minute: '2-digit', hourCycle: 'h23',
  }).formatToParts(new Date(ms)).map(part => [part.type, part.value]));
  const s = parts(startMs);
  const e = parts(endMs);
  const sDate = `${s.day}/${s.month}/${s.year}`;
  const eDate = `${e.day}/${e.month}/${e.year}`;
  return sDate === eDate
    ? `${s.hour}:${s.minute} – ${e.hour}:${e.minute} ${sDate} UTC+07:00`
    : `${sDate} ${s.hour}:${s.minute} – ${eDate} ${e.hour}:${e.minute} UTC+07:00`;
}

export function normalizeSessionLineDescription(description) {
  if (typeof description !== 'string' || !LEGACY_UTC_RANGE.test(description)) return description;
  const range = parseSessionRangeMs(description);
  if (!range) return description;
  return description.replace(LEGACY_UTC_RANGE, formatVnRange(range.start, range.end));
}

function isGamingLine(line) {
  return line?.itemType === 'Gaming' || line?.sessionChargeId != null;
}

// Gộp các đợt quyết toán tiền giờ định kỳ thành 1 dòng tổng hợp gọn khi xem/in, vẫn giữ chi tiết để đối soát.
export function buildInvoiceDisplayLines(invoice) {
  const lines = invoice?.lines ?? [];
  const gamingLines = lines.filter(isGamingLine);
  if (gamingLines.length <= 1) {
    return {
      rows: lines.map(line => ({
        key: String(line.id),
        description: isGamingLine(line) ? normalizeSessionLineDescription(line.description) : line.description,
        detail: null,
        voucherCode: line.voucherCode || null,
        quantity: line.quantity,
        unitPrice: line.unitPrice,
        discountAmount: line.discountAmount,
        amount: line.amount,
        cancelledAmount: line.cancelledAmount,
      })),
      sessionDetails: [],
    };
  }

  let minStart = null;
  let maxEnd = null;
  for (const line of gamingLines) {
    const parsed = parseSessionRangeMs(line.description);
    if (parsed) {
      if (minStart === null || parsed.start < minStart) minStart = parsed.start;
      if (maxEnd === null || parsed.end > maxEnd) maxEnd = parsed.end;
    }
  }
  const rangePrefix = minStart !== null && maxEnd !== null ? `${formatVnRange(minStart, maxEnd)} · ` : '';
  const sum = key => gamingLines.reduce((total, row) => total + row[key], 0);
  const summaryRow = {
    key: `session-${invoice.gamingSessionId ?? invoice.id}`,
    description: invoice.gamingSessionId != null ? `Tiền giờ phiên #${invoice.gamingSessionId}` : 'Tiền giờ phiên chơi',
    detail: `${rangePrefix}Gộp ${gamingLines.length} đợt quyết toán định kỳ`,
    voucherCode: null,
    quantity: 1,
    unitPrice: sum('subtotal'),
    discountAmount: sum('discountAmount'),
    amount: sum('amount'),
    cancelledAmount: sum('cancelledAmount'),
  };

  const rows = [];
  let inserted = false;
  for (const line of lines) {
    if (isGamingLine(line)) {
      if (!inserted) {
        rows.push(summaryRow);
        inserted = true;
      }
      continue;
    }
    rows.push({
      key: String(line.id),
      description: line.description,
      detail: null,
      voucherCode: line.voucherCode || null,
      quantity: line.quantity,
      unitPrice: line.unitPrice,
      discountAmount: line.discountAmount,
      amount: line.amount,
      cancelledAmount: line.cancelledAmount,
    });
  }

  return {
    rows,
    sessionDetails: gamingLines.map(line => ({
      ...line,
      description: normalizeSessionLineDescription(line.description),
    })),
  };
}

export function buildInvoiceDisplayPayments(invoice) {
  const payments = invoice?.payments ?? [];
  const isSessionOnly = (invoice?.orderIds?.length ?? 0) === 0 && invoice?.gamingSessionId != null;
  const isPeriodicWallet = p => p.type === 'Payment' && p.method === 'Wallet' && p.status === 'Succeeded';
  const periodicWallet = isSessionOnly ? payments.filter(isPeriodicWallet) : [];
  if (periodicWallet.length <= 1) {
    return {
      rows: payments.map(payment => ({
        key: String(payment.id),
        summary: `#${payment.id} · ${payment.type === 'Refund' ? 'Hoàn' : 'Thu'} ${payment.method} · ${invoiceMoney(payment.amount)} · ${invoicePaymentStatus(payment.status)}`,
        timingLines: invoicePaymentTiming(payment),
      })),
      sessionPaymentDetails: [],
    };
  }

  const formatTime = value => `${new Intl.DateTimeFormat('vi-VN', {
    timeZone: 'Asia/Ho_Chi_Minh', year: 'numeric', month: '2-digit', day: '2-digit',
    hour: '2-digit', minute: '2-digit', second: '2-digit', hourCycle: 'h23',
  }).format(new Date(value))} UTC+07:00`;
  const sortedTimes = periodicWallet
    .map(p => p.paymentTime)
    .filter(Boolean)
    .sort((a, b) => Date.parse(a) - Date.parse(b));
  const totalWallet = periodicWallet.reduce((sum, p) => sum + p.amount, 0);
  const rows = [{
    key: `session-wallet-${invoice.gamingSessionId}`,
    summary: `Thu Wallet · Gộp ${periodicWallet.length} đợt quyết toán ví · ${invoiceMoney(totalWallet)} · Đã xác nhận`,
    timingLines: sortedTimes.length > 0 ? [`Từ ${formatTime(sortedTimes[0])} đến ${formatTime(sortedTimes[sortedTimes.length - 1])}`] : [],
  }];
  for (const payment of payments) {
    if (isPeriodicWallet(payment)) continue;
    rows.push({
      key: String(payment.id),
      summary: `#${payment.id} · ${payment.type === 'Refund' ? 'Hoàn' : 'Thu'} ${payment.method} · ${invoiceMoney(payment.amount)} · ${invoicePaymentStatus(payment.status)}`,
      timingLines: invoicePaymentTiming(payment),
    });
  }
  return {
    rows,
    sessionPaymentDetails: periodicWallet,
  };
}
