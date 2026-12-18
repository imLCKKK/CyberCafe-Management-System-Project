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
    const savedTeams = () => JSON.parse(sessionStorage.getItem('fixture.confirmedTeams') || 'null');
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
      if (path === '/api/admin/tournaments' && method === 'GET') return Response.json(savedTeams()
        ? [{...tournaments[0],status:'TeamsAssigned',version:'AAAAAAAAAAI='}] : tournaments);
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
        if (window.__teamPreviewCalls === 3) return Response.json({
          detail:'Model chưa sẵn sàng.', code:'MODEL_UNAVAILABLE',
        }, {status:503});
        const balanced = JSON.parse(options.body).strategy === 'Balanced';
        return Response.json({
          version:'AAAAAAAAAAE=', rosterVersion:'sha256:roster', proposalId:'sha256:proposal',
          modelSource:balanced?'Balanced':'ML', modelVersion:balanced?null:'valorant-win-model-v1', baselineVersion:balanced?'rank-snake-v1':null,
          planToken:'00000000-0000-0000-0000-000000000001', expiresAtUtc:new Date(Date.now()+600000), unassigned:[], scoreSpread:0,
          quality:{predictedWinProbabilityA:balanced?null:0.51,predictedImbalance:balanced?null:0.01,rankMeanGap:1,roleCoverageValid:true},
          warnings:[], teams:[
            {teamName:'Đội A',avgSkillScore:15,members:members(1)},
            {teamName:'Đội B',avgSkillScore:15,members:members(6)},
          ],
        });
      }
      if (path === '/api/admin/tournaments/7/teams') {
        if (method === 'GET') return Response.json(savedTeams());
        const body = JSON.parse(options.body);
        window.__confirmRequest = {body,key:new Headers(options.headers).get('Idempotency-Key')};
        const items = body.teams.map((team,i) => ({id:i+1,name:team.teamName,modelSource:'Balanced',baselineVersion:'rank-snake-v1',
          members:team.members.map(m => ({...m,displayName:'Player '+m.registrationId}))}));
        const saved = {items,page:1,pageSize:20,totalCount:items.length};
        sessionStorage.setItem('fixture.confirmedTeams',JSON.stringify(saved));
        return Response.json(saved,{status:201});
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
  await until("document.querySelector('[role=alert]')?.textContent.includes('MODEL_UNAVAILABLE')");
  assert.equal(await evaluate('window.__teamPreviewCalls'), 3);
  await click('Dự phòng theo hạng');
  await until("document.querySelector('.admin-team-preview')?.textContent.includes('Balanced · rank-snake-v1')");
  assert.deepEqual(await evaluate('window.__teamPreviewBodies'), [
    {strategy:'ML',expectedVersion:'AAAAAAAAAAE='},
    {strategy:'ML',expectedVersion:'AAAAAAAAAAE='},
    {strategy:'ML',expectedVersion:'AAAAAAAAAAE='},
    {strategy:'Balanced',expectedVersion:'AAAAAAAAAAE='},
  ]);
  await click('Xác nhận và lưu đội');
  await until("document.querySelector('[aria-label=\"Đội đã chốt\"]')?.textContent.includes('Player 10')");
  const {body,key} = await evaluate('window.__confirmRequest');
  assert.equal(key, body.planToken);
  assert.deepEqual(Object.keys(body).sort(), ['expectedVersion','planToken','teams']);
  assert.equal(body.teams.length,2);
  assert.deepEqual(body.teams.flatMap(t => t.members.map(m => m.registrationId)), Array.from({length:10},(_,i) => i+1));
  assert.deepEqual(Object.keys(body.teams[0].members[0]).sort(), ['assignedRole','registrationId']);
  await go('/admin/tournaments'); await click('Quản lý');
  await until("document.querySelector('[aria-label=\"Đội đã chốt\"]')?.textContent.includes('rank-snake-v1')");
  assert.deepEqual(errors, []);
  await until("Boolean(document.querySelector('dialog[open] .admin-team-preview-locked'))");
  assert.equal(await evaluate("Array.from(document.querySelectorAll('dialog[open] button')).some(button => button.textContent.includes('Đề xuất'))"), false);
  assert.equal(await evaluate('window.__teamPreviewCalls'), 0);
  console.log('PASS HTTP fixtures: missing data, ML preview and failure, explicit Balanced preview, confirm payload and persisted team reread.');
} finally {
  socket.close();
}
