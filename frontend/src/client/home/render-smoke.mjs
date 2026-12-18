import { createServer } from 'vite';
import React from 'react';
import { renderToString } from 'react-dom/server';
import assert from 'node:assert/strict';
import { fileURLToPath } from 'node:url';

// Render through Vite so JSX and CSS use the same module pipeline as the app.
// This checks render-time exceptions, not visual layout or browser interactions.
globalThis.localStorage = { getItem: () => null };
const server = await createServer({
  root: fileURLToPath(new URL('../../../', import.meta.url)),
  optimizeDeps: { noDiscovery: true },
  resolve: { alias: [{ find: /^(?:\.\.\/)+shared\/auth\/AuthContext(?:\.jsx)?$|^\.\.\/auth\/AuthContext(?:\.jsx)?$|^\.\/AuthContext(?:\.jsx)?$/, replacement: fileURLToPath(new URL('../../../tests/auth-render-context.jsx', import.meta.url)) }] },
  server: { middlewareMode: true },
  appType: 'custom',
  ssr: {
    noExternal: ['react-router-dom', 'react-router'],
    resolve: { conditions: ['module', 'module-sync', 'node', 'development'] },
  },
});
try {
  const { MemoryRouter } = await server.ssrLoadModule('react-router-dom');
  const { AuthProvider } = await server.ssrLoadModule('/tests/auth-render-context.jsx');
  const { default: HomePage } = await server.ssrLoadModule('/src/client/home/HomePage.jsx');
  const html = renderToString(React.createElement(MemoryRouter, { initialEntries: ['/client/home'] },
    React.createElement(AuthProvider, null, React.createElement(HomePage)))).replace(/<!-- -->/g, '');
  for (const text of ['Chào Test Customer', 'Đang tải máy, phiên và ví…', 'Đang tải thực đơn…', 'Đang tải giải đấu…', 'Hoạt động gần đây']) {
    assert.ok(html.includes(text), `Missing rendered content: ${text}`);
  }
  assert.ok(!html.includes('NaN'));
  assert.ok(!html.includes('2 giờ 15 phút'), 'Home must not render the demo session');
  assert.ok(!html.includes('Dữ liệu mẫu'));
  console.log('HomePage render smoke test passed: all dashboard sections rendered without runtime errors.');
} finally {
  await server.close();
  delete globalThis.localStorage;
}
