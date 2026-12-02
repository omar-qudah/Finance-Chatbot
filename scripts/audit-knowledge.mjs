import fs from 'node:fs';import assert from 'node:assert/strict';import crypto from 'node:crypto';
const root=new URL('../',import.meta.url),read=p=>JSON.parse(fs.readFileSync(new URL(p,root)));
const data=read('Data/advanced-knowledge.json'),manifest=read('Data/advanced-manifest.json');
assert.equal(crypto.createHash('sha256').update(fs.readFileSync(new URL('Data/advanced-knowledge.json',root))).digest('hex'),manifest.advancedSha256,'import artifact hash');
const sources=new Set(data.sources.map(s=>s.url));assert.equal(sources.size,data.sources.length,'unique source URLs');
for(const source of data.sources){assert.ok(source.url.startsWith('https://'));assert.ok(source.license&&source.attribution&&source.verifiedOn);}
for(const e of data.entries){assert.ok(sources.has(e.sourceUrl));assert.ok(e.answer.trim().length>15);assert.ok(['ar','en'].includes(e.language));assert.ok(e.term&&e.question);}
const keys=new Set();for(const r of data.rules){assert.ok(!keys.has(r.key),'unique rule key');keys.add(r.key);assert.ok(['knowledge','calculation','decision'].includes(r.kind));}
assert.ok(manifest.finalDatabaseMetrics.runtimeCanonicalIntents>=300);assert.ok(manifest.finalDatabaseMetrics.totalUniqueExpressions>=5000);
const counts=manifest.finalDatabaseMetrics.uniqueExpressions,total=counts.en+counts.ar;assert.ok(Math.min(counts.en,counts.ar)/total>=.4);
for(const file of ['evaluation','holdout','comprehensive','challenge','safety']){const report=read('tests/'+file+'-results.json');const hash=crypto.createHash('sha256').update(fs.readFileSync(new URL('tests/'+file+'.json',root))).digest('hex');assert.equal(hash,report.fixtureSha256);}
console.log(JSON.stringify({status:'PASS',version:data.version,metrics:manifest.finalDatabaseMetrics,ruleCount:keys.size,synonymCount:Object.keys(data.synonyms).length},null,2));
