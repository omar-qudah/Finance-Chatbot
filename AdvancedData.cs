using Microsoft.EntityFrameworkCore;
using System.Text.Json;

public class RuleDefinition { public int Id {get;set;} public string Key {get;set;}=""; public int IntentId {get;set;} public string Kind {get;set;}="knowledge"; public string Json {get;set;}="{}"; public bool Enabled {get;set;}=true; }
public class PhraseSynonym { public int Id {get;set;} public string Variant {get;set;}=""; public string Canonical {get;set;}=""; }
public class ConversationState { public Guid ChatSessionId {get;set;} public string Json {get;set;}="{}"; public DateTime UpdatedAt {get;set;}=DateTime.UtcNow; }
public class KnowledgeImport { public string Version {get;set;}=""; public DateTime AppliedAt {get;set;}=DateTime.UtcNow; public int AddedQuestions {get;set;} public int AddedAlternatives {get;set;} }
public class AdvancedFile { public string Version {get;set;}=""; public List<DataSource> Sources {get;set;}=[]; public List<SeedEntry> Entries {get;set;}=[]; public Dictionary<string,string> Settings {get;set;}=[]; public List<ImportRule> Rules {get;set;}=[]; public Dictionary<string,string> Synonyms {get;set;}=[]; }
public class ImportRule { public string Key {get;set;}=""; public string Term {get;set;}=""; public string Kind {get;set;}="knowledge"; public JsonElement Definition {get;set;} }

public static class AdvancedImport {
 public static async Task Run(BotDb db,string root,string? importFile=null) {
  // Additive, idempotent schema upgrade. Existing rows and identifiers remain intact.
  await db.Database.ExecuteSqlRawAsync("""
   IF OBJECT_ID(N'dbo.RuleDefinitions',N'U') IS NULL BEGIN CREATE TABLE dbo.RuleDefinitions(Id int IDENTITY PRIMARY KEY,[Key] nvarchar(180) NOT NULL,IntentId int NOT NULL,Kind nvarchar(30) NOT NULL,Json nvarchar(max) NOT NULL,Enabled bit NOT NULL); CREATE UNIQUE INDEX IX_RuleDefinitions_Key ON dbo.RuleDefinitions([Key]); CREATE INDEX IX_RuleDefinitions_IntentId ON dbo.RuleDefinitions(IntentId); ALTER TABLE dbo.RuleDefinitions ADD CONSTRAINT FK_RuleDefinitions_Intents FOREIGN KEY(IntentId) REFERENCES dbo.Intents(Id); END;
   IF OBJECT_ID(N'dbo.PhraseSynonyms',N'U') IS NULL BEGIN CREATE TABLE dbo.PhraseSynonyms(Id int IDENTITY PRIMARY KEY,Variant nvarchar(180) NOT NULL,Canonical nvarchar(180) NOT NULL); CREATE UNIQUE INDEX IX_PhraseSynonyms_Variant ON dbo.PhraseSynonyms(Variant); END;
   IF OBJECT_ID(N'dbo.ConversationStates',N'U') IS NULL BEGIN CREATE TABLE dbo.ConversationStates(ChatSessionId uniqueidentifier PRIMARY KEY,Json nvarchar(max) NOT NULL,UpdatedAt datetime2 NOT NULL); ALTER TABLE dbo.ConversationStates ADD CONSTRAINT FK_ConversationStates_Sessions FOREIGN KEY(ChatSessionId) REFERENCES dbo.ChatSessions(Id) ON DELETE CASCADE; END;
   IF OBJECT_ID(N'dbo.KnowledgeImports',N'U') IS NULL CREATE TABLE dbo.KnowledgeImports(Version nvarchar(100) PRIMARY KEY,AppliedAt datetime2 NOT NULL,AddedQuestions int NOT NULL,AddedAlternatives int NOT NULL);
   """);
  var path=importFile==null?Path.Combine(root,"Data","advanced-knowledge.json"):Path.GetFullPath(importFile); if(!File.Exists(path)){if(importFile!=null)throw new FileNotFoundException("Import file not found.",path);return;}
  var data=JsonSerializer.Deserialize<AdvancedFile>(await File.ReadAllTextAsync(path),new JsonSerializerOptions{PropertyNameCaseInsensitive=true})!;
  if(string.IsNullOrWhiteSpace(data.Version)||data.Version.Length>100)throw new InvalidDataException("A unique import version of at most 100 characters is required.");
  if(data.Sources.Any(s=>!Uri.TryCreate(s.Url,UriKind.Absolute,out var uri)||uri.Scheme!="https"||string.IsNullOrWhiteSpace(s.License)||string.IsNullOrWhiteSpace(s.Attribution)))throw new InvalidDataException("Sources require HTTPS URLs, licensing and attribution.");
  if(data.Rules.Any(r=>r.Kind is not("knowledge" or "calculation" or "decision")||r.Key.Length is <1 or >180))throw new InvalidDataException("Invalid rule kind or key.");
  if(await db.Set<KnowledgeImport>().AnyAsync(x=>x.Version==data.Version))return;
  await using var tx=await db.Database.BeginTransactionAsync();
  var sources=(await db.DataSources.ToListAsync()).ToDictionary(s=>s.Url); foreach(var s in data.Sources)if(!sources.ContainsKey(s.Url)){sources[s.Url]=s;db.DataSources.Add(s);}
  var cats=(await db.Categories.ToListAsync()).ToDictionary(c=>c.Name,StringComparer.OrdinalIgnoreCase);
  var intentRows=await db.Intents.ToListAsync();var keywordRows=(await db.Keywords.ToListAsync()).ToLookup(k=>k.IntentId);foreach(var i in intentRows)i.Keywords=keywordRows[i.Id].ToList();var intents=intentRows.GroupBy(i=>Normalize.Text(i.Name)).ToDictionary(g=>g.Key,g=>g.First());
  var questions=await db.Questions.ToListAsync();var alternativeRows=(await db.AlternativeQuestions.ToListAsync()).ToLookup(a=>a.QuestionId);foreach(var q in questions)q.Alternatives=alternativeRows[q.Id].ToList(); var byText=questions.GroupBy(q=>q.Language+":"+Normalize.Text(q.Text)).ToDictionary(g=>g.Key,g=>g.First());
  var expressions=questions.SelectMany(q=>q.Alternatives.Select(a=>q.Language+":"+Normalize.Text(a.Text)).Append(q.Language+":"+Normalize.Text(q.Text))).ToHashSet();
  int added=0,alternatives=0;
  foreach(var e in data.Entries){
   if(e.Language is not("ar" or "en")||string.IsNullOrWhiteSpace(e.Answer)||!sources.ContainsKey(e.SourceUrl))throw new InvalidDataException("Imported entry needs a supported language, substantive answer and registered source.");
   if(!cats.TryGetValue(e.Category,out var cat)){cat=new Category{Name=e.Category,ArabicName=e.Category};cats[e.Category]=cat;db.Categories.Add(cat);}
   var term=Normalize.Text(e.Term); if(!intents.TryGetValue(term,out var intent)){intent=new Intent{Name=e.Term,Category=cat};intents[term]=intent;db.Intents.Add(intent);}
   foreach(var keyword in e.Keywords.Select(Normalize.Text).Where(k=>k.Length is >0 and <=180).Distinct())if(!intent.Keywords.Any(k=>k.Text==keyword))intent.Keywords.Add(new Keyword{Text=keyword});
   string key=e.Language+":"+Normalize.Text(e.Question);
   if(!byText.TryGetValue(key,out var q)){q=new Question{Text=e.Question,Language=e.Language,Normalized=Normalize.Text(e.Question),Intent=intent,Response=new Response{Text=e.Answer,DataSource=sources[e.SourceUrl],TimeSensitive=e.TimeSensitive}};db.Questions.Add(q);byText[key]=q;expressions.Add(key);added++;}
   foreach(var a in e.Alternatives.Where(a=>!string.IsNullOrWhiteSpace(a)&&a.Length<=400))if(expressions.Add(e.Language+":"+Normalize.Text(a))){q.Alternatives.Add(new AlternativeQuestion{Text=a,Normalized=Normalize.Text(a)});alternatives++;}
  }
  await db.SaveChangesAsync();
  var rules=(await db.Set<RuleDefinition>().ToListAsync()).ToDictionary(r=>r.Key);foreach(var r in data.Rules){if(!intents.TryGetValue(Normalize.Text(r.Term),out var intent))throw new InvalidDataException("Rule intent missing: "+r.Term);if(rules.TryGetValue(r.Key,out var existingRule)){existingRule.Json=r.Definition.GetRawText();existingRule.Kind=r.Kind;}else{var item=new RuleDefinition{Key=r.Key,IntentId=intent.Id,Kind=r.Kind,Json=r.Definition.GetRawText()};db.Add(item);rules[r.Key]=item;}}
  var synonyms=(await db.Set<PhraseSynonym>().ToListAsync()).ToDictionary(s=>s.Variant);foreach(var pair in data.Synonyms){var variant=Normalize.Text(pair.Key);var canonical=Normalize.Text(pair.Value);if(variant.Length is >0 and <=180&&canonical.Length is >0 and <=180 ){if(synonyms.TryGetValue(variant,out var existingSynonym))existingSynonym.Canonical=canonical;else{var item=new PhraseSynonym{Variant=variant,Canonical=canonical};db.Add(item);synonyms[variant]=item;}}}
  var settings=(await db.BotSettings.ToListAsync()).ToDictionary(s=>s.Key);foreach(var p in data.Settings){if(settings.TryGetValue(p.Key,out var existing))existing.Value=p.Value;else db.BotSettings.Add(new BotSetting{Key=p.Key,Value=p.Value});}
  db.Add(new KnowledgeImport{Version=data.Version,AddedQuestions=added,AddedAlternatives=alternatives});await db.SaveChangesAsync();await tx.CommitAsync();
 }
}
