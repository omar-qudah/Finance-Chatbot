import {fileURLToPath} from 'node:url';
import fs from 'node:fs';import crypto from 'node:crypto';
const root=(process.argv[2]||fileURLToPath(new URL('../.local/datasets/',import.meta.url))).replaceAll('\\','/').replace(/\/$/,'')+'/';fs.mkdirSync(root,{recursive:true});let manifest=[];
async function get(name,url){try{const r=await fetch(url,{signal:AbortSignal.timeout(120000)});if(!r.ok)throw Error('HTTP '+r.status);const b=Buffer.from(await r.arrayBuffer());fs.writeFileSync(root+name,b);manifest.push({file:name,url,bytes:b.length,sha256:crypto.createHash('sha256').update(b).digest('hex'),downloadedAt:new Date().toISOString()});console.log(name,b.length);return b;}catch(e){manifest.push({file:name,url,error:e.message});console.log(name,e.message);return null;}}
await Promise.allSettled([
get('sciq.zip','https://ai2-public-datasets.s3.amazonaws.com/sciq/SciQ.zip'),
get('scienceqa.json','https://raw.githubusercontent.com/lupantech/ScienceQA/main/data/scienceqa/problems.json'),
get('scienceqa-license.txt','https://raw.githubusercontent.com/lupantech/ScienceQA/main/LICENSE-DATA'),
get('sciq-card.txt','https://huggingface.co/datasets/allenai/sciq/raw/main/README.md'),
get('cfpb-api-example.json','https://www.consumerfinance.gov/ask-cfpb/search/json/?q=credit'),
get('cfpb-license.html','https://www.consumerfinance.gov/privacy/website-privacy-policy/'),
get('kaggle-candidates.json','https://www.kaggle.com/api/v1/datasets/list?search=science%20question%20answer')]);
const queries=['credit','debit','debt','bank','loan','mortgage','savings','budget','interest','emergency','fraud','fees','credit report','student loan','prepaid','money transfer'];
for(let i=0;i<queries.length;i+=4)await Promise.allSettled(queries.slice(i,i+4).map(q=>get('cfpb-'+q.replaceAll(' ','-')+'.json','https://www.consumerfinance.gov/ask-cfpb/search/json/?q='+encodeURIComponent(q))));
fs.writeFileSync(root+'manifest.json',JSON.stringify(manifest,null,2));

const requiredFailures=manifest.filter(m=>m.error&&!m.file.startsWith('kaggle-'));if(requiredFailures.length){console.error('Required dataset/reference downloads failed; do not curate or import stale files.');process.exitCode=1;}
