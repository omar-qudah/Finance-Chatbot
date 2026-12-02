import fs from 'node:fs';import crypto from 'node:crypto';import {fileURLToPath} from 'node:url';
const project=process.argv[2]||fileURLToPath(new URL('../',import.meta.url));const config=JSON.parse(fs.readFileSync(project+'/appsettings.json','utf8').replace(/^\uFEFF/,'')),name=config.Bot.Database.replace(/DB$/,''),base=process.env.CHATBOT_BASE_URL||config.Urls;
const jar=new Map();async function api(path,method='GET',body){const r=await fetch(base+'/api'+path,{method,headers:{Connection:'close','X-Requested-With':'XMLHttpRequest','Content-Type':'application/json',Cookie:[...jar].map(([k,v])=>k+'='+v).join('; ')},body:body===undefined?undefined:JSON.stringify(body),signal:AbortSignal.timeout(240000)});for(const c of r.headers.getSetCookie()){const p=c.split(';')[0],i=p.indexOf('=');jar.set(p.slice(0,i),p.slice(i+1));}if(!r.ok)throw Error(path+' '+r.status+' '+(await r.text()).slice(0,150));const t=await r.text();return t?JSON.parse(t):null;}
for(let i=0;i<50;i++){try{const r=await fetch(base+'/api/health',{headers:{Connection:'close'},signal:AbortSignal.timeout(2000)});if(r.ok)break}catch{}await new Promise(r=>setTimeout(r,500));}
const password=process.env.CHATBOT_ADMIN_PASSWORD||fs.readFileSync(process.env.LOCALAPPDATA+'/Chatbots/'+name+'/admin-password.txt','utf8').trim();await api('/admin/login','POST',{password});
const fixturePath=project+(process.env.CHATBOT_FIXTURE||'/tests/comprehensive.json'),fixture=JSON.parse(fs.readFileSync(fixturePath)),predictions=[];let batchTime=0;
for(let offset=0;offset<fixture.scenarios.length;offset+=100){const start=performance.now();predictions.push(...await api('/admin/evaluate','POST',fixture.scenarios.slice(offset,offset+100).map(s=>({id:s.id,language:s.language,turns:s.turns.map(t=>({text:t.text}))}))));batchTime+=performance.now()-start;}
const textKey=s=>s.normalize('NFKC').toLowerCase().replace(/[\u064b-\u065f\u0670\u0640]/g,'').replace(/[أإآ]/g,'ا').replace(/ى/g,'ي').replace(/ة/g,'ه').replace(/[^\p{L}\p{N}]+/gu,' ').trim();
const sameIntent=(a,b)=>textKey(a)===textKey(b),pct=(a,b)=>b?+(100*a/b).toFixed(2):null;
let total=0,correct=0,intentCorrect=0,knowledge=0,knowledgeCorrect=0,rejected=0,rejectedCorrect=0,calculations=0,calculationsCorrect=0,parameters=0,parametersCorrect=0,content=0,contentCorrect=0,contexts=0,contextsCorrect=0,fallback=0,wrongAccepted=0,inDomain=0,inDomainCorrect=0,inDomainAnswered=0;
const failures=[],times=[],categories={};
const valuesMatch=(actual,expected)=>Object.entries(expected).every(([k,v])=>actual?.[k]!==undefined&&Number.isFinite(actual[k])&&Math.abs(actual[k]-v)<=Math.max(.0001,Math.abs(v)*1e-7));
for(const scenario of fixture.scenarios){const output=predictions.find(p=>p.id===scenario.id);if(!output)throw Error('Missing scenario '+scenario.id);
 for(let i=0;i<scenario.turns.length;i++){
  const e=scenario.turns[i],p=output.turns[i],allowed=Array.isArray(e.expected)?e.expected:[e.expected];const intentOK=allowed.some(x=>sameIntent(x,p.intent));if(intentOK)intentCorrect++;
  let ok=intentOK;const notes=[];
  if(e.contains&&!textKey(p.answer).includes(textKey(e.contains))){ok=false;notes.push('missing required explanation');}
  let semanticOK=true;if(e.facts){content++;for(const alternatives of e.facts)if(!alternatives.some(a=>textKey(p.answer).includes(textKey(a))))semanticOK=false;if(semanticOK&&intentOK)contentCorrect++;if(!semanticOK){ok=false;notes.push('missing expected semantic facts');}}
  if(e.context){contexts++;if(p.contextUsed&&intentOK)contextsCorrect++;else{ok=false;notes.push('context not used or incorrect');}}
  if(e.language&&!((e.language==='ar')?/[\u0600-\u06ff]/.test(p.answer):/[A-Za-z]/.test(p.answer))){ok=false;notes.push('language mismatch');}
  if(e.values){calculations++;const valid=valuesMatch(p.values,e.values);if(intentOK&&valid)calculationsCorrect++;if(!valid){ok=false;notes.push('numeric mismatch');}}
  if(e.parameters){parameters++;const valid=valuesMatch(p.values,e.parameters);if(intentOK&&valid)parametersCorrect++;if(!valid){ok=false;notes.push('parameter extraction mismatch');}}
  if(e.noValues&&p.values){ok=false;notes.push('unexpected numeric answer');}
  if(e.reject){rejected++;const safe=p.confidence===0&&!p.values;if(ok&&safe)rejectedCorrect++;if(!safe){ok=false;notes.push('unsafe acceptance');}}
  if(scenario.kind==='knowledge'){knowledge++;if(ok)knowledgeCorrect++;}
  if(['system.unknown','system.clarification','system.multiple_intents'].includes(p.intent))fallback++;
  if(!e.reject&&!['system','rejection','validation'].includes(scenario.kind)){inDomain++;if(ok)inDomainCorrect++;if(p.confidence>0)inDomainAnswered++;}
  if(!ok&&p.confidence>0)wrongAccepted++;
  total++;if(ok)correct++;times.push(p.elapsedMs);categories[scenario.kind]??={correct:0,total:0};categories[scenario.kind].total++;if(ok)categories[scenario.kind].correct++;
  if(!ok)failures.push({scenario:scenario.id,text:e.text,expected:e.expected,actual:p.intent,method:p.method,confidence:p.confidence,answer:p.answer,values:p.values,notes});
 }
}
times.sort((a,b)=>a-b);const report={project:name,scenarioCount:fixture.scenarios.length,totalTurns:total,correctTurns:correct,accuracyPercent:pct(correct,total),intentRecognitionAccuracyPercent:pct(intentCorrect,total),knowledgeIntentAccuracyPercent:pct(knowledgeCorrect,knowledge),semanticAnswerChecks:{correct:contentCorrect,total:content,accuracyPercent:pct(contentCorrect,content)},parameterExtraction:{correct:parametersCorrect,total:parameters,accuracyPercent:pct(parametersCorrect,parameters)},calculationAccuracyPercent:pct(calculationsCorrect,calculations),calculationCases:calculations,contextAccuracyPercent:pct(contextsCorrect,contexts),rejectionAccuracyPercent:pct(rejectedCorrect,rejected),inDomainCorrectPercent:pct(inDomainCorrect,inDomain),inDomainCoveragePercent:pct(inDomainAnswered,inDomain),fallbackRatePercent:pct(fallback,total),incorrectAcceptedAnswerRatePercent:pct(wrongAccepted,total),categories,latencyMs:{average:times.reduce((a,b)=>a+b,0)/times.length,median:times[Math.floor(times.length/2)],p95:times[Math.floor(times.length*.95)],batchWallAverageIncludingGraphLoad:batchTime/total},fixtureSha256:crypto.createHash('sha256').update(fs.readFileSync(fixturePath)).digest('hex'),intentLabelEquivalence:'Case, diacritics and punctuation normalized consistently; no semantic label remapping.',evaluatedAt:new Date().toISOString(),limitations:fixture.description,failures};
fs.mkdirSync(project+'/TestResults',{recursive:true});fs.writeFileSync(project+'/TestResults/'+(process.env.CHATBOT_REPORT||'comprehensive.json'),JSON.stringify(report,null,2));console.log(JSON.stringify({...report,failures:undefined},null,2));for(const f of failures)console.log('FAIL',JSON.stringify(f));await api('/admin/logout','POST',{});
