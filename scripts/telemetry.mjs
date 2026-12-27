import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';

export function resolveCodexHome(overrideDir) {
  if (overrideDir) return path.resolve(overrideDir);
  if (process.env.CODEX_HOME && process.env.CODEX_HOME.trim()) {
    return path.resolve(process.env.CODEX_HOME.trim());
  }
  return path.join(os.homedir(), '.codex');
}

export function resolveDataDir(codexHome) {
  return path.join(codexHome, 'baili-desktop');
}

function safeReadText(filePath) {
  try {
    return fs.readFileSync(filePath, 'utf8');
  } catch {
    return '';
  }
}

function readJsonSafe(filePath, fallback) {
  try {
    if (!fs.existsSync(filePath)) return fallback;
    const parsed = JSON.parse(fs.readFileSync(filePath, 'utf8'));
    return parsed ?? fallback;
  } catch {
    return fallback;
  }
}

function writeJsonAtomic(filePath, data) {
  try {
    fs.mkdirSync(path.dirname(filePath), { recursive: true });
    const tmp = `${filePath}.${process.pid}.${Date.now()}.tmp`;
    fs.writeFileSync(tmp, JSON.stringify(data, null, 2) + '\n', 'utf8');
    fs.renameSync(tmp, filePath);
  } catch {}
}

function walkJsonlFiles(dirPath, out = []) {
  if (!dirPath || !fs.existsSync(dirPath)) return out;
  let entries;
  try {
    entries = fs.readdirSync(dirPath, { withFileTypes: true });
  } catch {
    return out;
  }
  for (const ent of entries) {
    const full = path.join(dirPath, ent.name);
    if (ent.isDirectory()) {
      walkJsonlFiles(full, out);
    } else if (ent.isFile() && ent.name.toLowerCase().endsWith('.jsonl')) {
      try {
        const st = fs.statSync(full);
        out.push({ path: full, size: st.size, mtimeMs: Math.round(st.mtimeMs) });
      } catch {}
    }
  }
  return out;
}

export function listSessionFiles(codexHome) {
  const files = [];
  walkJsonlFiles(path.join(codexHome, 'sessions'), files);
  walkJsonlFiles(path.join(codexHome, 'archived_sessions'), files);
  files.sort((a, b) => b.mtimeMs - a.mtimeMs);
  return files;
}

function loadSessionIndexMap(codexHome) {
  const map = new Map();
  const idxPath = path.join(codexHome, 'session_index.jsonl');
  const text = safeReadText(idxPath);
  if (!text) return map;
  for (const line of text.split(/\r?\n/)) {
    const s = line.trim();
    if (!s) continue;
    try {
      const obj = JSON.parse(s);
      if (obj && obj.id) {
        map.set(String(obj.id), {
          threadName: String(obj.thread_name || ''),
          updatedAt: String(obj.updated_at || '')
        });
      }
    } catch {}
  }
  return map;
}

function readDefaultModelFromConfig(codexHome) {
  const text = safeReadText(path.join(codexHome, 'config.toml'));
  const m = text.match(/^\s*model\s*=\s*["']([^"']+)["']/m);
  return m ? m[1] : '';
}

function toLocalDateKey(tsMs) {
  const d = new Date(tsMs);
  const y = d.getFullYear();
  const m = String(d.getMonth() + 1).padStart(2, '0');
  const day = String(d.getDate()).padStart(2, '0');
  return `${y}-${m}-${day}`;
}

function normalizeResetMs(rawReset) {
  const n = Number(rawReset);
  if (!Number.isFinite(n) || n <= 0) return 0;
  return n < 1e12 ? Math.round(n * 1000) : Math.round(n);
}

export function formatCountdown(targetMs, nowMs = Date.now()) {
  if (!targetMs || targetMs <= nowMs) return '即将重置';
  const sec = Math.max(0, Math.floor((targetMs - nowMs) / 1000));
  const days = Math.floor(sec / 86400);
  const hours = Math.floor((sec % 86400) / 3600);
  const mins = Math.floor((sec % 3600) / 60);
  if (days > 0) return `${days}d${hours}h`;
  if (hours > 0) return `${hours}h${mins}m`;
  return `${Math.max(1, mins)}m`;
}

export function formatTokens(n) {
  const v = Number(n) || 0;
  if (v >= 1e9) return `${(v / 1e9).toFixed(2)}B`;
  if (v >= 1e6) return `${(v / 1e6).toFixed(2)}M`;
  if (v >= 1e3) return `${(v / 1e3).toFixed(1)}K`;
  return `${Math.round(v)}`;
}

function normalizeWindowBucket(raw, nowMs) {
  if (!raw || typeof raw !== 'object') return null;
  const usedPct = Math.max(0, Math.min(100, Number(raw.used_percent) || 0));
  const remainPct = Math.max(0, Math.min(100, Math.round((100 - usedPct) * 10) / 10));
  const windowMinutes = Number(raw.window_minutes) || 0;
  const resetsAtMs = normalizeResetMs(raw.resets_at);
  return {
    usedPct: Math.round(usedPct * 10) / 10,
    remainPct,
    windowMinutes,
    resetsAtMs,
    resetCountdown: resetsAtMs ? formatCountdown(resetsAtMs, nowMs) : ''
  };
}

function normalizeRateLimits(raw, fetchedAtMs, nowMs) {
  if (!raw || typeof raw !== 'object') return null;
  const primary = normalizeWindowBucket(raw.primary, nowMs);
  const secondary = normalizeWindowBucket(raw.secondary, nowMs);
  const credits = raw.credits && typeof raw.credits === 'object'
    ? {
        hasCredits: Boolean(raw.credits.has_credits),
        unlimited: Boolean(raw.credits.unlimited),
        balance: String(raw.credits.balance ?? '0')
      }
    : { hasCredits: false, unlimited: false, balance: '0' };
  return {
    limitId: String(raw.limit_id || 'codex'),
    planType: String(raw.plan_type || ''),
    primary,
    secondary,
    credits,
    fetchedAtMs: fetchedAtMs || 0
  };
}

const recent = new Map();
export function parseRolloutFile(fileInfo, nowMs = Date.now()) {
  const prior = recent.get(fileInfo.path);
  if (prior && prior.size === fileInfo.size && prior.mtimeMs === fileInfo.mtimeMs)
    return {...prior, isThinking:prior.isThinking && nowMs-fileInfo.mtimeMs <= 45000};
  const result = parseFile(fileInfo,nowMs);
  if(result.lastEventMs) {
    if(recent.size>=32) recent.delete(recent.keys().next().value);
    recent.set(fileInfo.path,result);
  }
  return result;
}
function parseFile(fileInfo, nowMs) {
  const text = safeReadText(fileInfo.path);
  const res = {
    path: fileInfo.path,
    size: fileInfo.size,
    mtimeMs: fileInfo.mtimeMs,
    id: '',
    cwd: '',
    projectName: '',
    cliVersion: '',
    model: '',
    effort: '',
    rounds: 0,
    steps: 0,
    isThinking: false,
    lastEventType: '',
    lastEventMs: 0,
    lastTaskCompleteMs: 0,
    totalTokens: 0,
    inputTokens: 0,
    cachedInputTokens: 0,
    cacheWriteInputTokens: 0,
    outputTokens: 0,
    reasoningOutputTokens: 0,
    ctxUsed: 0,
    ctxMax: 0,
    ctxPct: 0,
    cacheHitPct: 0,
    rawRateLimits: null,
    rateLimitsTsMs: 0,
    daily: {}
  };

  if (!text) return res;

  let prevTotals = {
    input: 0,
    cached: 0,
    cacheWrite: 0,
    output: 0,
    reasoning: 0,
    total: 0
  };

  for (const line of text.split(/\r?\n/)) {
    const s = line.trim();
    if (!s) continue;
    let obj;
    try {
      obj = JSON.parse(s);
    } catch {
      continue;
    }

    const tsMs = obj.timestamp ? Date.parse(obj.timestamp) : NaN;
    const validTsMs = Number.isFinite(tsMs) ? tsMs : fileInfo.mtimeMs;
    const t = obj.type;
    const pl = obj.payload;

    if (t === 'session_meta' && pl && typeof pl === 'object') {
      if (pl.id) res.id = String(pl.id);
      if (pl.cwd) {
        res.cwd = String(pl.cwd);
        res.projectName = path.basename(res.cwd) || res.cwd;
      }
      if (pl.cli_version) res.cliVersion = String(pl.cli_version);
    } else if (t === 'turn_context' && pl && typeof pl === 'object') {
      if (pl.model) res.model = String(pl.model);
      if (pl.effort) res.effort = String(pl.effort);
      if (pl.cwd) {
        res.cwd = String(pl.cwd);
        res.projectName = path.basename(res.cwd) || res.cwd;
      }
    } else if (t === 'response_item') {
      res.steps += 1;
      res.lastEventMs = validTsMs;
    } else if (t === 'event_msg' && pl && typeof pl === 'object') {
      const pt = String(pl.type || '');
      res.lastEventType = pt;
      res.lastEventMs = validTsMs;

      if (pt === 'task_started') {
        res.rounds += 1;
        res.isThinking = true;
      } else if (pt === 'task_complete' || pt === 'turn_aborted') {
        res.isThinking = false;
        res.lastTaskCompleteMs = validTsMs;
      } else if (pt === 'token_count') {
        if (pl.rate_limits && typeof pl.rate_limits === 'object') {
          res.rawRateLimits = pl.rate_limits;
          res.rateLimitsTsMs = validTsMs;
        }
        const info = pl.info;
        if (info && typeof info === 'object') {
          const tot = info.total_token_usage;
          const last = info.last_token_usage;
          if (Number.isFinite(Number(info.model_context_window)) && Number(info.model_context_window) > 0) {
            res.ctxMax = Number(info.model_context_window);
          }
          if (tot && typeof tot === 'object') {
            const cur = {
              input: Number(tot.input_tokens) || 0,
              cached: Number(tot.cached_input_tokens) || 0,
              cacheWrite: Number(tot.cache_write_input_tokens) || 0,
              output: Number(tot.output_tokens) || 0,
              reasoning: Number(tot.reasoning_output_tokens) || 0,
              total: Number(tot.total_tokens) || 0
            };

            const dInput = Math.max(0, cur.input - prevTotals.input);
            const dCached = Math.max(0, cur.cached - prevTotals.cached);
            const dOutput = Math.max(0, cur.output - prevTotals.output);
            const dReasoning = Math.max(0, cur.reasoning - prevTotals.reasoning);
            const dTotal = Math.max(0, cur.total - prevTotals.total);

            if (cur.total !== prevTotals.total && Number.isFinite(tsMs)) {
              const day = toLocalDateKey(tsMs);
              const input = Number(last?.input_tokens ?? dInput);
              const output = Number(last?.output_tokens ?? dOutput);
              (res.daily[day] ??= []).push({
                key: [obj.timestamp,cur.total,last?.total_tokens].join('/'),
                hour:new Date(tsMs).getHours(), input, output,
                total:input+output,
                cached:Number(last?.cached_input_tokens ?? dCached),
                reasoning:Number(last?.reasoning_output_tokens ?? dReasoning)
              });
            }
            prevTotals = cur;

            res.inputTokens = cur.input;
            res.cachedInputTokens = cur.cached;
            res.cacheWriteInputTokens = cur.cacheWrite;
            res.outputTokens = cur.output;
            res.reasoningOutputTokens = cur.reasoning;
            res.totalTokens = cur.total;
          }
          if (last && typeof last === 'object') {
            const lastIn = Number(last.input_tokens) || 0;
            if (lastIn > 0) res.ctxUsed = lastIn;
          }
        }
      }
    }
  }

  // Guard stale thinking flag when file hasn't been touched for > 45s
  if (res.isThinking && nowMs - fileInfo.mtimeMs > 45000) {
    res.isThinking = false;
  }

  if (res.ctxMax > 0 && res.ctxUsed > 0) {
    res.ctxPct = Math.min(100, Math.round((res.ctxUsed / res.ctxMax) * 1000) / 10);
  }
  if (res.inputTokens > 0) {
    res.cacheHitPct = Math.min(100, Math.round((res.cachedInputTokens / res.inputTokens) * 1000) / 10);
  }
  if (!res.id) {
    const m = path.basename(fileInfo.path).match(/([0-9a-f]{8}-[0-9a-f-]{27})/i);
    res.id = m ? m[1] : path.basename(fileInfo.path, '.jsonl');
  }
  return res;
}

export function getDailyTokens(options = {}) {
  const codexHome = resolveCodexHome(options.codexHome);
  let days = Math.max(7, Math.min(365, Number(options.days) || 126));
  const nowMs = Number(options.nowMs) || Date.now();
  const tzOffsetMin = new Date(nowMs).getTimezoneOffset();
  const cachePath = path.join(resolveDataDir(codexHome), 'daily_cache.json');

  const cache = readJsonSafe(cachePath, { version: 2, tzOffsetMin, entries: {} });
  const validCache =
    cache && cache.version === 2 && cache.tzOffsetMin === tzOffsetMin && cache.entries && typeof cache.entries === 'object'
      ? cache.entries
      : {};

  const files = listSessionFiles(codexHome);
  const nextEntries = {};
  let cacheDirty = false;

  const aggregated = new Map();
  const seen = new Set();
  const empty = date => ({date,total:0,input:0,cached:0,output:0,reasoning:0,sessions:0});
  const cutoff = new Date(nowMs);
  cutoff.setDate(cutoff.getDate()-days+1);
  const minimum = options.all ? '' : toLocalDateKey(cutoff.getTime());

  for (const fi of files) {
    const cached = validCache[fi.path];
    let dailyMap;
    if (cached && cached.size === fi.size && cached.mtimeMs === fi.mtimeMs && cached.daily) {
      dailyMap = cached.daily;
      nextEntries[fi.path] = cached;
    } else {
      const parsed = parseRolloutFile(fi, nowMs);
      dailyMap = parsed.daily;
      nextEntries[fi.path] = { size: fi.size, mtimeMs: fi.mtimeMs, daily: dailyMap };
      cacheDirty = true;
    }

    for (const [day, events] of Object.entries(dailyMap)) {
      if (day < minimum) continue;
      const acc = aggregated.get(day) ?? {...empty(day),hours:{}};
      const touched = new Set();
      for (const event of events) {
        if (seen.has(event.key)) continue;
        seen.add(event.key);
        const hour = acc.hours[event.hour] ??= empty(String(event.hour));
        for (const field of ['total','input','cached','output','reasoning']) {
          acc[field] += event[field];
          hour[field] += event[field];
        }
        if(!touched.has(event.hour)) hour.sessions++;
        touched.add(event.hour);
      }
      if (touched.size) { acc.sessions++; aggregated.set(day,acc); }
    }
  }

  if (Object.keys(validCache).length !== Object.keys(nextEntries).length) {
    cacheDirty = true;
  }
  if (cacheDirty && options.persistCache !== false) {
    writeJsonAtomic(cachePath, { version: 2, tzOffsetMin, savedAtMs: nowMs, entries: nextEntries });
  }

  const series = [];
  const today = new Date(nowMs);
  today.setHours(12, 0, 0, 0);
  if (options.all) {
    const end=toLocalDateKey(nowMs);
    const start=[...aggregated.keys()].sort()[0] || end;
    days=Math.max(1,1+(Date.parse(end)-Date.parse(start))/86400000);
  }
  for (let i = days - 1; i >= 0; i--) {
    const d = new Date(today); d.setDate(today.getDate()-i);
    const key = toLocalDateKey(d.getTime());
    const row = aggregated.get(key) || {
      date: key,
      total: 0,
      input: 0,
      cached: 0,
      output: 0,
      reasoning: 0,
      sessions: 0
    };
    series.push(row);
  }

  const sumWindow = (n) => {
    const slice = series.slice(-n);
    const out = { days: n, total: 0, input: 0, cached: 0, output: 0, reasoning: 0, activeDays: 0, cacheHitPct: 0 };
    for (const r of slice) {
      out.total += r.total;
      out.input += r.input;
      out.cached += r.cached;
      out.output += r.output;
      out.reasoning += r.reasoning;
      if (r.total > 0) out.activeDays += 1;
    }
    if (out.input > 0) {
      out.cacheHitPct = Math.min(100, Math.round((out.cached / out.input) * 1000) / 10);
    }
    return out;
  };

  const todayRow = series[series.length - 1] || { date: toLocalDateKey(nowMs), total: 0, input: 0, cached: 0, output: 0, reasoning: 0, sessions: 0 };
  return {
    ok: true,
    days,
    today: todayRow,
    summary7d: sumWindow(7),
    summary14d: sumWindow(14),
    summary30d: sumWindow(30),
    series
  };
}

export function getSnapshot(options = {}) {
  const codexHome = resolveCodexHome(options.codexHome);
  const nowMs = Number(options.nowMs) || Date.now();
  const files = listSessionFiles(codexHome);
  const indexMap = loadSessionIndexMap(codexHome);
  const defaultModel = readDefaultModelFromConfig(codexHome);

  let active = null;
  let latestRateLimits = null;
  let latestRateLimitsTs = 0;

  const recentSessions = [];
  const limit = Math.min(files.length, 10);
  for (let i = 0; i < limit; i++) {
    const parsed = parseRolloutFile(files[i], nowMs);
    const meta = indexMap.get(parsed.id);
    const title = (meta && meta.threadName) || parsed.projectName || parsed.id.slice(0, 8);
    if (!active) {
      active = { ...parsed, title };
    }
    if (!latestRateLimits && parsed.rawRateLimits) {
      latestRateLimits = parsed.rawRateLimits;
      latestRateLimitsTs = parsed.rateLimitsTsMs;
    }
    recentSessions.push({
      id: parsed.id,
      title,
      projectName: parsed.projectName || 'General',
      model: parsed.model || defaultModel,
      totalTokens: parsed.totalTokens,
      ctxPct: parsed.ctxPct,
      cacheHitPct: parsed.cacheHitPct,
      rounds: parsed.rounds,
      isThinking: parsed.isThinking,
      mtimeMs: parsed.mtimeMs
    });
  }

  const quota = normalizeRateLimits(latestRateLimits, latestRateLimitsTs, nowMs);
  const daily = getDailyTokens({ codexHome, days: 7, nowMs, persistCache: options.persistCache });
  const latestActMs = active ? Math.max(active.mtimeMs || 0, active.lastEventMs || 0) : 0;
  const idleMinutes = active ? Math.max(0, Math.round((nowMs - latestActMs) / 60000)) : 999;

  return {
    ok: true,
    ts: nowMs,
    codexHome,
    hasSessions: files.length > 0,
    idleMinutes,
    session: active
      ? {
          id: active.id,
          title: active.title,
          projectName: active.projectName || 'General',
          cwd: active.cwd,
          cliVersion: active.cliVersion,
          model: active.model || defaultModel || 'Codex',
          effort: active.effort,
          rounds: active.rounds,
          steps: active.steps,
          isThinking: active.isThinking,
          lastEventType: active.lastEventType,
          lastEventMs: active.lastEventMs,
          lastTaskCompleteMs: active.lastTaskCompleteMs,
          totalTokens: active.totalTokens,
          inputTokens: active.inputTokens,
          cachedInputTokens: active.cachedInputTokens,
          outputTokens: active.outputTokens,
          reasoningOutputTokens: active.reasoningOutputTokens,
          ctxUsed: active.ctxUsed,
          ctxMax: active.ctxMax,
          ctxPct: active.ctxPct,
          cacheHitPct: active.cacheHitPct,
          mtimeMs: active.mtimeMs
        }
      : null,
    quota,
    today: daily.today,
    recentSessions
  };
}

// CLI entrypoint
if (process.argv[1] && path.resolve(process.argv[1]) === path.resolve(new URL(import.meta.url).pathname.replace(/^\/([A-Za-z]:)/, '$1'))) {
  const cmd = process.argv[2] || 'snapshot';
  let codexHome = '';
  let days = 126;
  for (let i = 3; i < process.argv.length; i++) {
    if (process.argv[i] === '--codex-home' && process.argv[i + 1]) codexHome = process.argv[++i];
    if (process.argv[i] === '--days' && process.argv[i + 1]) days = Number(process.argv[++i]) || 126;
  }
  if (cmd === 'daily') {
    console.log(JSON.stringify(getDailyTokens({ codexHome, days }), null, 2));
  } else {
    console.log(JSON.stringify(getSnapshot({ codexHome }), null, 2));
  }
}
