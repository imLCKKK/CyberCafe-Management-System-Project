import { ApiError, apiRequest } from '../../shared/apiClient.js';
import { apiRequest as authenticatedRequest } from '../../shared/auth/api.js';

const DATE_PATTERN = /^\d{4}-\d{2}-\d{2}$/;
const MAX_RANGE_DAYS = 366;

const vietnamDayFormatter = new Intl.DateTimeFormat('en-CA', {
  timeZone: 'Asia/Ho_Chi_Minh',
  year: 'numeric',
  month: '2-digit',
  day: '2-digit',
});

const vietnamDateTimeFormatter = new Intl.DateTimeFormat('vi-VN', {
  timeZone: 'Asia/Ho_Chi_Minh',
  year: 'numeric',
  month: '2-digit',
  day: '2-digit',
  hour: '2-digit',
  minute: '2-digit',
  second: '2-digit',
  hourCycle: 'h23',
});

const safeInt = value => Number.isSafeInteger(value);
const nonNegativeInt = value => Number.isSafeInteger(value) && value >= 0;
const positiveInt = value => Number.isSafeInteger(value) && value > 0;
const validDateKey = value => {
  if (typeof value !== 'string' || !DATE_PATTERN.test(value)) return false;
  const [year, month, day] = value.split('-').map(Number);
  const parsed = new Date(Date.UTC(year, month - 1, day));
  return parsed.getUTCFullYear() === year
    && parsed.getUTCMonth() === month - 1
    && parsed.getUTCDate() === day;
};
const validTimestamp = value => typeof value === 'string' && Number.isFinite(Date.parse(value));
const invalidReport = () => new ApiError('Dữ liệu báo cáo doanh thu từ máy chủ không hợp lệ. Vui lòng tải lại.', 200);
const invalidReconciliation = () => new ApiError('Dữ liệu đối soát báo cáo từ máy chủ không hợp lệ. Vui lòng tải lại.', 200);

export function vietnamToday() {
  const parts = Object.fromEntries(
    vietnamDayFormatter.formatToParts(new Date()).map(part => [part.type, part.value]),
  );
  return `${parts.year}-${parts.month}-${parts.day}`;
}

export function addDays(day, delta) {
  if (!validDateKey(day) || !Number.isInteger(delta)) return day;
  const [year, month, date] = day.split('-').map(Number);
  const next = new Date(Date.UTC(year, month - 1, date + delta));
  return next.toISOString().slice(0, 10);
}

export function firstDayOfMonth(day) {
  return validDateKey(day) ? `${day.slice(0, 8)}01` : day;
}

export function shortDayLabel(day) {
  return validDateKey(day) ? `${day.slice(8, 10)}/${day.slice(5, 7)}` : String(day ?? '');
}

export function validateDateRange({ from, to } = {}) {
  if (!from || !to) return 'Vui lòng chọn đầy đủ ngày bắt đầu và ngày kết thúc.';
  if (!validDateKey(from) || !validDateKey(to)) return 'Ngày báo cáo phải đúng định dạng YYYY-MM-DD và tồn tại trên lịch.';
  if (from > to) return 'Ngày bắt đầu không được sau ngày kết thúc.';
  const [fy, fm, fd] = from.split('-').map(Number);
  const [ty, tm, td] = to.split('-').map(Number);
  const totalDays = Math.round((Date.UTC(ty, tm - 1, td) - Date.UTC(fy, fm - 1, fd)) / 86400000) + 1;
  if (totalDays > MAX_RANGE_DAYS) return `Khoảng ngày báo cáo không được vượt quá ${MAX_RANGE_DAYS} ngày.`;
  return '';
}

export function buildReportQuery({ from, to } = {}) {
  const params = new URLSearchParams();
  if (from) params.set('from', from);
  if (to) params.set('to', to);
  const encoded = params.toString();
  return encoded ? `?${encoded}` : '';
}

export function matchesReportRange(payload, range) {
  return Boolean(payload && range && payload.from === range.from && payload.to === range.to);
}

export function validateRevenueReport(data) {
  if (!data || typeof data !== 'object') throw invalidReport();
  if (!validDateKey(data.from) || !validDateKey(data.to) || data.from > data.to) throw invalidReport();
  if (!nonNegativeInt(data.collectedAmount) || !nonNegativeInt(data.refundedAmount)
    || !safeInt(data.netRevenue) || !nonNegativeInt(data.topUpCollectedAmount)
    || !nonNegativeInt(data.discountAmount)) throw invalidReport();
  if (data.netRevenue !== data.collectedAmount - data.refundedAmount) throw invalidReport();
  if (!Array.isArray(data.sources) || !Array.isArray(data.daily)
    || !Array.isArray(data.paymentMethods) || !Array.isArray(data.topProducts)) throw invalidReport();

  for (const source of data.sources) {
    if (!source || !['Food', 'Gaming'].includes(source.source)
      || !nonNegativeInt(source.collectedAmount) || !nonNegativeInt(source.refundedAmount)
      || !safeInt(source.netRevenue)
      || source.netRevenue !== source.collectedAmount - source.refundedAmount) throw invalidReport();
  }

  for (const method of data.paymentMethods) {
    if (!method || !['Wallet', 'Cash', 'ZaloPay'].includes(method.method)
      || !nonNegativeInt(method.collectedAmount) || !nonNegativeInt(method.refundedAmount)
      || !safeInt(method.netRevenue)
      || method.netRevenue !== method.collectedAmount - method.refundedAmount) throw invalidReport();
  }

  const topUp = data.topUpBreakdown;
  if (!topUp || !nonNegativeInt(topUp.counterCashCollectedAmount)
    || !nonNegativeInt(topUp.counterBonusAmount)
    || !nonNegativeInt(topUp.zaloPayCollectedAmount)
    || !nonNegativeInt(topUp.totalCollectedAmount)
    || topUp.totalCollectedAmount !== topUp.counterCashCollectedAmount + topUp.zaloPayCollectedAmount
    || topUp.totalCollectedAmount !== data.topUpCollectedAmount) throw invalidReport();

  for (const item of data.topProducts) {
    if (!item || !positiveInt(item.productId) || typeof item.productName !== 'string'
      || !positiveInt(item.quantity) || !nonNegativeInt(item.grossAmount)
      || !nonNegativeInt(item.discountAmount) || !nonNegativeInt(item.netAmount)
      || item.netAmount !== item.grossAmount - item.discountAmount) throw invalidReport();
  }

  const op = data.operations;
  if (!op || !nonNegativeInt(op.sessionsStartedCount) || !nonNegativeInt(op.pendingCashAmount)
    || !nonNegativeInt(op.stockReceiptTotalAmount) || !nonNegativeInt(op.stockReceiveUnits)
    || !safeInt(op.stockAdjustNetUnits) || !nonNegativeInt(op.stockSaleUnits)
    || !nonNegativeInt(op.stockReturnUnits) || !nonNegativeInt(op.occupiedComputersCount)
    || !nonNegativeInt(op.totalComputersCount)
    || op.occupiedComputersCount > op.totalComputersCount) throw invalidReport();

  for (const day of data.daily) {
    if (!day || !validDateKey(day.date) || !safeInt(day.foodRevenue) || !safeInt(day.gamingRevenue)
      || !safeInt(day.netRevenue) || day.netRevenue !== day.foodRevenue + day.gamingRevenue
      || !nonNegativeInt(day.collectedAmount) || !nonNegativeInt(day.refundedAmount)
      || !nonNegativeInt(day.discountAmount) || !nonNegativeInt(day.topUpCollectedAmount)
      || day.netRevenue !== day.collectedAmount - day.refundedAmount) throw invalidReport();
  }

  return data;
}

export function validateReconciliationReport(data) {
  if (!data || typeof data !== 'object') throw invalidReconciliation();
  if (!validDateKey(data.from) || !validDateKey(data.to) || data.from > data.to) throw invalidReconciliation();
  if (!nonNegativeInt(data.checkedOrders) || !nonNegativeInt(data.checkedSessionCharges)
    || !nonNegativeInt(data.checkedInvoices) || !nonNegativeInt(data.issueCount)
    || typeof data.isBalanced !== 'boolean'
    || !Array.isArray(data.issues) || !Array.isArray(data.transactions)
    || data.issueCount !== data.issues.length || data.isBalanced !== (data.issues.length === 0)) {
    throw invalidReconciliation();
  }
  const summary = data.confirmationSummary;
  if (!summary || !nonNegativeInt(summary.transactionCount)
    || !nonNegativeInt(summary.collectedAmount) || !nonNegativeInt(summary.refundedAmount)) {
    throw invalidReconciliation();
  }
  for (const issue of data.issues) {
    if (!issue || typeof issue.code !== 'string' || typeof issue.message !== 'string'
      || !Array.isArray(issue.references)) throw invalidReconciliation();
  }
  for (const tx of data.transactions) {
    if (!tx || typeof tx.entityType !== 'string' || !positiveInt(tx.entityId)
      || typeof tx.method !== 'string' || typeof tx.type !== 'string' || typeof tx.status !== 'string'
      || !nonNegativeInt(tx.amount)
      || (tx.paymentTime != null && !validTimestamp(tx.paymentTime))
      || (tx.confirmedAt != null && !validTimestamp(tx.confirmedAt))
      || (tx.providerOccurredAt != null && !validTimestamp(tx.providerOccurredAt))) {
      throw invalidReconciliation();
    }
  }
  return data;
}

export async function getRevenueReport(range, signal) {
  const data = await apiRequest(`/admin/reports${buildReportQuery(range)}`, { signal });
  return validateRevenueReport(data);
}

export async function getReconciliationReport(range, signal) {
  const data = await apiRequest(`/admin/reports/reconciliation${buildReportQuery(range)}`, { signal });
  return validateReconciliationReport(data);
}

export async function exportRevenueCsv(range, signal) {
  try {
    const result = await authenticatedRequest(`/admin/reports/export${buildReportQuery(range)}`, {
      method: 'GET',
      signal,
    });
    if (typeof result !== 'string') throw new ApiError('Dữ liệu xuất báo cáo từ máy chủ không hợp lệ.', 200);
    return result;
  } catch (error) {
    if (error.name === 'AbortError' || error instanceof ApiError || error.code === 'AUTH_SESSION_UNVERIFIED') throw error;
    let details = error.body;
    if (typeof details === 'string') {
      try { details = JSON.parse(details); } catch { details = null; }
    }
    const status = error.status ?? 0;
    const message = status === 401 ? 'Phiên đăng nhập đã hết hạn. Vui lòng đăng nhập lại.'
      : status === 403 ? 'Bạn không có quyền xuất báo cáo doanh thu.'
        : status >= 500 ? 'Máy chủ đang gặp lỗi. Vui lòng thử lại sau.'
          : status === 0 ? 'Không thể kết nối máy chủ. Vui lòng thử lại.'
            : details?.detail || details?.message || details?.title || 'Không thể xuất báo cáo CSV. Vui lòng thử lại.';
    throw new ApiError(message, status, details?.code);
  }
}

export function buildChartRows(daily = []) {
  return daily.map(row => ({
    id: row.date,
    day: row.date,
    name: shortDayLabel(row.date),
    gaming: row.gamingRevenue,
    food: row.foodRevenue,
    total: row.netRevenue,
    collected: row.collectedAmount,
    discount: row.discountAmount,
    refunded: row.refundedAmount,
    topUp: row.topUpCollectedAmount,
  }));
}

export const formatReportMoney = value => `${new Intl.NumberFormat('vi-VN').format(value ?? 0)} đ`;

export function formatVietnamDateTime(value) {
  if (!value || !validTimestamp(value)) return '—';
  return `${vietnamDateTimeFormatter.format(new Date(value))} UTC+07:00`;
}

export const sourceLabel = source => ({
  Gaming: 'Tiền giờ máy',
  Food: 'Đơn món ăn / đồ uống',
}[source] || source);

export const methodLabel = method => ({
  Wallet: 'Ví điện tử',
  Cash: 'Tiền mặt',
  ZaloPay: 'ZaloPay',
}[method] || method);

export const transactionTypeLabel = type => ({
  Payment: 'Thu',
  Refund: 'Hoàn tiền',
}[type] || type);

export const paymentStatusLabel = status => ({
  Succeeded: 'Đã xác nhận',
  Pending: 'Đang chờ',
  Failed: 'Thất bại',
  Expired: 'Hết hạn',
}[status] || status);

export const timeBasisLabel = basis => ({
  Source: 'Thời điểm nguồn',
  Confirmation: 'Thời điểm hệ thống xác nhận',
}[basis] || '—');
