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

// The advanced manifest above is historical. Validate the current purpose/dataset artifact separately.
const purpose=read('Data/purpose-knowledge.json'),provenance=read('Data/purpose-provenance.json'),proof=read('tests/purpose-import-proof.json');
assert.equal(provenance.artifactSha256,crypto.createHash('sha256').update(fs.readFileSync(new URL('Data/purpose-knowledge.json',root))).digest('hex'));
const currentSources=new Set(purpose.sources.map(s=>s.url));for(const source of purpose.sources)assert.ok(source.url.startsWith('https://')&&source.license&&source.attribution);
let linked=0;for(const dataset of purpose.datasets){const ids=new Set();for(const r of dataset.records){assert.ok(!ids.has(r.id));ids.add(r.id);assert.ok(currentSources.has(r.sourceUrl)&&r.question.length<=400&&r.answer.length>=20);}assert.equal(dataset.records.length,dataset.audit.accepted);linked+=dataset.records.length;}
for(const topic of purpose.topics){assert.ok(topic.category&&topic.aliases.length);const keys=new Set();for(const f of topic.answers){assert.ok(!keys.has(f.purpose+':'+f.language));keys.add(f.purpose+':'+f.language);assert.ok(currentSources.has(f.sourceUrl));}}
assert.equal(linked,proof.audit.externalRecords);for(const f of ['purpose-diagnostic','user-reported','purpose-transfer'])assert.equal(read('tests/'+f+'-results.json').fixtureSha256,crypto.createHash('sha256').update(fs.readFileSync(new URL('tests/'+f+'.json',root))).digest('hex'));
console.log(JSON.stringify({currentPurposeVersion:purpose.version,externalProvenanceRecords:linked,structuredTopics:purpose.topics.length,currentArtifact:'PASS'}));
