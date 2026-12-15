import assert from 'node:assert/strict';
import { afterEach, beforeEach, test } from 'node:test';
import { clearVerifiedSession, markSessionVerified, storeSession } from '../../shared/auth/api.js';
import {
  addDays,
  buildChartRows,
  buildReportQuery,
  exportRevenueCsv,
  firstDayOfMonth,
  getReconciliationReport,
  getRevenueReport,
  matchesReportRange,
  validateDateRange,
  validateReconciliationReport,
  validateRevenueReport,
} from './reportApi.js';

const original = { fetch: globalThis.fetch, storage: globalThis.localStorage, window: globalThis.window };
const storage = new Map();

const revenueFixture = () => ({
  from: '2026-11-15',
  to: '2026-11-16',
  collectedAmount: 440000,
  refundedAmount: 50000,
  netRevenue: 390000,
  topUpCollectedAmount: 80000,
  discountAmount: 15000,
  sources: [
    { source: 'Food', collectedAmount: 360000, refundedAmount: 50000, netRevenue: 310000 },
    { source: 'Gaming', collectedAmount: 80000, refundedAmount: 0, netRevenue: 80000 },
  ],
  paymentMethods: [
    { method: 'Wallet', collectedAmount: 240000, refundedAmount: 0, netRevenue: 240000 },
    { method: 'Cash', collectedAmount: 100000, refundedAmount: 0, netRevenue: 100000 },
    { method: 'ZaloPay', collectedAmount: 100000, refundedAmount: 50000, netRevenue: 50000 },
  ],
  topUpBreakdown: {
    counterCashCollectedAmount: 50000,
    counterBonusAmount: 5000,
    zaloPayCollectedAmount: 30000,
    totalCollectedAmount: 80000,
  },
  topProducts: [
    { productId: 1, productName: 'Mì trứng', quantity: 3, grossAmount: 180000, discountAmount: 15000, netAmount: 165000 },
  ],
  operations: {
    sessionsStartedCount: 4,
    pendingCashAmount: 25000,
    stockReceiptTotalAmount: 120000,
    stockReceiveUnits: 20,
    stockAdjustNetUnits: -1,
    stockSaleUnits: 6,
    stockReturnUnits: 1,
    occupiedComputersCount: 2,
    totalComputersCount: 10,
  },
  daily: [
    {
      date: '2026-11-15', foodRevenue: 160000, gamingRevenue: 40000, netRevenue: 200000,
      collectedAmount: 200000, refundedAmount: 0, discountAmount: 10000, topUpCollectedAmount: 50000,
    },
    {
      date: '2026-11-16', foodRevenue: 150000, gamingRevenue: 40000, netRevenue: 190000,
      collectedAmount: 240000, refundedAmount: 50000, discountAmount: 5000, topUpCollectedAmount: 30000,
    },
  ],
});

const reconciliationFixture = () => ({
  from: '2026-11-15',
  to: '2026-11-16',
  checkedOrders: 3,
  checkedSessionCharges: 2,
  checkedInvoices: 2,
  issueCount: 0,
  isBalanced: true,
  issues: [],
  transactions: [
    {
      entityType: 'Payment', entityId: 10, orderId: 1, orderDetailId: null, sessionChargeId: null,
      method: 'ZaloPay', type: 'Refund', status: 'Succeeded', amount: 50000,
      paymentTime: '2026-11-16T05:00:00Z', confirmedAt: '2026-11-16T05:00:00Z',
      providerOccurredAt: null, paymentTimeBasis: 'Confirmation',
    },
  ],
  confirmationSummary: { transactionCount: 1, collectedAmount: 0, refundedAmount: 50000 },
});

beforeEach(() => {
  storage.clear();
  clearVerifiedSession();
  globalThis.localStorage = {
    getItem: key => storage.get(key) ?? null,
    setItem: (key, value) => storage.set(key, value),
    removeItem: key => storage.delete(key),
  };
  globalThis.window = { dispatchEvent() {} };
  const session = { accessToken: 'report-test-token', accountType: 'employee' };
  storeSession(session);
  markSessionVerified(session);
});

afterEach(() => {
  clearVerifiedSession();
  globalThis.fetch = original.fetch;
  if (original.storage === undefined) delete globalThis.localStorage; else globalThis.localStorage = original.storage;
  if (original.window === undefined) delete globalThis.window; else globalThis.window = original.window;
});

test('validateDateRange enforces format, calendar validity, order and 366-day limit', () => {
  assert.equal(validateDateRange({ from: '2026-11-01', to: '2026-11-16' }), '');
  assert.equal(validateDateRange({ from: '2026-01-01', to: '2027-01-01' }), '');
  assert.notEqual(validateDateRange({ from: '', to: '2026-11-16' }), '');
  assert.notEqual(validateDateRange({ from: '2026-02-31', to: '2026-03-01' }), '');
  assert.notEqual(validateDateRange({ from: '2026-11-17', to: '2026-11-16' }), '');
  assert.notEqual(validateDateRange({ from: '2025-01-01', to: '2026-11-16' }), '');
  assert.equal(addDays('2026-11-16', -6), '2026-11-10');
  assert.equal(firstDayOfMonth('2026-11-16'), '2026-11-01');
  assert.equal(buildReportQuery({ from: '2026-11-01', to: '2026-11-16' }), '?from=2026-11-01&to=2026-11-16');
  assert.equal(matchesReportRange({ from: '2026-11-15', to: '2026-11-16' }, { from: '2026-11-15', to: '2026-11-16' }), true);
  assert.equal(matchesReportRange({ from: '2026-11-15', to: '2026-11-16' }, { from: '2026-11-16', to: '2026-11-16' }), false);
  assert.equal(matchesReportRange(null, { from: '2026-11-15', to: '2026-11-16' }), false);
});

test('getRevenueReport and getReconciliationReport call authenticated admin endpoints', async () => {
  const calls = [];
  globalThis.fetch = async (url, options) => {
    calls.push({ url, auth: options.headers.get('Authorization') });
    return Response.json(url.includes('/reconciliation') ? reconciliationFixture() : revenueFixture());
  };
  const report = await getRevenueReport({ from: '2026-11-15', to: '2026-11-16' });
  const recon = await getReconciliationReport({ from: '2026-11-15', to: '2026-11-16' });
  assert.equal(report.netRevenue, 390000);
  assert.equal(report.discountAmount, 15000);
  assert.equal(report.topUpBreakdown.counterBonusAmount, 5000);
  assert.equal(recon.isBalanced, true);
  assert.deepEqual(calls, [
    { url: '/api/admin/reports?from=2026-11-15&to=2026-11-16', auth: 'Bearer report-test-token' },
    { url: '/api/admin/reports/reconciliation?from=2026-11-15&to=2026-11-16', auth: 'Bearer report-test-token' },
  ]);
});

test('validateRevenueReport allows negative net revenue from refunds and rejects inconsistent totals', () => {
  const negative = {
    ...revenueFixture(),
    collectedAmount: 0,
    refundedAmount: 50000,
    netRevenue: -50000,
    sources: [
      { source: 'Food', collectedAmount: 0, refundedAmount: 50000, netRevenue: -50000 },
      { source: 'Gaming', collectedAmount: 0, refundedAmount: 0, netRevenue: 0 },
    ],
    paymentMethods: [
      { method: 'Wallet', collectedAmount: 0, refundedAmount: 0, netRevenue: 0 },
      { method: 'Cash', collectedAmount: 0, refundedAmount: 0, netRevenue: 0 },
      { method: 'ZaloPay', collectedAmount: 0, refundedAmount: 50000, netRevenue: -50000 },
    ],
    daily: [
      {
        date: '2026-11-15', foodRevenue: 0, gamingRevenue: 0, netRevenue: 0,
        collectedAmount: 0, refundedAmount: 0, discountAmount: 0, topUpCollectedAmount: 0,
      },
      {
        date: '2026-11-16', foodRevenue: -50000, gamingRevenue: 0, netRevenue: -50000,
        collectedAmount: 0, refundedAmount: 50000, discountAmount: 0, topUpCollectedAmount: 0,
      },
    ],
  };
  assert.equal(validateRevenueReport(negative).netRevenue, -50000);

  assert.throws(() => validateRevenueReport({ ...revenueFixture(), netRevenue: 999999 }));
  assert.throws(() => validateRevenueReport({
    ...revenueFixture(),
    topUpBreakdown: { ...revenueFixture().topUpBreakdown, totalCollectedAmount: 85000 },
  }));
  assert.throws(() => validateRevenueReport({ ...revenueFixture(), collectedAmount: Number.MAX_SAFE_INTEGER + 1 }));
  assert.throws(() => validateReconciliationReport({ ...reconciliationFixture(), isBalanced: false }));
});

test('API errors (403/409/503) propagate without falling back to demo data', async () => {
  globalThis.fetch = async () => new Response(
    JSON.stringify({ detail: 'Chưa đủ căn cứ tính doanh thu. Hãy xem đối soát: PaymentTimeInvalid' }),
    { status: 409, headers: { 'Content-Type': 'application/problem+json' } },
  );
  await assert.rejects(
    getRevenueReport({ from: '2026-11-16', to: '2026-11-16' }),
    error => error.status === 409 && error.message.includes('PaymentTimeInvalid'),
  );

  globalThis.fetch = async () => new Response('', { status: 403 });
  await assert.rejects(exportRevenueCsv({ from: '2026-11-16', to: '2026-11-16' }), { status: 403 });
});

test('exportRevenueCsv fetches CSV directly from authenticated API route', async () => {
  const calls = [];
  globalThis.fetch = async (url, options) => {
    calls.push({ url, auth: options.headers.get('Authorization') });
    return new Response('\uFEFFNgày,Tiền máy,Đơn món sau hoàn\r\n2026-11-16,40000,150000\r\n', {
      status: 200,
      headers: { 'content-type': 'text/csv; charset=utf-8' },
    });
  };
  const csv = await exportRevenueCsv({ from: '2026-11-15', to: '2026-11-16' });
  assert.ok(csv.includes('2026-11-16,40000,150000'));
  assert.deepEqual(calls, [
    { url: '/api/admin/reports/export?from=2026-11-15&to=2026-11-16', auth: 'Bearer report-test-token' },
  ]);
});

test('buildChartRows keeps chart and daily table strictly bound to API daily figures', () => {
  const rows = buildChartRows(revenueFixture().daily);
  assert.equal(rows.length, 2);
  assert.deepEqual(rows[1], {
    id: '2026-11-16',
    day: '2026-11-16',
    name: '16/11',
    gaming: 40000,
    food: 150000,
    total: 190000,
    collected: 240000,
    discount: 5000,
    refunded: 50000,
    topUp: 30000,
  });
});
