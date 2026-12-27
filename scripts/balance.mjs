import fs from 'node:fs/promises';
import path from 'node:path';
function number(x) {
  if (typeof x === 'string' && x.trim()) x = Number(x);
  return Number.isFinite(x) ? x : null;
}
export function normalizeBalance(d) {
  const limited = d?.quota?.remaining != null;
  const amount = number(limited ? d.quota.remaining : d?.balance ?? d?.remaining ?? d?.data?.balance);
  const limit = limited ? number(d.quota.limit) : null;
  const cost = number(d?.usage?.today?.actual_cost);
  const unit = d?.quota?.unit ?? d?.unit ?? '';
  const currency = unit === 'USD' ? '$' : unit === 'CNY' ? '¥' : '';
  if (d?.isValid === false || amount == null)
    return {status:'invalid_response', text:'未返回有效余额'};
  return {status:'ok', text:currency+amount.toFixed(2),
    today:cost == null ? null : currency+cost.toFixed(4),
    percent:limit>0 ? Math.max(0,Math.min(100,100*amount/limit)) : null};
}
export async function readRelayBalance(home, {fetchImpl=fetch,env=process.env}={}) {
  const cfg=await fs.readFile(path.join(home,'config.toml'),'utf8').catch(()=> '');
  const name=/^\s*model_provider\s*=\s*["']([\w-]+)["']/m.exec(cfg)?.[1];
  if (!name || name==='openai') return null;
  const state=(status,text)=>({name,status,text,checkedAt:Date.now()});
  if (env.BAILI_PROVIDER!==name || !env.BAILI_USAGE_URL || !env.BAILI_USAGE_KEY)
    return state('disabled','未启用 · 仅本地统计');
  try {
    const url=new URL(env.BAILI_USAGE_URL);
    if(url.protocol!=='https:' || url.username || url.password || url.search || url.hash)
      return state('invalid','请检查 HTTPS 地址');
    const response=await fetchImpl(url,{
      headers:{Authorization:'Bearer '+env.BAILI_USAGE_KEY},redirect:'error',
      signal:AbortSignal.timeout(8000)
    });
    if(!response.ok) return state('error','查询失败 '+response.status);
    return {name,checkedAt:Date.now(),...normalizeBalance(await response.json())};
  } catch {return state('error','暂时无法查询');}
}
