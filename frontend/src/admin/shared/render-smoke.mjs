import assert from 'node:assert/strict';
import React from 'react';
import { renderToString } from 'react-dom/server';
import { createServer } from 'vite';
import { fileURLToPath } from 'node:url';

// Render through real feature providers with a test-only principal; SSR does not run auth effects.
// Browser interactions and chart amounts are checked separately.
globalThis.localStorage = { getItem: () => null };
globalThis.window = { addEventListener() {}, removeEventListener() {} };
const originalError = console.error;
const warnings = [];
console.error = (...args) => { if (!String(args[0]).includes('useLayoutEffect does nothing on the server')) warnings.push(String(args[0])); };
const frontendRoot = fileURLToPath(new URL('../../../', import.meta.url));
const server = await createServer({ root: frontendRoot, optimizeDeps: { noDiscovery: true }, resolve: { alias: [{ find: /^(?:\.\.\/)+shared\/auth\/AuthContext(?:\.jsx)?$|^\.\.\/auth\/AuthContext(?:\.jsx)?$|^\.\/AuthContext(?:\.jsx)?$/, replacement: fileURLToPath(new URL('../../../tests/auth-render-context.jsx', import.meta.url)) }] }, server: { middlewareMode: true }, appType: 'custom', ssr: { noExternal: ['react-router-dom', 'react-router'], resolve: { conditions: ['module', 'module-sync', 'node', 'development'] } } });
try {
  const { MemoryRouter } = await server.ssrLoadModule('react-router-dom');
  const { AppRoutes } = await server.ssrLoadModule('/src/app/routes.jsx');
  const pages = { dashboard: 'Xin chào, render-test', computers: 'Quản lý máy tính', customers: 'Quản lý khách hàng', orders: 'Quản lý gọi món', products: 'Quản lý sản phẩm', promotions: 'Quản lý voucher', inventory: 'Quản lý kho', invoices: 'Hóa đơn', tournaments: 'Quản lý giải đấu', staff: 'Quản lý nhân viên', roles: 'Nhóm quyền', reports: 'Báo cáo &amp; thống kê' };
  for (const [path, title] of Object.entries(pages)) {
    const html = renderToString(React.createElement(MemoryRouter, { initialEntries: [`/admin/${path}`] }, React.createElement(AppRoutes)));
    assert.ok(html.includes(title), `Missing title for ${path}`);
    assert.ok(!html.includes('CHƯA TRIỂN KHAI'), `Placeholder in ${path}`);
    assert.ok(!html.includes('NaN'), `Invalid numeric output in ${path}`);
    if (path === 'reports') assert.ok(html.includes('<svg'), `Missing chart in ${path}`);
    if (path === 'dashboard') {
      assert.ok(html.replace(/<!-- -->/g, '').includes('Đang tải máy tính'));
      assert.ok(!html.includes('Dữ liệu mẫu'));
    }
  }
  assert.deepEqual(warnings, [], 'Unexpected React render warnings');
  console.log(`Admin render smoke: all ${Object.keys(pages).length} checked menu routes rendered with no placeholders.`);
} finally {
  await server.close(); console.error = originalError;
  delete globalThis.localStorage; delete globalThis.window;
}
