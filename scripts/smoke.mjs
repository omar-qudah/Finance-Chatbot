import fs from 'node:fs';import assert from 'node:assert/strict';
const root=new URL('../',import.meta.url);const config=JSON.parse(fs.readFileSync(new URL('appsettings.json',root)));const base=process.env.CHATBOT_BASE_URL||config.Urls;const name=config.Bot.Database.replace(/DB$/,'');
const cookies=new Map();let passed=0;
async function request(route,method='GET',body,expected=200,jar=cookies,extra={}){
 const headers={Connection:'close','X-Requested-With':'XMLHttpRequest',...extra};if(body!==undefined)headers['Content-Type']='application/json';if(jar.size)headers.Cookie=[...jar].map(([k,v])=>k+'='+v).join('; ');
 const r=await fetch(base+route,{method,headers,body:body===undefined?undefined:JSON.stringify(body)});for(const cookie of r.headers.getSetCookie()){const [pair]=cookie.split(';');const pos=pair.indexOf('=');jar.set(pair.slice(0,pos),pair.slice(pos+1));}
 const text=await r.text();assert.equal(r.status,expected,method+' '+route+' → '+r.status+' '+text.slice(0,200));if(!text)return null;try{return JSON.parse(text);}catch{return text;}
}
function check(label,fn){assert.ok(fn,label);passed++;console.log('PASS',label);}
const health=await request('/api/health');check('SQL Server connection and at least 300 entries',health.status==='ok'&&health.entries>=300);
const cfg=await request('/api/config');check('English and Arabic data present',cfg.languages.some(l=>l.language==='ar'&&l.count>0)&&cfg.languages.some(l=>l.language==='en'&&l.count>=300));
const html=await request('/');check('Chat HTML served',html.includes('id="composer"'));const adminHtml=await request('/admin.html');check('Admin HTML served',adminHtml.includes('id="question-form"'));
await request('/api/admin/stats','GET',undefined,401);passed++;console.log('PASS admin authentication required');
const foreign=new Map();await request('/api/sessions','POST',{},403,foreign,{Origin:'https://foreign.invalid'});passed++;console.log('PASS foreign-origin mutation rejected');
const testSuffix=Date.now().toString();const testKeyword='smokekeyword'+testSuffix;const testAlternative='smokeverificationquestion'+testSuffix;
const session=await request('/api/sessions','POST',{});
try{
 await request('/api/sessions/'+session.id,'GET',undefined,404,new Map());passed++;console.log('PASS session ownership enforced');
 const suggestions=await request('/api/suggestions?language=en');const q=suggestions[0].text;
 const chat=(message,language='en',categoryId=null)=>request('/api/chat','POST',{sessionId:session.id,message,language,categoryId});
 const exact=await chat(q);check('Sourced answer with bounded rule confidence',exact.confidence>0&&exact.confidence<=1&&exact.source?.url.startsWith('https://'));
 const normalized=await chat(q.toUpperCase().replace('?', '!!!'));check('Normalization handles case and punctuation',normalized.confidence===exact.confidence&&normalized.answer===exact.answer);
 const typo=await chat(config.Bot.Domain==='education'?'algorithn':'diversificatiom');check('Basic spelling tolerance',typo.confidence>=.72&&typo.source);
 const arabic=await chat(config.Bot.Domain==='education'?'ما هي الخوارزمية؟':'ما هي الميزانية الشخصية؟','ar');check('Arabic sourced response',arabic.language==='ar'&&arabic.source&&/[\u0600-\u06ff]/.test(arabic.answer));
 const normalizedArabic=await chat(config.Bot.Domain==='education'?'اشْرَح الخُوارَزمِيَّة':'اشرح الميزانية الشخصية','ar');check('Arabic normalization and intent recognition',normalizedArabic.source&&normalizedArabic.confidence>=.72);
 const unknown='unknown-smoke-'+Date.now();const fallback=await chat(unknown);check('Unknown question uses fallback',fallback.confidence===0&&fallback.source===null);
 if(config.Bot.Domain==='finance'){const sensitive=await chat('What is the current rate today?');check('Current rates are not fabricated',sensitive.method==='time-sensitive'&&sensitive.confidence===0);}
 const history=await request('/api/sessions/'+session.id);check('History persists both message roles and source attribution',history.length>=12&&history.some(m=>m.role==='assistant'&&m.sourceUrl));
 const password=process.env.CHATBOT_ADMIN_PASSWORD||fs.readFileSync(process.env.LOCALAPPDATA+'/Chatbots/'+name+'/admin-password.txt','utf8').trim();await request('/api/admin/login','POST',{password:'invalid-password'},401);await request('/api/admin/login','POST',{password});
 const stats=await request('/api/admin/stats');check('Admin statistics reflect SQL data',stats.questions>=300&&stats.messages>=history.length);
 const unanswered=await request('/api/admin/unanswered');const record=unanswered.find(x=>x.text===unknown);check('Unknown question recorded for review',record);
 await request('/api/admin/unanswered/'+record.id,'PUT',{reviewed:true},204);const reviewed=await request('/api/admin/unanswered');check('Unanswered review saved',reviewed.find(x=>x.id===record.id)?.reviewed);
 const tax=await request('/api/admin/taxonomy');const category=await request('/api/admin/categories','POST',{name:'Smoke '+Date.now(),arabicName:'فحص مؤقت'});let intent,question;
 try{
  intent=await request('/api/admin/intents','POST',{name:'smoke-intent',categoryId:category.id,keywords:[testKeyword]});
  const input={text:'What is smoke verification '+Date.now()+'?',answer:'Temporary verification record.',language:'en',intentId:intent.id,sourceId:tax.sources[0].id,alternatives:[testAlternative],timeSensitive:false};question=await request('/api/admin/questions','POST',input);
  const dynamic=await chat(testAlternative);check('New admin content used immediately',dynamic.answer===input.answer);
  await request('/api/admin/questions/'+question.id,'PUT',{...input,answer:'Edited verification answer.'});const edited=await chat(testKeyword);check('Edited answer and keyword recognition used immediately',edited.answer==='Edited verification answer.');
  const filtered=await chat(testAlternative,'en',tax.categories[0].id);check('Category filter limits matching',filtered.confidence===0);
  await request('/api/admin/categories/'+category.id,'DELETE',undefined,409);passed++;console.log('PASS linked category deletion blocked');
 }finally{if(question)await request('/api/admin/questions/'+question.id,'DELETE',undefined,204);if(intent)await request('/api/admin/intents/'+intent.id,'DELETE',undefined,204);await request('/api/admin/categories/'+category.id,'DELETE',undefined,204);}
 check('Test records removed',!(await request('/api/admin/questions?search=smoke%20verification')).length);
 await request('/api/sessions/'+session.id,'DELETE',undefined,204);await request('/api/sessions/'+session.id,'GET',undefined,404);passed++;console.log('PASS conversation deletion verified');
 const pending=await request('/api/admin/unanswered');check('Conversation deletion cleans related unanswered records',!pending.some(x=>x.chatSessionId===session.id));
 await request('/api/admin/logout','POST',{},204);await request('/api/admin/stats','GET',undefined,401);passed++;console.log('PASS logout invalidates access');
 console.log(JSON.stringify({application:config.Bot.Name,passed,status:'ALL PASSED',testedAt:new Date().toISOString()},null,2));
}catch(e){try{await request('/api/sessions/'+session.id,'DELETE',undefined,204);}catch{}throw e;}
