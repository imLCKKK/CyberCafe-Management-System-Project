import assert from 'node:assert/strict';
import { cdp, evaluate, until, socket, go, click, input, screenshot } from './cdp.mjs';

// Only run against the disposable --team-demo-host database. Browser calls go to the real API.
if (!process.env.TEAM_DEMO_SQL_URL || process.env.VITE_API_PROXY_TARGET !== process.env.TEAM_DEMO_SQL_URL)
  throw Error('Chạy với --team-demo-host và VITE_API_PROXY_TARGET trỏ đến host đó.');
const observer = process.env.TEAM_DEMO_OBSERVER === '1';
const role = observer ? 'Manager' : 'Admin';
try {
  await cdp('Runtime.enable'); await cdp('Page.enable');
  await go('/admin/auth', 'document.querySelector(".auth-form")');
  await input('#auth-identifier', observer ? 'manager01' : 'admin');
  await input('#auth-password', `${role}-check-password-2026!`);
  await click('Đăng nhập', 'form.auth-form button[type="submit"]');
  await until('Boolean(document.querySelector(".admin-shell"))');
  await go('/admin/tournaments');
  await until("document.querySelector('.admin-table')?.textContent.includes('Preview integration')");
  await click('Quản lý');
  await until("document.querySelector('dialog')?.textContent.includes('Người tham gia (10)')");
  if (!observer) {
    await click('Đề xuất đội ML');
    await until("document.querySelector('dialog [role=alert]')?.textContent.includes('MODEL_UNAVAILABLE')");
    await click('Dự phòng theo hạng');
    await until("document.querySelector('.admin-team-preview')?.textContent.includes('rank-snake-v1')");
    await screenshot('sql-admin-baseline-preview.png');
    await click('Xác nhận và lưu đội');
  } else {
    await until("document.body.textContent.includes('Đồng bộ realtime đang hoạt động.')");
    console.log('Observer ready for tournament event');
  }
  const region = '[aria-label="Đội đã chốt"]';
  // The observer starts before the writer. Allow startup time for the second browser.
  if (observer) {
    for (let i = 0; i < 40 && !await evaluate(`document.querySelectorAll('${region} .admin-team-card li').length === 10`); i++)
      await new Promise(resolve => setTimeout(resolve, 500));
  }
  await until(`document.querySelectorAll('${region} .admin-team-card li').length === 10`);
  assert.equal(await evaluate(`document.querySelectorAll('${region} .admin-team-card').length`), 2);
  assert.ok(await evaluate(`document.querySelector('${region}').textContent.includes('Balanced · rank-snake-v1')`));
  await screenshot(`sql-${role.toLowerCase()}-confirmed.png`);
  await go('/admin/tournaments'); await click('Quản lý');
  await until(`document.querySelectorAll('${region} .admin-team-card li').length === 10`);
  assert.equal(await evaluate("Array.from(document.querySelectorAll('dialog button')).some(b => b.textContent.includes('Xác nhận và lưu đội'))"), false);
  console.log(`PASS SQL browser ${role}: two confirmed five-player teams after reload.`);
} finally { socket.close(); }
