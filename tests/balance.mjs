import {readRelayBalance,normalizeBalance} from '../scripts/balance.mjs';
import assert from 'node:assert/strict';
import fs from 'node:fs/promises';
import os from 'node:os';
import path from 'node:path';
const home=await fs.mkdtemp(path.join(os.tmpdir(),'baili-check-'));
try {
 await fs.writeFile(path.join(home,'config.toml'),'model_provider="demo"');
 const env={BAILI_PROVIDER:'demo',BAILI_USAGE_URL:'https://example.org/v1/usage',BAILI_USAGE_KEY:'fixture'};
 let calls=0;
 const query=()=>readRelayBalance(home,{env,fetchImpl:async(url,opts)=>{
   calls++;
   assert.equal(url.href,env.BAILI_USAGE_URL);
   assert.equal(opts.redirect,'error');
   return Response.json({quota:{remaining:0,limit:10},usage:{today:{actual_cost:0.021}}});
 }});
 const r=await query();
 assert.equal(r.percent,0);assert.equal(r.today,'0.0210');
 assert.equal(normalizeBalance({balance:null}).status,'invalid_response');
 env.BAILI_PROVIDER='other';
 assert.equal((await query()).status,'disabled');
 env.BAILI_PROVIDER='demo';env.BAILI_USAGE_URL='http://example.org/';
 assert.equal((await query()).status,'invalid');
 assert.equal(calls,1);
 console.log('Balance checks passed');
} finally {await fs.rm(home,{recursive:true,force:true});}
