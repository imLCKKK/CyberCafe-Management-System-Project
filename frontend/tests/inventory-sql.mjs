import assert from 'node:assert/strict';
import { cdp, evaluate, until, socket, go, input, click, screenshot, errors } from './cdp.mjs';

const sessionKey = 'cybermanagement.auth.v1';
const ready = 'document.querySelector("tbody") && document.body.innerText.includes("TEST_Nước suối")';
async function login(identifier, customer = false) {
  await go(customer ? '/client/auth' : '/admin/auth', 'document.querySelector(".auth-form")');
  await input('#auth-identifier', identifier);
  await input('#auth-password', 'Inventory-check-only-2026!');
  await click('Đăng nhập', 'form.auth-form button[type="submit"]');
  await until(`Boolean(document.querySelector(${JSON.stringify(customer ? '.client-layout, .client-shell, .home-heading' : '.admin-shell')}))`);
}
async function signOut() {
  await evaluate(`document.querySelector('[aria-label="Đăng xuất"]').click()`);
  await until('Boolean(document.querySelector(".auth-form"))');
}
async function apiCall(path, method = 'GET', body, extraHeaders = {}) {
  return evaluate(`(async () => {
    const session = JSON.parse(localStorage.getItem('${sessionKey}') || 'null');
    const headers = { ...(session ? { Authorization: 'Bearer ' + session.accessToken } : {}), ...${JSON.stringify(extraHeaders)} };
    if (${body !== undefined}) headers['Content-Type'] = 'application/json';
    const response = await fetch(${JSON.stringify(path)}, { method: ${JSON.stringify(method)}, headers, ${body !== undefined ? `body: ${JSON.stringify(JSON.stringify(body))}` : ''} });
    return { status: response.status, body: response.ok ? await response.json().catch(() => null) : null };
  })()`);
}
try {
  await cdp('Page.enable');
  await cdp('Runtime.enable');
  await go('/admin/auth', 'document.querySelector(".auth-form")');
  await evaluate('localStorage.clear()');
  await go('/admin/inventory', 'document.querySelector(".auth-form")');
  assert.equal((await apiCall('/api/admin/inventory')).status, 401);

  await login('admin');
  await go('/admin/inventory', ready);
  const initialSql = await apiCall('/api/admin/inventory');
  assert.equal(initialSql.status, 200);
  assert.deepEqual(initialSql.body.map(item => item.stockQuantity), [20, 0, 5]);
  assert.equal(await evaluate('document.querySelectorAll("tbody tr").length'), 3);
  assert.ok(await evaluate('document.body.innerText.includes("Ngừng bán")'));
  assert.ok(await evaluate('document.body.innerText.includes("Tạo phiếu kho")'));

  // Bộ lọc tab Tồn kho.
  await input('input[placeholder="Tìm mã hoặc tên sản phẩm…"]', 'TEST_Nước suối');
  await until('document.querySelectorAll("tbody tr").length === 1');
  await input('input[placeholder="Tìm mã hoặc tên sản phẩm…"]', 'khong-co-san-pham-nay');
  await until('document.body.innerText.includes("Không có sản phẩm phù hợp bộ lọc.")');
  await input('input[placeholder="Tìm mã hoặc tên sản phẩm…"]', '');
  await input('select[aria-label="Trạng thái"]', 'empty');
  await until('document.querySelectorAll("tbody tr").length === 1 && document.body.innerText.includes("TEST_Mì ly hết hàng")');
  await input('select[aria-label="Trạng thái"]', 'inactive');
  await until('document.querySelectorAll("tbody tr").length === 1 && document.body.innerText.includes("TEST_Coca ngừng bán")');
  await input('select[aria-label="Trạng thái"]', 'all');
  await until('document.querySelectorAll("tbody tr").length === 3');

  // Nhập kho (Receive) qua UI -> SQL tăng tồn và giữ nguyên sau reload.
  await click('Tạo phiếu kho');
  await until('Boolean(document.querySelector("dialog[open] [name=quantityDelta]"))');
  await input('dialog [name="quantityDelta"]', '5');
  await input('dialog [name="reason"]', 'Nhập kiểm thử UI');
  await click('Lưu phiếu & cập nhật tồn', 'dialog button[type="submit"]');
  await until('!document.querySelector("dialog[open]") && document.body.innerText.includes("20 → 25")');

  // Điều chỉnh tồn âm (Adjust -2) qua UI -> 25 -> 23.
  await click('Tạo phiếu kho');
  await until('Boolean(document.querySelector("dialog[open] [name=type]"))');
  await input('dialog [name="type"]', 'Adjust');
  await input('dialog [name="quantityDelta"]', '-2');
  await input('dialog [name="reason"]', 'Kiểm kê hao hụt UI');
  await click('Lưu phiếu & cập nhật tồn', 'dialog button[type="submit"]');
  await until('!document.querySelector("dialog[open]") && document.body.innerText.includes("25 → 23")');

  await cdp('Page.reload');
  await until(ready);
  const afterMovements = await apiCall('/api/admin/inventory');
  assert.equal(afterMovements.body[0].stockQuantity, 23, 'Reload must keep SQL Receive (+5) and Adjust (-2)');
  await screenshot('scrum43-inventory-stock-sql.png');

  // Tạo biến động Sale + Return từ một đơn thật rồi kiểm tra tab Lịch sử & truy vết đơn.
  const hostUrl = process.env.VITE_API_PROXY_TARGET || process.env.API_PROXY_TARGET || 'http://127.0.0.1:5093';
  const adminToken = await evaluate(`JSON.parse(localStorage.getItem('${sessionKey}') || 'null')?.accessToken`);
  const traceRes = await fetch(`${hostUrl}/__checks/seed-order-trace`, {
    method: 'POST',
    headers: { Authorization: `Bearer ${adminToken}` },
  });
  assert.equal(traceRes.status, 200);
  const traceSeed = await traceRes.json();
  const tracedOrderId = traceSeed.orderId;

  await click('Lịch sử biến động', '.admin-tabs button');
  await until('document.querySelectorAll("tbody tr").length >= 4 && document.body.innerText.includes("Nhập kiểm thử UI")');
  assert.ok(await evaluate(`document.body.innerText.includes("#Đơn ${tracedOrderId}")`));
  await screenshot('scrum43-inventory-history-sql.png');

  await input('input[aria-label="Lọc theo mã đơn"]', String(tracedOrderId));
  await until('document.querySelectorAll("tbody tr").length === 2');
  await input('select[aria-label="Loại biến động"]', 'Return');
  await until('document.querySelectorAll("tbody tr").length === 1 && document.body.innerText.includes("Hoàn từ đơn")');
  await input('input[aria-label="Từ ngày"]', '2026-12-05');
  await input('input[aria-label="Đến ngày"]', '2026-12-01');
  await until('document.body.innerText.includes("Ngày bắt đầu phải bằng hoặc trước ngày kết thúc.")');
  await click('Xóa bộ lọc');
  await until('document.querySelectorAll("tbody tr").length >= 4');

  // Kiểm tra quyền: reader chỉ xem (GET 200, POST 403), manager đủ quyền, cashier/waiter/tech/customer bị 403.
  const readerLogin = await fetch(`${hostUrl}/api/auth/login`, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify({ username: 'inventory-reader', password: 'Inventory-check-only-2026!' }),
  });
  assert.equal(readerLogin.status, 200);
  const { accessToken: readerToken } = await readerLogin.json();
  const readerRead = await fetch(`${hostUrl}/api/admin/inventory`, { headers: { Authorization: `Bearer ${readerToken}` } });
  assert.equal(readerRead.status, 200);
  const readerMovements = await fetch(`${hostUrl}/api/admin/inventory/movements`, { headers: { Authorization: `Bearer ${readerToken}` } });
  assert.equal(readerMovements.status, 200);
  const readerWrite = await fetch(`${hostUrl}/api/admin/inventory/movements`, {
    method: 'POST',
    headers: {
      Authorization: `Bearer ${readerToken}`,
      'Content-Type': 'application/json',
      'Idempotency-Key': '11111111-1111-4111-8111-111111111111',
    },
    body: JSON.stringify({ productId: afterMovements.body[0].id, type: 'Receive', quantityDelta: 1, reason: 'Denied' }),
  });
  assert.equal(readerWrite.status, 403);
  await signOut();

  await login('manager01');
  await go('/admin/inventory', ready);
  assert.equal((await apiCall('/api/admin/inventory')).status, 200);
  await signOut();

  for (const username of ['cashier01', 'waiter01', 'tech01']) {
    await login(username);
    assert.equal(await evaluate('Boolean(document.querySelector("a[href=\\"/admin/inventory\\"]"))'), false);
    assert.equal((await apiCall('/api/admin/inventory')).status, 403);
    await go('/admin/inventory', 'document.querySelector(".admin-shell")');
    assert.notEqual(await evaluate('location.pathname'), '/admin/inventory');
    await signOut();
  }
  await login('0900000013', true);
  assert.equal((await apiCall('/api/admin/inventory')).status, 403);

  await evaluate('localStorage.clear()');
  await go('/admin/auth', 'document.querySelector(".auth-form")');
  await login('admin');

  // Chỉ 3 ca cuối giả lập trạng thái UI empty/error/loading; toàn bộ ca SQL/quyền phía trên dùng API thật.
  await cdp('Page.addScriptToEvaluateOnNewDocument', { source: `(() => {
    const originalFetch = window.fetch.bind(window);
    window.fetch = async (url, options) => {
      if (new URL(typeof url === 'string' ? url : url.url, location.href).pathname === '/api/admin/inventory') {
        const state = localStorage.getItem('__inventoryUiState');
        if (state === 'empty') return Response.json([]);
        if (state === 'error') return Response.json({ title: 'Injected database error' }, { status: 500 });
        if (state === 'loading') await new Promise(resolve => setTimeout(resolve, 800));
      }
      return originalFetch(url, options);
    };
  })()` });
  await evaluate("localStorage.setItem('__inventoryUiState', 'empty')");
  await go('/admin/inventory', 'document.body.innerText.includes("Chưa có sản phẩm trong kho.")');
  assert.equal(await evaluate('document.body.innerText.includes("TEST_Nước suối")'), false);
  await evaluate("localStorage.setItem('__inventoryUiState', 'error')");
  await cdp('Page.reload');
  await until('document.body.innerText.includes("Không tải được tồn kho.")');
  assert.equal(await evaluate('Boolean(document.querySelector("tbody"))'), false, 'API error must not render demo rows');
  await evaluate("localStorage.setItem('__inventoryUiState', 'loading')");
  await click('Tải lại');
  await until('document.body.innerText.includes("Đang tải tồn kho")');
  await until(ready);
  await evaluate("localStorage.removeItem('__inventoryUiState')");
  assert.deepEqual(errors, []);
  console.log('Inventory browser: real SQL Receive/Adjust/reload/history/order-trace/permissions passed; empty/error/loading states passed.');
} finally { socket.close(); }
