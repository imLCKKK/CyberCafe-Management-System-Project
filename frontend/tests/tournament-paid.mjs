import assert from 'node:assert/strict';
import { cdp, evaluate, until, errors, socket, go, click, input, setupWorkflowLogin } from './cdp.mjs';

try {
  await cdp('Runtime.enable');
  await cdp('Page.enable');
  await setupWorkflowLogin('customer');
  await cdp('Page.addScriptToEvaluateOnNewDocument', { source: `(() => {
    const originalFetch = window.fetch.bind(window);
    window.fetch = async (url, options = {}) => {
      const path = new URL(typeof url === 'string' ? url : url.url, location.href).pathname;
      const now = Date.now();
      if (path === '/api/client/tournaments') return Response.json([{
        id: 21, gameId: 7, name: 'Giải có phí', gameName: 'Valorant', teamSize: 5,
        status: 'RegistrationOpen', registrationStartUtc: new Date(now - 60000).toISOString(),
        registrationEndUtc: new Date(now + 3600000).toISOString(),
        fullRefundBeforeUtc: new Date(now + 3600000).toISOString(), registeredCount: 0,
        startTimeUtc: new Date(now + 7200000).toISOString(), entryFee: 1000, version: 'AAAAAAAAAAE='
      }]);
      if (path === '/api/client/games/7/ranks') return Response.json([{ rankId: 3, rankName: 'Gold' }]);
      if (path === '/api/client/tournaments/21/registrations') {
        if (options.method === 'POST') {
          sessionStorage.setItem('paidRegistration', options.body);
          sessionStorage.setItem('paidRegistrationStatus', 'Registered');
          return Response.json({ id: 1 }, { status: 201 });
        }
        const status = sessionStorage.getItem('paidRegistrationStatus');
        return Response.json(status ? [{ id: 1, customerName: 'Workflow Customer', riotId: 'Player#VN1',
          rankName: 'Gold', preferredRole: 'Flex', registeredAtUtc: new Date(now).toISOString(),
          isCurrentCustomer: true, status, version: status === 'Registered' ? 'AAAAAAAAAAE=' : 'AAAAAAAAAAI=' }] : []);
      }
      if (path === '/api/client/tournaments/21/registrations/1/opgg/refresh')
        return Response.json({ detail: 'Không có snapshot fixture' }, { status: 422 });
      if (path === '/api/client/registrations/1/cancel') {
        sessionStorage.setItem('cancelRequest', options.body);
        sessionStorage.setItem('cancelKey', new Headers(options.headers).get('Idempotency-Key'));
        sessionStorage.setItem('paidRegistrationStatus', 'Cancelled');
        return Response.json({ id: 1, tournamentId: 21, status: 'Cancelled', feeRefunded: 1000, version: 'AAAAAAAAAAI=' });
      }
      return originalFetch(url, options);
    };
  })()` });
  await go('/client/tournaments');
  await until("document.body.textContent.includes('Giải có phí') && [...document.querySelectorAll('button')].some(b => b.textContent.trim() === 'Đăng ký tham gia' && !b.disabled)");
  assert.ok(await evaluate("document.body.textContent.includes('Thanh toán bằng ví')"));
  await click('Đăng ký tham gia');
  assert.ok(await evaluate("document.querySelector('dialog').textContent.includes('sẽ được trừ từ ví')"));
  assert.ok(await evaluate("document.querySelector('dialog').textContent.includes('được hoàn toàn bộ')"));
  await input('dialog input[name=gameName]', 'Player');
  await input('dialog input[name=tagLine]', 'VN1');
  await click('Xác nhận đăng ký', 'dialog button');
  await until("sessionStorage.getItem('paidRegistration') !== null");
  assert.deepEqual(await evaluate("JSON.parse(sessionStorage.getItem('paidRegistration'))"), {
    riotId: 'Player#VN1', rankId: 3, preferredRole: 'Flex', expectedVersion: 'AAAAAAAAAAE=',
  });
  await until("[...document.querySelectorAll('button')].some(b => b.textContent.trim() === 'Hủy đăng ký')");
  await click('Hủy đăng ký');
  await input('dialog input', 'Không tham gia được');
  await click('Xác nhận hủy', 'dialog button');
  await until("sessionStorage.getItem('cancelRequest') !== null && document.body.textContent.includes('Bạn đã hủy đăng ký')");
  assert.deepEqual(await evaluate("JSON.parse(sessionStorage.getItem('cancelRequest'))"),
    { expectedVersion: 'AAAAAAAAAAE=', reason: 'Không tham gia được' });
  assert.ok(await evaluate("sessionStorage.getItem('cancelKey').length >= 8"));
  assert.ok(await evaluate("document.body.textContent.includes('Số tiền hoàn:')"));
  assert.deepEqual(errors, []);
  console.log('Paid tournament UI submits displayed versions and shows the cancellation result.');
} finally {
  socket.close();
}
