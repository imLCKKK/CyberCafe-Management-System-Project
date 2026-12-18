import assert from 'node:assert/strict';
import { cdp, evaluate, until, screenshot, errors, socket, sleep, origin, setupWorkflowLogin, clearDemoStorage, input } from './cdp.mjs';

// SCRUM-42: the customer requests a cancellation and the staff approve or reject it.
// The flow runs against controlled API fixtures shaped like the real server contract.

const orderId = 41;
const version = 'AAAAAAAAAAE=';
const item = { id: 21, productId: 4, productNameSnapshot: 'Mì xào bò', quantity: 2, unitPrice: 32000, discountAmount: 0, netAmount: 64000, status: 'Pending', cancelReason: null };

function order() {
  return {
    id: orderId, customerId: 7, gamingSessionId: 3, createdByEmployeeId: null,
    createdAtUtc: '2026-12-05T03:00:00Z', status: 'Pending', version,
    subtotal: 64000, discountAmount: 0, originalPayable: 64000, cancelledAmount: 0, payableAmount: 64000,
    voucher: null, items: [item],
    payment: { method: 'Wallet', paymentStatus: 'Paid', collectedAmount: 64000, refundedAmount: 0, refundPendingAmount: 0, refundUnresolvedAmount: 0, outstandingAmount: 0, paymentId: 5, paymentUrl: null, expiresAtUtc: null, requiresReconciliation: false },
    cancellationRequests: [],
  };
}

const catalogue = {
  categories: [{ id: 10, name: 'Mì', isActive: true }],
  products: [{ id: 4, name: 'Mì xào bò', categoryId: 10, currentPrice: 32000, stockQuantity: 6, isActive: true }],
};

try {
  await cdp('Runtime.enable');
  await cdp('Page.enable');
  await cdp('Emulation.setDeviceMetricsOverride', { width: 1360, height: 1000, deviceScaleFactor: 1, mobile: false });
  // The fixture is registered after the sign-in script so that it can extend the
  // principal that the sign-in helper returns.
  const fixtureSource = `(() => {
      const previousFetch = window.fetch.bind(window);
      const seed = { order: ${JSON.stringify(order())}, staff: ${JSON.stringify(order())} };
      // The scenario spans a customer login and a staff login, so the fixture state
      // must survive the navigation that the second sign-in triggers.
      const readState = () => { try { return JSON.parse(sessionStorage.getItem('scrum42-state')); } catch { return null; } };
      const writeState = value => { try { sessionStorage.setItem('scrum42-state', JSON.stringify(value)); } catch {} };
      const state = readState() || seed;
      writeState(state);
      const calls = [];
      window.__scrum42 = { calls, state };
      window.fetch = async (request, options = {}) => {
        const url = new URL(typeof request === 'string' ? request : request.url, location.href);
        const method = (options.method || 'GET').toUpperCase();
        const body = options.body ? JSON.parse(options.body) : null;
        const headers = options.headers || {};
        const key = headers.get ? headers.get('Idempotency-Key') : headers['Idempotency-Key'];
        calls.push({ path: url.pathname, method, body, key });
        if (url.pathname === '/api/auth/me') {
          // Keep the sign-in fixture and add the permissions this scenario needs.
          const response = await previousFetch(request, options);
          const principal = await response.json();
          return Response.json({ ...principal, permissions: [...new Set([...(principal.permissions || []), 'order.status.update', 'order.cancel', 'payment.create'])] });
        }
        if (url.pathname === '/api/menu') return Response.json(${JSON.stringify(catalogue)});
        if (url.pathname.startsWith('/hubs/realtime')) return new Response(null, { status: 503 });
        if (url.pathname === '/api/client/home') return Response.json({ walletBalance: 500000, session: { gamingSessionId: 3, computerName: 'SQL-PC', pricePerHourSnapshot: 10000, totalCost: 0, startTimeUtc: '2026-12-05T02:00:00Z', status: 'Active' } });
        if (url.pathname === '/api/customers/me/wallet') return Response.json({ customerId: 7, balance: 500000, page: 1, pageSize: 20, totalCount: 0, transactions: [] });
        if (url.pathname === '/api/client/invoices') return Response.json([]);
        if (url.pathname === '/api/client/orders' && method === 'GET') return Response.json({ items: [state.order], page: 1, pageSize: 20, totalCount: 1 });
        if (url.pathname.startsWith('/api/client/orders/' + ${orderId})) {
          if (method === 'POST' && url.pathname.endsWith('/cancellation-requests')) {
            if (!body || !body.reason || !body.reason.trim()) return Response.json({ message: 'Cần nêu lý do hủy.' }, { status: 400 });
            const created = { id: 5, orderId: ${orderId}, itemIds: [21], status: 'Pending', reason: body.reason, resolutionReason: null, requestedAtUtc: '2026-12-05T03:05:00Z', resolvedAtUtc: null };
            state.order = { ...state.order, cancellationRequests: [created] };
            // The staff view reads the same request, exactly as the shared API would expose it.
            state.staff = { ...state.staff, cancellationRequests: [created] };
            writeState(state);
            return Response.json(created, { status: 201 });
          }
          return Response.json(state.order);
        }
        if (url.pathname.startsWith('/api/admin/orders')) {
          if (url.pathname === '/api/admin/orders' && method === 'GET') return Response.json({ items: [state.staff], page: 1, pageSize: 20, totalCount: 1 });
          if (url.pathname.endsWith('/cancellations') && method === 'POST') {
            const target = body && body.cancellationRequestId ? body.cancellationRequestId : null;
            if (!target) return Response.json({ message: 'Thiếu yêu cầu hủy.' }, { status: 400 });
            state.staff = { ...state.staff, status: 'Cancelled', cancelledAmount: 64000, payableAmount: 0, items: state.staff.items.map(row => ({ ...row, status: 'Cancelled' })), cancellationRequests: state.staff.cancellationRequests.map(row => row.id === target ? { ...row, status: 'Approved', resolvedAtUtc: '2026-12-05T03:10:00Z' } : row) };
            writeState(state);
            return Response.json(state.staff);
          }
          if (url.pathname.endsWith('/reject') && method === 'POST') {
            state.staff = { ...state.staff, cancellationRequests: state.staff.cancellationRequests.map(row => ({ ...row, status: 'Rejected', resolutionReason: body.reason, resolvedAtUtc: '2026-12-05T03:10:00Z' })) };
            writeState(state);
            return Response.json(state.staff);
          }
          if (url.pathname === '/api/admin/orders/' + ${orderId}) return Response.json(state.staff);
          return Response.json(state.staff);
        }
        if (url.pathname.startsWith('/api/') && !url.pathname.startsWith('/api/auth/')) return Response.json({ message: 'No fixture for this presentation request.' }, { status: 503 });
        return previousFetch(request, options);
      };
    })()`;

  // --- Customer side: the order detail offers a cancellation request.
  await setupWorkflowLogin('customer', { resetDemo: true });
  await cdp('Page.addScriptToEvaluateOnNewDocument', { source: fixtureSource });
  await clearDemoStorage();
  await cdp('Page.navigate', { url: origin + '/client/ordering' });
  await until('Boolean(document.querySelector(".client-page-tabs"))');
  await evaluate('[...document.querySelectorAll(".client-page-tabs button")].find(el => el.textContent.includes("Đơn của tôi")).click()');
  await until('Boolean(document.querySelector(".client-orders-list article"))');
  await evaluate('document.querySelector(".client-orders-list .home-text-button").click()');
  await until('Boolean(document.querySelector("dialog[open]")?.textContent.includes("Chi tiết đơn"))');
  assert.ok(await evaluate('Boolean(document.querySelector("dialog[open] .home-dialog-actions button")?.textContent.includes("Yêu cầu hủy"))'), 'The customer sees the cancellation action on a cancellable order');

  // --- The request dialog blocks an empty reason and posts the reason to the API.
  await evaluate('[...document.querySelectorAll("dialog[open] button")].find(el => el.textContent.includes("Yêu cầu hủy món")).click()');
  await until('Boolean(document.querySelector("dialog[open] input").closest(".order-voucher-field"))');
  assert.equal(await evaluate('document.querySelector("dialog[open] .home-button.primary").disabled'), true, 'An empty reason keeps the send button disabled');
  await input('dialog[open] .order-voucher-field input', 'Khách đổi ý');
  await screenshot('scrum42-client-cancel-request.png');
  await evaluate('document.querySelector("dialog[open] .home-button.primary").click()');
  await until('document.querySelectorAll("dialog[open]").length === 1 && document.querySelector("dialog[open]").textContent.includes("Chi tiết đơn")');
  assert.ok(await evaluate('window.__scrum42.calls.some(row => row.path === "/api/client/orders/41/cancellation-requests" && row.method === "POST" && row.body.reason === "Khách đổi ý")'), 'The customer request reaches the server with the reason');
  assert.ok(await evaluate('window.__scrum42.calls.filter(row => row.path === "/api/client/orders/41/cancellation-requests").every(row => row.key)'), 'The request carries an idempotency key');

  // --- The customer sees the pending request and no second request is offered.
  await evaluate('[...document.querySelectorAll("dialog[open] button")].find(el => el.textContent.trim() === "Đóng").click()');
  await until('!document.querySelector("dialog[open]")');
  await evaluate('document.querySelector(".client-orders-list .home-text-button").click()');
  await until('Boolean(document.querySelector("dialog[open]")?.textContent.includes("Chi tiết đơn"))');
  assert.ok(await evaluate('document.querySelector("dialog[open]").textContent.includes("Đang chờ xử lý")'), 'The customer sees the pending request status');
  assert.equal(await evaluate('[...document.querySelectorAll("dialog[open] button")].some(el => el.textContent.includes("Yêu cầu hủy món"))'), false, 'A pending request blocks a second one');
  await evaluate('[...document.querySelectorAll("dialog[open] button")].find(el => el.textContent.trim() === "Đóng").click()');
  await until('!document.querySelector("dialog[open]")');

  // --- Staff side: the admin sees the request and can approve it.
  await setupWorkflowLogin('employee', { resetDemo: false });
  await cdp('Page.addScriptToEvaluateOnNewDocument', { source: fixtureSource });
  await cdp('Page.navigate', { url: origin + '/admin/orders' });
  await until('Boolean(document.querySelector("tbody tr"))');
  await evaluate('document.querySelector("tbody tr .admin-link").click()');
  await until('Boolean(document.querySelector("dialog[open]")?.textContent.includes("Yêu cầu hủy của khách"))').catch(async error => {
    console.log('STATE:', await evaluate('sessionStorage.getItem("scrum42-state")'));
    console.log('CALLS:', await evaluate('JSON.stringify(window.__scrum42.calls.map(row => row.method + " " + row.path))'));
    throw error;
  });
  assert.ok(await evaluate('document.querySelector("dialog[open]").textContent.includes("Khách đổi ý")'), 'The staff sees the customer reason');
  await screenshot('scrum42-admin-cancel-request.png');

  // --- A staff rejection needs a reason.
  await evaluate('[...document.querySelectorAll("dialog[open] button")].find(el => el.textContent.trim() === "Từ chối").click()');
  assert.equal(await evaluate('[...document.querySelectorAll("dialog[open] button")].find(el => el.textContent.trim() === "Từ chối").disabled'), true, 'Rejection without a reason is blocked');
  await input('dialog[open] .admin-cancel-field input', 'Khách vẫn cần món');
  await evaluate('[...document.querySelectorAll("dialog[open] button")].find(el => el.textContent.trim() === "Từ chối").click()');
  await until('window.__scrum42.calls.some(row => row.path.includes("/cancellation-requests/5/reject"))');
  assert.ok(await evaluate('window.__scrum42.calls.some(row => row.path.includes("/cancellation-requests/5/reject") && row.body.reason === "Khách vẫn cần món")'), 'The rejection posts the reason');

  // --- A second request lets the staff approve a request end to end.
  await evaluate('window.__scrum42.state.staff.cancellationRequests.push({ id: 6, orderId: 41, itemIds: [21], status: "Pending", reason: "Khách đổi món", resolutionReason: null, requestedAtUtc: "2026-12-05T03:12:00Z", resolvedAtUtc: null }); sessionStorage.setItem("scrum42-state", JSON.stringify(window.__scrum42.state)); true');
  await evaluate('document.querySelector("dialog[open] button[aria-label=\'Đóng\']").click()');
  await until('!document.querySelector("dialog[open]")');
  await evaluate('document.querySelector("tbody tr .admin-link").click()');
  await until('Boolean(document.querySelector("dialog[open]")?.textContent.includes("Yêu cầu hủy của khách"))');
  await evaluate('[...document.querySelectorAll("dialog[open] button")].find(el => el.textContent.trim() === "Duyệt hủy").click()');
  await until('window.__scrum42.calls.some(row => row.path === "/api/admin/orders/41/cancellations")');
  assert.ok(await evaluate('window.__scrum42.calls.some(row => row.path === "/api/admin/orders/41/cancellations" && row.body.cancellationRequestId === 6 && row.body.expectedVersion)'), 'The approval posts the request id and the order rowversion');
  assert.ok(await evaluate('window.__scrum42.calls.filter(row => row.path === "/api/admin/orders/41/cancellations").every(row => row.key)'), 'The approval carries an idempotency key');

  assert.deepEqual(errors, []);
  console.log(JSON.stringify({ passed: true, checks: ['customer cancellation request with reason', 'idempotency key on request and approval', 'pending request blocks a second one', 'staff sees the customer reason', 'approval posts request id and rowversion', 'rejection requires a reason'] }));
} finally {
  socket.close();
}
