import http from 'node:http';
import { getSnapshot, getDailyTokens, resolveCodexHome } from './telemetry.mjs';
import { readRelayBalance } from './balance.mjs';

let port = 0;
let codexHome = '';
for (let i = 2; i < process.argv.length; i++) {
  if (process.argv[i] === '--port' && process.argv[i + 1]) port = parseInt(process.argv[++i], 10) || 0;
  if (process.argv[i] === '--codex-home' && process.argv[i + 1]) codexHome = process.argv[++i];
}

const resolvedHome = resolveCodexHome(codexHome);
let relayBalance = null;
let balanceRefresh = null;
async function refreshRelayBalance() {
  if (balanceRefresh) return balanceRefresh;
  balanceRefresh = readRelayBalance(resolvedHome)
    .then((value) => { relayBalance = value; })
    .catch(() => { relayBalance = null; })
    .finally(() => { balanceRefresh = null; });
  return balanceRefresh;
}
void refreshRelayBalance();
const balanceTimer = setInterval(() => void refreshRelayBalance(), 120_000);
balanceTimer.unref();

const server = http.createServer((req, res) => {
  try {
    const urlObj = new URL(req.url || '/', 'http://127.0.0.1');
    if (urlObj.pathname === '/healthz') {
      res.writeHead(200, { 'Content-Type': 'text/plain; charset=utf-8' });
      res.end('ok');
      return;
    }
    if (urlObj.pathname === '/api/snapshot') {
      if (urlObj.searchParams.has('refresh')) void refreshRelayBalance();
      const snap = getSnapshot({ codexHome: resolvedHome });
      snap.balance = relayBalance;
      res.writeHead(200, { 'Content-Type': 'application/json; charset=utf-8' });
      if (relayBalance) snap.quota = null;
      res.end(JSON.stringify(snap));
      return;
    }
    if (urlObj.pathname === '/api/daily') {
      const days = parseInt(urlObj.searchParams.get('days') || '126', 10) || 126;
      const daily = getDailyTokens({ codexHome: resolvedHome, days, all:urlObj.searchParams.get('days')==='0' });
      res.writeHead(200, { 'Content-Type': 'application/json; charset=utf-8' });
      res.end(JSON.stringify(daily));
      return;
    }
    res.writeHead(404, { 'Content-Type': 'application/json; charset=utf-8' });
    res.end(JSON.stringify({ ok: false, error: 'Not found' }));
  } catch (err) {
    res.writeHead(500, { 'Content-Type': 'application/json; charset=utf-8' });
    res.end(JSON.stringify({ ok: false, error: err?.message || String(err) }));
  }
});

server.listen(port, '127.0.0.1', () => {
  const addr = server.address();
  const actualPort = typeof addr === 'object' && addr ? addr.port : port;
  process.stdout.write(JSON.stringify({ ready: true, host: '127.0.0.1', port: actualPort, pid: process.pid }) + '\n');
});

// Auto-exit cleanly when parent closes stdin pipe (prevents orphan node processes)
if (!process.stdin.isTTY) {
  process.stdin.resume();
  process.stdin.on('end', () => {
    try { server.close(); } catch {}
    process.exit(0);
  });
}

process.on('SIGINT', () => { try { server.close(); } catch {} process.exit(0); });
process.on('SIGTERM', () => { try { server.close(); } catch {} process.exit(0); });
