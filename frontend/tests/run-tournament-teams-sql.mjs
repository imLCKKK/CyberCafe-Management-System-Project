import { spawn } from 'node:child_process';
import { createInterface } from 'node:readline';
import { fileURLToPath } from 'node:url';

if (!process.env.AUTH_CHECKS_SQL_CONNECTION) throw Error('Set AUTH_CHECKS_SQL_CONNECTION for the disposable SQL database.');
const root = fileURLToPath(new URL('../..', import.meta.url));
const dotnet = process.env.DOTNET_EXE || 'dotnet';
function start(command, args, env, onLine = () => {}) {
  const child = spawn(command, args, { cwd: root, env, stdio: ['pipe', 'pipe', 'inherit'], windowsHide: true });
  createInterface({ input: child.stdout }).on('line', line => { console.log(line); onLine(line); });
  const done = new Promise((resolve, reject) => {
    child.once('error', reject);
    child.once('exit', code => code === 0 ? resolve() : reject(Error(`${command} exited ${code}`)));
  });
  void done.catch(() => {});
  return { child, done };
}
function signal() {
  let send;
  const promise = new Promise(resolve => { send = resolve; });
  return { send, promise };
}
async function waitReady(ready, processDone) {
  let timer;
  try {
    return await Promise.race([ready, processDone.then(() => { throw Error('Exited before ready'); }),
      new Promise((_, reject) => { timer = setTimeout(() => reject(Error('Timed out waiting for readiness')), 60000); })]);
  } finally { clearTimeout(timer); }
}
await start(dotnet, ['build', 'Backend/tests/CyberManagement.API.Checks', '--nologo', '-v:q'], process.env).done;
const ready = signal();
const host = start(dotnet, ['Backend/tests/CyberManagement.API.Checks/bin/Debug/net10.0/CyberManagement.API.Checks.dll', '--team-demo-host'],
  { ...process.env, REALTIME_CHECKS_URL: 'http://127.0.0.1:0' }, line => {
    if (line.startsWith('{"type":"ready"')) ready.send(JSON.parse(line).url);
  });
try {
  const url = await waitReady(ready.promise, host.done);
  const env = { ...process.env, TEAM_DEMO_SQL_URL: url, VITE_API_PROXY_TARGET: url, API_PROXY_TARGET: url };
  const args = ['frontend/tests/run.mjs', 'tournament-teams-sql'];
  const watching = signal();
  const manager = start(process.execPath, args, { ...env, TEAM_DEMO_OBSERVER: '1' }, line => {
    if (line.includes('Observer ready for tournament event')) watching.send();
  });
  await waitReady(watching.promise, manager.done);
  const admin = start(process.execPath, args, { ...env, TEAM_DEMO_OBSERVER: '0' });
  const results = await Promise.allSettled([admin.done, manager.done]);
  for (const result of results) if (result.status === 'rejected') throw result.reason;
} finally {
  if (host.child.exitCode === null) host.child.stdin.end('stop\n');
  await host.done;
}
