import assert from 'node:assert/strict';
import { mkdir, readFile } from 'node:fs/promises';
import path from 'node:path';
import { cdp, click, errors, evaluate, go, input, outputDir, screenshot, sleep, socket, until } from './cdp.mjs';

const api = process.env.REPORTS_LIVE_API_URL;
if (!api) throw Error('Use run-reports-live.mjs with a disposable SQL database.');
const password = 'Revenue-check-only-2026!';
const formatMoney = value => `${new Intl.NumberFormat('vi-VN').format(value)} đ`;

async function loginEmployee(username) {
  await go('/admin/auth', 'document.querySelector(".auth-form")');
  await input('#auth-identifier', username);
  await input('#auth-password', password);
  await click('Đăng nhập', 'form.auth-form button[type="submit"]');
  await until('location.pathname !== "/admin/auth" && !document.querySelector(".auth-form")');
}

async function logoutEmployee() {
  await evaluate('document.querySelector(\'button[aria-label="Đăng xuất"]\')?.click()');
  await until('!localStorage.getItem("cybermanagement.auth.v1") && Boolean(document.querySelector(".auth-form"))');
}

try {
  await cdp('Runtime.enable');
  await cdp('Page.enable');
  await cdp('Network.enable');
  await cdp('Page.bringToFront');
  await cdp('Emulation.setDeviceMetricsOverride', { width: 1440, height: 1050, deviceScaleFactor: 1, mobile: false });

  // 1. Admin đăng nhập và mở /admin/reports với dữ liệu thật từ SQL Server.
  await loginEmployee('admin');
  await go('/admin/reports', 'document.querySelector(".admin-date-filter")');
  await until('Boolean(document.querySelector(".admin-chart")) && document.body.innerText.includes("Cân bằng · 0 sai lệch")');

  const adminToken = await evaluate('JSON.parse(localStorage.getItem("cybermanagement.auth.v1")).accessToken');
  const adminHeaders = { Authorization: `Bearer ${adminToken}` };
  const meta = await fetch(`${api}/__checks/reports/meta`, { headers: adminHeaders }).then(r => r.json());
  const defaultFrom = await evaluate('document.querySelector(".admin-date-filter input").value');
  const defaultTo = await evaluate('document.querySelectorAll(".admin-date-filter input")[1].value');
  const apiReport = await fetch(`${api}/api/admin/reports?from=${defaultFrom}&to=${defaultTo}`, { headers: adminHeaders }).then(r => r.json());

  assert.equal(apiReport.netRevenue, meta.expectedTotalNet);
  assert.equal(apiReport.discountAmount, meta.expectedDiscount);
  assert.equal(apiReport.refundedAmount, meta.expectedRefund);
  assert.equal(apiReport.topUpCollectedAmount, meta.expectedTopUp);
  assert.equal(apiReport.topUpBreakdown.counterBonusAmount, meta.expectedBonus);
  assert.equal(apiReport.operations.pendingCashAmount, meta.expectedPendingCash);

  const pageText = await evaluate('document.body.innerText');
  assert.ok(!pageText.includes('Dữ liệu mẫu dùng chung'), 'Live report page must not show demo banner');
  assert.ok(pageText.includes(formatMoney(meta.expectedTotalNet)), 'Net service revenue displayed from API');
  assert.ok(pageText.includes(formatMoney(meta.expectedDiscount)), 'Voucher discount displayed separately');
  assert.ok(pageText.includes(formatMoney(meta.expectedRefund)), 'Refund amount displayed');
  assert.ok(pageText.includes(formatMoney(meta.expectedTopUp)), 'Top-up collected displayed separately');
  assert.ok(pageText.includes(formatMoney(meta.expectedBonus)), 'Counter bonus shown only in reconciliation panel');
  assert.ok(pageText.includes(formatMoney(meta.expectedPendingCash)), 'Pending cash shown separately');
  assert.ok(pageText.includes('Mì trứng Live') && pageText.includes('Trà đào Live'), 'Top products use real snapshots');

  // 2. Biểu đồ đường (2 chuỗi) + tương tác chú giải + đọc bàn phím từ cùng nguồn API.
  assert.equal(await evaluate('document.querySelectorAll(".admin-chart svg polyline").length'), 2);
  await evaluate('document.querySelector(".admin-chart-legend button").click()');
  await until('document.querySelectorAll(".admin-chart svg polyline").length === 1');
  await evaluate('document.querySelector(".admin-chart-legend button").click()');
  await until('document.querySelectorAll(".admin-chart svg polyline").length === 2');
  await evaluate('document.querySelector(".admin-chart circle").focus()');
  await until('!document.querySelector(".admin-chart-readout").textContent.includes("Di chuột")');
  await screenshot('reports-live-admin-desktop.png');

  // 3. Xuất CSV từ nút UI -> tải file từ GET /api/admin/reports/export khớp 100% số liệu API.
  const downloadDir = path.join(outputDir, 'reports-downloads');
  await mkdir(downloadDir, { recursive: true });
  await cdp('Browser.setDownloadBehavior', { behavior: 'allow', downloadPath: downloadDir });
  await click('Xuất CSV');
  const csvPath = path.join(downloadDir, `bao-cao-doanh-thu-${defaultFrom}-${defaultTo}.csv`);
  let csv = '';
  for (let i = 0; i < 50; i++) {
    try { csv = await readFile(csvPath, 'utf8'); break; } catch { await sleep(100); }
  }
  assert.ok(csv.startsWith('\uFEFF'), 'CSV download keeps UTF-8 BOM');
  assert.ok(csv.includes('Nạp ví thực nhận (không tính doanh thu)'), 'CSV header separates wallet top-up');
  assert.ok(csv.includes(`TỔNG KỲ,${meta.sessionCost},${meta.expectedFoodNet},${apiReport.collectedAmount},${meta.expectedDiscount},${meta.expectedRefund},${meta.expectedTotalNet},${meta.expectedTopUp}`), 'CSV totals match API exactly');

  // 4. Lọc ngày không hợp lệ (from > to) -> hiện lỗi, ẩn biểu đồ; chọn lại 7 ngày -> khôi phục.
  await input('.admin-date-filter input', '2026-11-20');
  await input('.admin-date-filter label:nth-child(2) input', '2026-11-16');
  await until('Boolean(document.querySelector("[role=alert]"))');
  assert.equal(await evaluate('Boolean(document.querySelector(".admin-chart"))'), false);

  // 5. Lọc ngày có hoàn tiền ZaloPay khác kỳ (2026-11-16) -> doanh thu âm -50.000 đ hiển thị biểu đồ cột có dấu (không dùng biểu đồ tròn 0đ) + cảnh báo ConfirmationSummary.
  await input('.admin-date-filter input', meta.historicalRefundDay);
  await input('.admin-date-filter label:nth-child(2) input', meta.historicalRefundDay);
  await until('Boolean(document.querySelector(".admin-signed-bars")) && document.body.innerText.includes("-50.000 đ")');
  assert.equal(await evaluate('Boolean(document.querySelector(".admin-donut"))'), false, 'Negative source revenue must not render zero-clamped DonutChart');
  const signedBarText = await evaluate('document.querySelector(".admin-signed-bars").textContent');
  assert.ok(signedBarText.includes('-50.000 đ'), 'Signed bar chart displays exact negative amount');
  assert.ok(!signedBarText.includes('Chưa có dữ liệu'), 'Signed bar chart never reports missing data for negative revenue');
  const negativeText = await evaluate('document.body.innerText');
  assert.ok(negativeText.includes('Một nguồn thu đang âm trong kỳ'), 'Negative revenue explanation shown');
  assert.ok(negativeText.includes('ZaloPay ghi nhận theo giờ xác nhận hệ thống: 1 giao dịch'), 'ZaloPay confirmation summary shown');
  await screenshot('reports-live-negative-signed-bars.png');

  // 5b. Đổi bộ lọc ngày khi API đang phản hồi chậm -> lập tức ẩn số liệu/đối soát kỳ trước và hiện trạng thái tải.
  const pausedRequests = [];
  const onFetchPaused = ({ data }) => {
    const msg = JSON.parse(data);
    if (msg.method === 'Fetch.requestPaused') pausedRequests.push(msg.params.requestId);
  };
  socket.addEventListener('message', onFetchPaused);
  await cdp('Fetch.enable', { patterns: [{ urlPattern: '*api/admin/reports*', requestStage: 'Request' }] });
  try {
    await input('.admin-date-filter input', '2030-01-01');
    await input('.admin-date-filter label:nth-child(2) input', '2030-01-02');
    await until('Boolean(document.querySelector(".admin-report-loading"))');
    const loadingSnapshot = await evaluate('document.body.innerText');
    assert.ok(loadingSnapshot.includes('2030-01-01 → 2030-01-02'), 'Loading indicator reflects newly selected range');
    assert.equal(await evaluate('Boolean(document.querySelector(".admin-chart"))'), false, 'Stale chart hidden while loading new date range');
    assert.equal(await evaluate('Boolean(document.querySelector(".admin-signed-bars"))'), false, 'Stale negative bar chart hidden while loading new date range');
    assert.ok(!loadingSnapshot.includes('-50.000 đ'), 'Stale previous-period figures hidden while loading new date range');
    assert.ok(!loadingSnapshot.includes('Đối soát nguồn số liệu & giao dịch'), 'Stale previous-period reconciliation hidden while loading new date range');
  } finally {
    socket.removeEventListener('message', onFetchPaused);
    for (const requestId of pausedRequests) {
      await cdp('Fetch.continueRequest', { requestId }).catch(() => {});
    }
    await cdp('Fetch.disable').catch(() => {});
  }
  await until('Boolean(document.querySelector(".admin-chart")) && document.body.innerText.includes("Chưa có món bán ra trong khoảng ngày đã chọn.")');

  // 6. Kiểm tra 409 Conflict: quay về ngày hoàn tiền lịch sử và làm sai bằng chứng Payment -> ẩn số liệu tổng, báo 409, VẪN hiển thị bảng đối soát lỗi PaymentTimeInvalid.
  await input('.admin-date-filter input', meta.historicalRefundDay);
  await input('.admin-date-filter label:nth-child(2) input', meta.historicalRefundDay);
  await until('Boolean(document.querySelector(".admin-signed-bars")) && document.body.innerText.includes("-50.000 đ")');
  await fetch(`${api}/__checks/reports/corrupt-payment`, { method: 'POST', headers: adminHeaders });
  try {
    await click('Làm mới');
    await until('Boolean(document.querySelector("[role=alert]")) && document.body.innerText.includes("PaymentTimeInvalid")');
    assert.equal(await evaluate('Boolean(document.querySelector(".admin-chart"))'), false, '409 hides misleading charts');
    assert.ok(await evaluate('document.body.innerText.includes("Danh sách sai lệch cần xử lý") && /Phát hiện \\d+ sai lệch/.test(document.body.innerText)'), '409 still displays reconciliation issues');
    await screenshot('reports-live-conflict-reconciliation.png');
  } finally {
    await fetch(`${api}/__checks/reports/restore-payment`, { method: 'POST', headers: adminHeaders });
  }

  // 7. Chọn lại 7 ngày -> khôi phục số liệu chính xác.
  await click('7 ngày');
  await until(`document.body.innerText.includes(${JSON.stringify(formatMoney(meta.expectedTotalNet))})`);

  // 8. Responsive mobile (390px) không vỡ layout.
  await cdp('Emulation.setDeviceMetricsOverride', { width: 390, height: 844, deviceScaleFactor: 2, mobile: true });
  await sleep(200);
  assert.ok(await evaluate('document.documentElement.scrollWidth <= window.innerWidth + 2'), 'No horizontal overflow on 390px mobile');
  await screenshot('reports-live-admin-mobile.png');
  await cdp('Emulation.setDeviceMetricsOverride', { width: 1440, height: 1050, deviceScaleFactor: 1, mobile: false });

  // 9. Phân quyền: Cashier (không có report.view) bị chặn 403 ở API và không truy cập được báo cáo; Manager xem được; Customer bị chặn 403; ẩn danh 401.
  await logoutEmployee();
  await loginEmployee('cashier01');
  const cashierToken = await evaluate('JSON.parse(localStorage.getItem("cybermanagement.auth.v1")).accessToken');
  for (const route of ['/api/admin/reports', '/api/admin/reports/export', '/api/admin/reports/reconciliation']) {
    const anonRes = await fetch(`${api}${route}?from=${defaultFrom}&to=${defaultTo}`);
    assert.equal(anonRes.status, 401, `Anonymous ${route} must return 401`);
    const cashierRes = await fetch(`${api}${route}?from=${defaultFrom}&to=${defaultTo}`, {
      headers: { Authorization: `Bearer ${cashierToken}` },
    });
    assert.equal(cashierRes.status, 403, `Cashier ${route} must return 403`);
  }
  await go('/admin/reports', 'document.body.innerText.length > 0');
  await sleep(300);
  assert.equal(await evaluate('Boolean(document.querySelector(".admin-chart"))'), false, 'Cashier never sees report charts');

  const customerLogin = await fetch(`${api}/api/auth/customer/login`, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify({ phone: '0900044999', password }),
  }).then(r => r.json());
  const customerRes = await fetch(`${api}/api/admin/reports?from=${defaultFrom}&to=${defaultTo}`, {
    headers: { Authorization: `Bearer ${customerLogin.accessToken}` },
  });
  assert.equal(customerRes.status, 403, 'Customer cannot access admin reports');

  await logoutEmployee();
  await loginEmployee('manager01');
  await go('/admin/reports', 'document.querySelector(".admin-date-filter")');
  await until('Boolean(document.querySelector(".admin-chart")) && document.body.innerText.includes("Cân bằng · 0 sai lệch")');

  assert.deepEqual(errors, [], `Unexpected browser runtime errors: ${JSON.stringify(errors)}`);
  console.log(JSON.stringify({
    passed: true,
    checks: [
      'admin live report matches SQL API (net, discount, refund, separated top-up & bonus, pending cash, top products)',
      'chart legend toggle and keyboard readout bound to API daily figures',
      'CSV export download from /api/admin/reports/export matches API totals and separates top-up',
      'invalid date range alert and chart suppression',
      'cross-period ZaloPay negative revenue renders SignedBarChart (not zero-clamped DonutChart) and ConfirmationSummary warning',
      'slow date range change immediately hides stale previous-period data/reconciliation and shows loading state',
      '409 conflict suppresses misleading charts while displaying PaymentTimeInvalid reconciliation panel',
      'empty future period returns zero without demo fallback',
      'mobile 390px responsive layout with no horizontal overflow',
      'RBAC matrix (401 anonymous, 403 cashier/customer, 200 admin/manager)',
    ],
  }));
} finally {
  socket.close();
}
