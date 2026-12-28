// https://github.com/Ikaleio/dubias MIT, lmfpd-sdk 0.4.0
// Reference data: faad7e4c3a79715b81864e075ca0a0aa17c3681a
import {loadDetector,generateChallenges} from './sdk.mjs'
import {readFileSync} from 'node:fs'
const detector=await loadDetector({source:import.meta.dirname})
const input=JSON.parse(readFileSync(0,'utf8'))
function report(outputs){
  if(!outputs.length)return '没有收到回答，无法分析。'
  const a=detector.analyze(outputs)
  if(a.decision==='not_model')return '数字序列不符合模型样本特征，无法匹配。'
  if(!a.results.length || a.decision==='unscorable')return '有效数字不足，无法匹配。'
  const top=a.results.slice(0,3).map(x=>x.display_name).join('  >  ')
  const note=a.decision==='partial'?'样本不足，仅供参考':a.probability==null?'无校准概率':'首选在库内的概率 '+(100*a.probability).toFixed(1)+'%'
  return '有效样本 '+a.used_outputs+'/3 · '+note+'\n最接近的候选：'+top
}
console.log(JSON.stringify(typeof input==='number'?
  Array.from({length:input},()=>generateChallenges(3)).flat():
  input.map(report)))
