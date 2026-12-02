import assert from 'node:assert/strict';
import { cdp, evaluate, until, errors, socket, go, click, setupWorkflowLogin } from './cdp.mjs';

try {
  await cdp('Runtime.enable');
  await cdp('Page.enable');
  await setupWorkflowLogin('employee');
  await cdp('Page.addScriptToEvaluateOnNewDocument', { source: `(() => {
    const previousFetch = window.fetch.bind(window);
    const tournaments = [
      {id:7,gameId:1,name:'ML Preview',gameName:'VALORANT',teamSize:5,status:'RegistrationClosed',entryFee:0,registeredCount:10,version:'AAAAAAAAAAE=',registrationStartUtc:'2026-10-01T00:00:00Z',registrationEndUtc:'2026-10-02T00:00:00Z',startTimeUtc:'2026-10-03T00:00:00Z'},
    ];
    const members = (start) => Array.from({length:5}, (_, index) => ({
      registrationId:start + index, customerName:'Player ' + (start + index), rankName:'Gold 2', assignedRole:['Duelist','Initiator','Controller','Sentinel','Flex'][index],
    }));
    window.__teamPreviewBodies = [];
    window.__teamPreviewCalls = 0;
    window.fetch = async (request, options = {}) => {
      const url = typeof request === 'string' ? request : request.url;
      const path = new URL(url, location.href).pathname;
      const method = (options.method || 'GET').toUpperCase();
      if (path === '/api/auth/me') {
        const response = await previousFetch(request, options);
        const principal = await response.json();
        principal.permissions.push('team.assign');
        return Response.json(principal);
      }
      if (path === '/api/admin/tournaments' && method === 'GET') return Response.json(tournaments);
      if (path === '/api/admin/games') return Response.json([{gameId:1,gameName:'VALORANT',teamSize:5,isActive:true}]);
      if (path === '/api/admin/tournaments/7/registrations') {
        return Response.json(Array.from({length:10}, (_, index) => ({
          id:index + 1, customerId:index + 1, customerName:'Player ' + (index + 1), riotId:'Player' + index + '#VN',
          rankName:'Gold 2', preferredRole:'Flex', status:'Registered', registeredAtUtc:'2026-10-01T00:00:00Z',
        })));
      }
      if (path === '/api/admin/tournaments/7/teams/preview' && method === 'POST') {
        window.__teamPreviewCalls++;
        window.__teamPreviewBodies.push(JSON.parse(options.body));
        if (window.__teamPreviewCalls === 1) return Response.json({
          status:422, title:'Dữ liệu không hợp lệ', detail:'Cần rank tier hợp lệ và ít nhất 10 trận.', code:'STATS_UNAVAILABLE',
        }, {status:422});
        if (window.__teamPreviewCalls === 3) {
          tournaments[0].status = 'TeamsAssigned';
          return Response.json({
            status:409, title:'Không thể thực hiện thao tác', detail:'Giải đã có đội.', code:'TeamsAlreadyFormed',
          }, {status:409});
        }
        return Response.json({
          version:'AAAAAAAAAAE=', rosterVersion:'sha256:roster', proposalId:'sha256:proposal',
          modelSource:'ML', modelVersion:'valorant-win-model-v1', baselineVersion:null, planToken:'00000000-0000-0000-0000-000000000001',
          expiresAtUtc:'2026-10-01T00:10:00Z', unassigned:[], scoreSpread:0,
          quality:{predictedWinProbabilityA:0.51,predictedImbalance:0.02,rankMeanGap:1,roleCoverageValid:true},
          warnings:[], teams:[
            {teamName:'Đội A',avgSkillScore:15,members:members(1)},
            {teamName:'Đội B',avgSkillScore:15,members:members(6)},
          ],
        });
      }
      return previousFetch(request, options);
    };
  })()` });

  await go('/admin/tournaments', 'document.querySelector(".admin-table tbody tr")');
  await click('Quản lý');
  await until("document.querySelector('dialog[open]')?.textContent.includes('Người tham gia')");
  await click('Đề xuất đội ML');
  await until("document.querySelector('[role=alert]')?.textContent.includes('STATS_UNAVAILABLE')");
  assert.ok(await evaluate("document.querySelector('[role=alert]').textContent.includes('Cần rank tier hợp lệ')"));

  await click('Đề xuất đội ML');
  await until("document.querySelector('.admin-team-preview')?.textContent.includes('valorant-win-model-v1')");
  assert.ok(await evaluate("document.querySelector('.admin-team-preview').textContent.includes('Player 1')"));
  assert.ok(await evaluate("document.querySelector('.admin-team-preview').textContent.includes('Đội B')"));
  assert.ok(await evaluate("document.querySelector('.admin-team-preview').textContent.includes('Chỉ là bản xem trước; chưa xác nhận hoặc lưu đội.')"));
  await click('Đề xuất lại');
  await until('window.__teamPreviewCalls === 3');
  assert.deepEqual(await evaluate('window.__teamPreviewBodies'), [
    {strategy:'ML',expectedVersion:'AAAAAAAAAAE='},
    {strategy:'ML',expectedVersion:'AAAAAAAAAAE='},
    {strategy:'ML',expectedVersion:'AAAAAAAAAAE='},
  ]);
  assert.deepEqual(errors, []);
  await until("Boolean(document.querySelector('dialog[open] .admin-team-preview-locked'))");
  assert.ok(await evaluate("document.querySelector('[role=alert]')?.textContent.includes('TeamsAlreadyFormed')"));
  assert.equal(await evaluate("Array.from(document.querySelectorAll('dialog[open] button')).some(button => button.textContent.includes('Đề xuất'))"), false);
  assert.equal(await evaluate('window.__teamPreviewCalls'), 3);
  console.log('PASS tournament ML preview: missing-data error, model/team display, repeat preview, and confirmed-team protection.');
} finally {
  socket.close();
}
