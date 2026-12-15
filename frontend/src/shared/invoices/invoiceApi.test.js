import assert from 'node:assert/strict';
import { afterEach, beforeEach, test } from 'node:test';
import { clearVerifiedSession, markSessionVerified, storeSession } from '../auth/api.js';
import * as invoiceApi from './invoiceApi.js';
import { getInvoice, issueInvoice, listInvoices, validateInvoice } from './invoiceApi.js';

const original = { fetch: globalThis.fetch, storage: globalThis.localStorage, window: globalThis.window };
const storage = new Map();
const fixture = () => ({ id: 1, customerId: 7, customerName: 'Invoice customer', orderIds: [12], gamingSessionId: null,
  actorType: 'Staff', employeeId: 3, issuedBy: 'Cashier', issuedAt: '2026-11-15T12:00:00Z', subtotal: 100000, discount: 10000,
  grossAmount: 90000, cancelledAmount: 0, refundAmount: 0, paidAmount: 90000, amountDue: 0, overpaidAmount: 0, status: 'Paid',
  lines: [{ id: 1, description: 'Snapshot food', quantity: 1, unitPrice: 100000, subtotal: 100000, discountAmount: 10000, amount: 90000, cancelledAmount: 0 }], payments: [] });
beforeEach(() => {
  storage.clear(); clearVerifiedSession();
  globalThis.localStorage = { getItem: key => storage.get(key) ?? null, setItem: (key, value) => storage.set(key, value), removeItem: key => storage.delete(key) };
  globalThis.window = { dispatchEvent() {} };
  const session = { accessToken: 'invoice-test-token', accountType: 'employee' };
  storeSession(session); markSessionVerified(session);
});
afterEach(() => {
  clearVerifiedSession(); globalThis.fetch = original.fetch;
  if (original.storage === undefined) delete globalThis.localStorage; else globalThis.localStorage = original.storage;
  if (original.window === undefined) delete globalThis.window; else globalThis.window = original.window;
});
test('admin/client routes use authenticated API once without accepting customerId', async () => {
  const calls = [];
  globalThis.fetch = async (url, options) => { calls.push({ url, options }); return Response.json([fixture()]); };
  await listInvoices(true); await listInvoices(false);
  assert.deepEqual(calls.map(call => call.url), ['/api/admin/invoices', '/api/client/invoices']);
  assert.equal(calls[0].options.headers.get('Authorization'), 'Bearer invoice-test-token');
  assert.ok(calls.every(call => !call.url.includes('customerId')));
});
test('lost response retry preserves issuance key and source payload', async () => {
  const calls = []; let fail = true;
  globalThis.fetch = async (url, options) => {
    calls.push({ url, key: options.headers.get('Idempotency-Key'), body: options.body });
    if (fail) { fail = false; throw new TypeError('Lost response'); }
    return Response.json(fixture());
  };
  const body = { kind: 'Orders', orderIds: [12], gamingSessionId: null };
  await assert.rejects(issueInvoice(body, 'stable-key'), { status: 0 });
  assert.equal((await issueInvoice(body, 'stable-key')).id, 1);
  assert.deepEqual(calls[0], calls[1]);
  assert.equal(calls[0].url, '/api/admin/invoices');
});
test('API error never falls back to demo invoices', async () => {
  globalThis.fetch = async () => new Response(JSON.stringify({ detail: 'Unavailable' }), { status: 503, headers: { 'Content-Type': 'application/problem+json' } });
  await assert.rejects(listInvoices(false), { status: 503 });
});
test('empty SQL list stays empty and detail retains server snapshot', async () => {
  globalThis.fetch = async () => Response.json([]); assert.deepEqual(await listInvoices(false), []);
  globalThis.fetch = async () => Response.json(fixture());
  const row = await getInvoice(false, 1); assert.equal(row.lines[0].description, 'Snapshot food'); assert.equal(row.lines[0].unitPrice, 100000);
});
test('reject unsafe money or malformed payment instead of rounding/NaN', () => {
  assert.throws(() => validateInvoice({ ...fixture(), paidAmount: Number.MAX_SAFE_INTEGER + 1 }));
  assert.throws(() => validateInvoice({ ...fixture(), payments: [{}] }));
  assert.throws(() => validateInvoice({ ...fixture(), grossAmount: 99999 }));
});

const confirmationRefund = () => ({ id: 2, type: 'Refund', method: 'ZaloPay', status: 'Succeeded', amount: 20000,
  walletTransactionId: null, paidAt: '2026-11-16T17:03:00Z', paymentTime: '2026-11-16T17:03:00Z',
  confirmedAt: '2026-11-16T17:03:00Z', providerOccurredAt: null, paymentTimeBasis: 'Confirmation' });

test('confirmation refund preserves nullable provider metadata', async () => {
  const refund = confirmationRefund();
  globalThis.fetch = async () => Response.json({ ...fixture(), payments: [refund] });
  assert.deepEqual((await getInvoice(true, 1)).payments[0], refund);
});
test('reject invalid or inconsistent successful payment timestamps', () => {
  for (const change of [{ paymentTime: null }, { confirmedAt: null }, { confirmedAt: 'invalid' },
    { providerOccurredAt: 'invalid' }, { paymentTimeBasis: 'Unknown' },
    { confirmedAt: '2026-11-16T17:04:00Z' }]) {
    assert.throws(() => validateInvoice({ ...fixture(), payments: [{ ...confirmationRefund(), ...change }] }), undefined, JSON.stringify(change));
  }
});
test('confirmation label uses Vietnam time and never claims provider time', () => {
  assert.equal(typeof invoiceApi.invoicePaymentTiming, 'function');
  const lines = invoiceApi.invoicePaymentTiming(confirmationRefund()).join(' ');
  assert.ok(lines.includes('Ghi nhận theo thời điểm hệ thống xác nhận'));
  assert.ok(lines.includes('17/11/2026') && lines.includes('00:03:00') && lines.includes('UTC+07:00'));
  assert.ok(lines.includes('Chưa có thời điểm giao dịch từ nhà cung cấp'));
  const later = invoiceApi.invoicePaymentTiming({ ...confirmationRefund(), providerOccurredAt: '2026-11-16T17:00:00Z' }).join(' ');
  assert.ok(later.includes('Ghi nhận theo thời điểm hệ thống xác nhận'));
  assert.ok(!later.includes('Chưa có thời điểm giao dịch từ nhà cung cấp'));
  assert.deepEqual(invoiceApi.invoicePaymentTiming({ ...confirmationRefund(), status: 'Pending', paymentTime: null, confirmedAt: null, paymentTimeBasis: null }), []);
});

test('filterInvoices matches diacritic-insensitive query, voucher code, kind, refund and Vietnam date range', () => {
  const foodPaid = { ...fixture(), id: 10, customerName: 'Nguyễn Văn Đức', issuedAt: '2026-11-16T17:30:00Z',
    lines: [{ ...fixture().lines[0], description: 'Mì xào bò đặc biệt', voucherCode: 'SALE10' }] }; // 17/11/2026 00:30 UTC+07:00
  const sessionPaid = { ...fixture(), id: 11, orderIds: [], gamingSessionId: 5, issuedAt: '2026-11-15T10:00:00Z',
    lines: [{ ...fixture().lines[0], description: 'Phí phiên #5', voucherCode: null }], payments: [confirmationRefund()], refundAmount: 20000 };
  const all = [foodPaid, sessionPaid];
  assert.deepEqual(invoiceApi.filterInvoices(all, { query: 'mi xao bo' }).map(x => x.id), [10]);
  assert.deepEqual(invoiceApi.filterInvoices(all, { query: 'sale10' }).map(x => x.id), [10]);
  assert.deepEqual(invoiceApi.filterInvoices(all, { query: 'nguyen van duc' }).map(x => x.id), [10]);
  assert.deepEqual(invoiceApi.filterInvoices(all, { kind: 'Orders' }).map(x => x.id), [10]);
  assert.deepEqual(invoiceApi.filterInvoices(all, { kind: 'Session' }).map(x => x.id), [11]);
  assert.deepEqual(invoiceApi.filterInvoices(all, { hasRefund: 'yes' }).map(x => x.id), [11]);
  assert.deepEqual(invoiceApi.filterInvoices(all, { from: '2026-11-17', to: '2026-11-17' }).map(x => x.id), [10]);
  assert.deepEqual(invoiceApi.filterInvoices(all, { from: '2026-11-18', to: '2026-11-17' }), []);
  assert.ok(invoiceApi.invoiceDate('2026-11-16T17:30:00Z').includes('17/11/2026') && invoiceApi.invoiceDate('2026-11-16T17:30:00Z').includes('UTC+07:00'));
});

test('export endpoints call authenticated text/csv routes with filters and reject unauthorized', async () => {
  const calls = [];
  globalThis.fetch = async (url, options) => {
    calls.push({ url, auth: options.headers.get('Authorization') });
    return new Response('\uFEFFNEXORA CYBER', { status: 200, headers: { 'content-type': 'text/plain; charset=utf-8' } });
  };
  const txt = await invoiceApi.exportInvoiceText(false, 9);
  const csv = await invoiceApi.exportInvoicesCsv({ status: 'Paid', kind: 'Orders', from: '2026-11-01', to: '2026-11-30', query: 'mi dac biet' });
  assert.ok(txt.includes('NEXORA CYBER'));
  assert.ok(csv.includes('NEXORA CYBER'));
  assert.equal(calls[0].url, '/api/client/invoices/9/export');
  assert.equal(calls[1].url, '/api/admin/invoices/export?status=Paid&kind=Orders&from=2026-11-01&to=2026-11-30&query=mi+dac+biet');
  assert.equal(calls[0].auth, 'Bearer invoice-test-token');
});

test('listInvoices forwards server-side status, hasRefund and query filters', async () => {
  const calls = [];
  globalThis.fetch = async url => { calls.push(url); return Response.json([fixture()]); };
  await listInvoices(true, undefined, { status: 'Pending', hasRefund: 'yes', query: '  snapvoucher  ' });
  await listInvoices(false, undefined, { status: 'Paid', customerId: 99, query: 'mi dac biet' });
  assert.deepEqual(calls, [
    '/api/admin/invoices?status=Pending&hasRefund=true&query=snapvoucher',
    '/api/client/invoices?status=Paid&query=mi+dac+biet',
  ]);
});

test('buildInvoiceDisplayLines and Payments group periodic session charges and convert UTC to UTC+07:00', () => {
  const sessionInvoice = {
    ...fixture(),
    id: 21,
    orderIds: [],
    gamingSessionId: 1,
    subtotal: 75,
    discount: 0,
    grossAmount: 75,
    paidAmount: 75,
    lines: [
      { id: 1, orderDetailId: null, sessionChargeId: 101, itemType: 'Gaming', description: 'Phí phiên #1: 2026-12-11 10:03 – 2026-12-11 10:03 UTC', quantity: 1, unitPrice: 20, subtotal: 20, discountAmount: 0, amount: 20, cancelledAmount: 0, voucherCode: null },
      { id: 2, orderDetailId: null, sessionChargeId: 102, itemType: 'Gaming', description: 'Phí phiên #1: 2026-12-11 10:03 – 2026-12-11 10:04 UTC', quantity: 1, unitPrice: 28, subtotal: 28, discountAmount: 0, amount: 28, cancelledAmount: 0, voucherCode: null },
      { id: 3, orderDetailId: null, sessionChargeId: 103, itemType: 'Gaming', description: 'Phí phiên #1: 2026-12-11 10:04 – 2026-12-11 10:10 UTC', quantity: 1, unitPrice: 27, subtotal: 27, discountAmount: 0, amount: 27, cancelledAmount: 0, voucherCode: null },
    ],
    payments: [
      { id: 501, type: 'Payment', method: 'Wallet', status: 'Succeeded', amount: 20, walletTransactionId: 1, paymentTime: '2026-12-11T10:03:10Z', confirmedAt: '2026-12-11T10:03:10Z', providerOccurredAt: null, paymentTimeBasis: 'Source' },
      { id: 502, type: 'Payment', method: 'Wallet', status: 'Succeeded', amount: 28, walletTransactionId: 2, paymentTime: '2026-12-11T10:03:20Z', confirmedAt: '2026-12-11T10:03:20Z', providerOccurredAt: null, paymentTimeBasis: 'Source' },
      { id: 503, type: 'Payment', method: 'Wallet', status: 'Succeeded', amount: 27, walletTransactionId: 3, paymentTime: '2026-12-11T10:10:00Z', confirmedAt: '2026-12-11T10:10:00Z', providerOccurredAt: null, paymentTimeBasis: 'Source' },
    ],
  };

  const { rows, sessionDetails } = invoiceApi.buildInvoiceDisplayLines(sessionInvoice);
  assert.equal(rows.length, 1);
  assert.equal(rows[0].description, 'Tiền giờ phiên #1');
  assert.equal(rows[0].amount, 75);
  assert.equal(rows[0].unitPrice, 75);
  assert.equal(rows[0].quantity, 1);
  assert.ok(rows[0].detail.includes('17:03 – 17:10 11/12/2026 UTC+07:00'));
  assert.ok(rows[0].detail.includes('Gộp 3 đợt quyết toán định kỳ'));
  assert.equal(sessionDetails.length, 3);
  assert.ok(sessionDetails[0].description.includes('UTC+07:00') && !sessionDetails[0].description.includes('10:03'));

  const { rows: paymentRows, sessionPaymentDetails } = invoiceApi.buildInvoiceDisplayPayments(sessionInvoice);
  assert.equal(paymentRows.length, 1);
  assert.ok(paymentRows[0].summary.includes('Gộp 3 đợt quyết toán ví'));
  assert.ok(paymentRows[0].summary.includes('75 đ'));
  assert.equal(sessionPaymentDetails.length, 3);

  // Order invoices keep individual lines and payments intact
  const foodInvoice = { ...fixture(), payments: [confirmationRefund(), { ...confirmationRefund(), id: 92 }] };
  const foodLines = invoiceApi.buildInvoiceDisplayLines(foodInvoice);
  assert.equal(foodLines.rows.length, 1);
  assert.equal(foodLines.sessionDetails.length, 0);
  const foodPayments = invoiceApi.buildInvoiceDisplayPayments(foodInvoice);
  assert.equal(foodPayments.rows.length, 2);
  assert.equal(foodPayments.sessionPaymentDetails.length, 0);
});
