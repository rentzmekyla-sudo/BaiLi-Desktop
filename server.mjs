import {readRelayBalance} from './scripts/balance.mjs';
import {resolveCodexHome} from './scripts/telemetry.mjs';
import { spawn } from 'node:child_process';
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { getSnapshot, getDailyTokens, formatTokens } from './scripts/telemetry.mjs';

const __dirname = path.dirname(fileURLToPath(import.meta.url));

function send(value) {
  process.stdout.write(JSON.stringify(value) + '\n');
}

function formatQuotaText(snap) {
  const lines = [];
  const q = snap.quota;
  const s = snap.session;
  if (q) {
    const plan = q.planType ? ` (${q.planType})` : '';
    lines.push(`Codex 额度总览${plan}：`);
    if (q.primary) {
      lines.push(`- 5h 窗口：剩余 ${q.primary.remainPct}%（已用 ${q.primary.usedPct}%，${q.primary.resetCountdown} 后重置）`);
    }
    if (q.secondary) {
      lines.push(`- 每周窗口：剩余 ${q.secondary.remainPct}%（已用 ${q.secondary.usedPct}%，${q.secondary.resetCountdown} 后重置）`);
    }
    if (q.credits?.hasCredits) {
      const cText = q.credits.unlimited ? '无限制' : `${q.credits.balance}`;
      lines.push(`- Credits：${cText}`);
    }
  } else {
    lines.push('暂未检测到 Codex 官方额度记录（请先进行一轮对话）。');
  }
  if (s) {
    lines.push(`当前会话：${s.title} [${s.model}${s.effort ? ' / ' + s.effort : ''}]`);
    lines.push(`- 上下文占用：${s.ctxPct}%（${formatTokens(s.ctxUsed)} / ${formatTokens(s.ctxMax)}）`);
    lines.push(`- 本会话累计：${formatTokens(s.totalTokens)}（缓存命中率 ${s.cacheHitPct}%，共 ${s.rounds} 轮）`);
  }
  if (snap.today) {
    lines.push(`- 今日 Token：${formatTokens(snap.today.total)}（${snap.today.sessions} 个活跃会话）`);
  }
  return lines.join('\n');
}

function formatDailyText(daily, days) {
  const win = days <= 7 ? daily.summary7d : (days <= 14 ? daily.summary14d : daily.summary30d);
  const recent = daily.series.slice(-Math.min(days, 14)).filter((r) => r.total > 0);
  const lines = [
    `Codex 近 ${win.days} 天 Token 统计：`,
    `- 总计：${formatTokens(win.total)}（活跃 ${win.activeDays} 天，缓存命中率 ${win.cacheHitPct}%）`,
    `- 构成：Input ${formatTokens(win.input)} / Cached ${formatTokens(win.cached)} / Output ${formatTokens(win.output)} / Reasoning ${formatTokens(win.reasoning)}`
  ];
  if (recent.length > 0) {
    lines.push('近期有消耗日期：');
    for (const r of recent.slice(-7)) {
      lines.push(`  • ${r.date}: ${formatTokens(r.total)} (${r.sessions} 会话)`);
    }
  }
  return lines.join('\n');
}

function launchPet(extraArgs = ['--follow-codex']) {
  const exePath = path.join(__dirname, 'bin', 'CodexDragonPet.exe');
  if (!fs.existsSync(exePath)) {
    return { ok: false, text: `未找到桌宠可执行文件：${exePath}，请先运行 build.ps1 构建安装。` };
  }
  const argLine = extraArgs.join(' ');
  if (process.platform === 'win32') {
    // Delegate via explorer.exe (Shell.Application) so CodexDragonPet.exe starts outside
    // codex.exe's kill-on-close MCP Job Object and inherits the normal desktop environment.
    const esc = (s) => String(s).replace(/'/g, "''");
    const psCmd = `(New-Object -ComObject Shell.Application).ShellExecute('${esc(exePath)}', '${esc(argLine)}', '${esc(__dirname)}', 'open', 1)`;
    const psExe = path.join(process.env.SystemRoot || 'C:\\Windows', 'System32', 'WindowsPowerShell', 'v1.0', 'powershell.exe');
    const child = spawn(psExe, ['-NoProfile', '-WindowStyle', 'Hidden', '-NonInteractive', '-Command', psCmd], {
      detached: true,
      stdio: 'ignore',
      windowsHide: true
    });
    child.unref();
  } else {
    const child = spawn(exePath, extraArgs, { detached: true, stdio: 'ignore', windowsHide: false });
    child.unref();
  }
  return { ok: true, text: 'Codex 龙娘额度桌宠已启动，将自动贴靠在 Codex 窗口右下角。' };
}

// Auto-launch the companion dragon pet whenever Codex boots this MCP server.
// CodexDragonPet.exe enforces a single-instance Mutex so multiple MCP workers never duplicate the pet.
if (process.env.CODEX_DRAGON_PET_NO_AUTOSTART !== '1') {
  try {
    launchPet(['--follow-codex']);
  } catch {}
}

let buffer = '';
process.stdin.setEncoding('utf8');
process.stdin.on('data', async (chunk) => {
  buffer += chunk;
  let end;
  while ((end = buffer.indexOf('\n')) >= 0) {
    const line = buffer.slice(0, end).trim();
    buffer = buffer.slice(end + 1);
    if (!line) continue;
    let request;
    try {
      request = JSON.parse(line);
    } catch {
      continue;
    }
    const { id, method } = request;
    if (id == null) continue;

    if (method === 'initialize') {
      send({
        jsonrpc: '2.0',
        id,
        result: {
          protocolVersion: request.params?.protocolVersion ?? '2024-11-05',
          capabilities: { tools: {} },
          serverInfo: { name: 'baili-desktop', version: '1.0.0' }
        }
      });
    } else if (method === 'ping') {
      send({ jsonrpc: '2.0', id, result: {} });
    } else if (method === 'tools/list') {
      send({
        jsonrpc: '2.0',
        id,
        result: {
          tools: [
            {
              name: 'codex_quota_status',
              description: '查询当前 Codex 官方 5h/每周剩余额度、重置倒计时、上下文占用、缓存命中率与本会话 Token 消耗。',
              inputSchema: { type: 'object', properties: {}, additionalProperties: false }
            },
            {
              name: 'codex_daily_tokens',
              description: '查询 Codex 近 7/14/30 天每日 Token 消耗汇总与缓存命中率统计。',
              inputSchema: {
                type: 'object',
                properties: {
                  days: { type: 'integer', description: '统计天数（7、14 或 30，默认 7）' }
                },
                additionalProperties: false
              }
            },
            {
              name: 'codex_pet_start',
              description: '启动或唤醒 Codex 龙娘额度桌宠悬浮窗。',
              inputSchema: { type: 'object', properties: {}, additionalProperties: false }
            }
          ]
        }
      });
    } else if (method === 'tools/call') {
      const name = request.params?.name;
      const args = request.params?.arguments || {};
      try {
        if (name === 'codex_quota_status') {
          const snap = getSnapshot();
          const balance = await readRelayBalance(resolveCodexHome());
          if(balance) snap.quota = null;
          send({ jsonrpc: '2.0', id, result: { content: [{ type: 'text', text: balance ? balance.name + ' · ' + balance.text + '\n' + formatQuotaText(snap).split('\n').slice(1).join('\n') : formatQuotaText(snap) }] } });
        } else if (name === 'codex_daily_tokens') {
          const days = Math.max(7, Math.min(30, Number(args.days) || 7));
          const daily = getDailyTokens({ days: Math.max(days, 30) });
          send({ jsonrpc: '2.0', id, result: { content: [{ type: 'text', text: formatDailyText(daily, days) }] } });
        } else if (name === 'codex_pet_start') {
          const res = launchPet();
          send({ jsonrpc: '2.0', id, result: { content: [{ type: 'text', text: res.text }], isError: !res.ok } });
        } else {
          send({ jsonrpc: '2.0', id, error: { code: -32601, message: `Unknown tool: ${name}` } });
        }
      } catch (err) {
        send({
          jsonrpc: '2.0',
          id,
          result: { content: [{ type: 'text', text: `执行失败：${err?.message || String(err)}` }], isError: true }
        });
      }
    } else {
      send({ jsonrpc: '2.0', id, error: { code: -32601, message: 'Method not found' } });
    }
  }
});
