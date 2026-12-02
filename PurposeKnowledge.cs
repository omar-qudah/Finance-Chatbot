using Microsoft.EntityFrameworkCore;
using System.Text.Json;

public class KnowledgeTopic { public int Id {get;set;} public string Key {get;set;}="";public string NameEn {get;set;}="";public string NameAr {get;set;}="";public string AliasesJson {get;set;}="[]";public string Group {get;set;}=""; }
public class TopicAnswer {public int Id {get;set;}public int TopicId {get;set;}public string Purpose {get;set;}="definition";public string Language {get;set;}="en";public string Text {get;set;}="";public int DataSourceId {get;set;}public DataSource DataSource {get;set;}=null!;}
public class DatasetRecord {public int Id {get;set;}public string Dataset {get;set;}="";public string NativeId {get;set;}="";public int QuestionId {get;set;}public Question Question {get;set;}=null!;public string Purpose {get;set;}="definition";public string Topic {get;set;}="";}
public class DatasetAudit {public string Key {get;set;}="";public string Json {get;set;}="{}";}
public class PurposeFile {public string Version {get;set;}="";public List<DataSource> Sources {get;set;}=[];public List<ImportedTopic> Topics {get;set;}=[];public List<ImportedDataset> Datasets {get;set;}=[];}
public class ImportedTopic {public string Category {get;set;}="";public string Key {get;set;}="";public string NameEn {get;set;}="";public string NameAr {get;set;}="";public string[] Aliases {get;set;}=[];public string Group {get;set;}="";public List<ImportedFact> Answers {get;set;}=[];}
public class ImportedFact {public string Purpose {get;set;}="";public string Language {get;set;}="en";public string Text {get;set;}="";public string SourceUrl {get;set;}="";}
public class ImportedDataset {public string Name {get;set;}="";public JsonElement Audit {get;set;}public List<ImportedQa> Records {get;set;}=[];}
public class ImportedQa {public string Id {get;set;}="";public string Question {get;set;}="";public string Answer {get;set;}="";public string SourceUrl {get;set;}="";public string Topic {get;set;}="";public string Purpose {get;set;}="definition";public string Language {get;set;}="en";}

public static class PurposeImport {
 public static async Task Run(BotDb db,string root,string? importFile=null){
  await db.Database.ExecuteSqlRawAsync("""
  IF OBJECT_ID(N'dbo.KnowledgeTopics',N'U') IS NULL BEGIN CREATE TABLE dbo.KnowledgeTopics(Id int IDENTITY PRIMARY KEY,[Key] nvarchar(180) NOT NULL,NameEn nvarchar(180) NOT NULL,NameAr nvarchar(180) NOT NULL,AliasesJson nvarchar(max) NOT NULL,[Group] nvarchar(80) NOT NULL);CREATE UNIQUE INDEX IX_KnowledgeTopics_Key ON dbo.KnowledgeTopics([Key]);END;
  IF OBJECT_ID(N'dbo.TopicAnswers',N'U') IS NULL BEGIN CREATE TABLE dbo.TopicAnswers(Id int IDENTITY PRIMARY KEY,TopicId int NOT NULL,Purpose nvarchar(80) NOT NULL,Language nvarchar(2) NOT NULL,Text nvarchar(max) NOT NULL,DataSourceId int NOT NULL,FOREIGN KEY(TopicId) REFERENCES dbo.KnowledgeTopics(Id),FOREIGN KEY(DataSourceId) REFERENCES dbo.DataSources(Id));CREATE UNIQUE INDEX IX_TopicAnswers_TopicId_Purpose_Language ON dbo.TopicAnswers(TopicId,Purpose,Language);END;
  IF OBJECT_ID(N'dbo.DatasetRecords',N'U') IS NULL BEGIN CREATE TABLE dbo.DatasetRecords(Id int IDENTITY PRIMARY KEY,Dataset nvarchar(100) NOT NULL,NativeId nvarchar(180) NOT NULL,QuestionId int NOT NULL,Purpose nvarchar(80) NOT NULL,Topic nvarchar(180) NOT NULL,FOREIGN KEY(QuestionId) REFERENCES dbo.Questions(Id) ON DELETE CASCADE);CREATE UNIQUE INDEX IX_DatasetRecords_Dataset_NativeId ON dbo.DatasetRecords(Dataset,NativeId);CREATE INDEX IX_DatasetRecords_QuestionId ON dbo.DatasetRecords(QuestionId);END;
  IF OBJECT_ID(N'dbo.DatasetAudits',N'U') IS NULL CREATE TABLE dbo.DatasetAudits([Key] nvarchar(200) PRIMARY KEY,Json nvarchar(max) NOT NULL);
  """);
  var path=importFile==null?Path.Combine(root,"Data","purpose-knowledge.json"):Path.GetFullPath(importFile);if(!File.Exists(path)){if(importFile!=null)throw new FileNotFoundException("Purpose import artifact not found",path);return;}
  var data=JsonSerializer.Deserialize<PurposeFile>(await File.ReadAllTextAsync(path),new JsonSerializerOptions{PropertyNameCaseInsensitive=true})!;
  if(string.IsNullOrWhiteSpace(data.Version)||data.Version.Length>100)throw new InvalidDataException("Invalid purpose import version.");
  if(data.Topics.Count+data.Datasets.Count==0||data.Datasets.Select(d=>d.Name).Distinct().Count()!=data.Datasets.Count||data.Datasets.Any(d=>string.IsNullOrWhiteSpace(d.Name)||d.Name.Length>100||d.Audit.ValueKind!=JsonValueKind.Object||d.Records.Select(r=>r.Id).Distinct().Count()!=d.Records.Count))throw new InvalidDataException("A reviewed topic/dataset artifact with unique provenance IDs is required.");
  if(await db.Set<KnowledgeImport>().AnyAsync(x=>x.Version==data.Version))return;
  await using var tx=await db.Database.BeginTransactionAsync();
  var sources=(await db.DataSources.ToListAsync()).ToDictionary(s=>s.Url);
  foreach(var source in data.Sources){if(!Uri.TryCreate(source.Url,UriKind.Absolute,out var u)||u.Scheme!="https"||string.IsNullOrWhiteSpace(source.License)||string.IsNullOrWhiteSpace(source.Attribution))throw new InvalidDataException("Source rights/attribution required.");if(!sources.ContainsKey(source.Url)){sources[source.Url]=source;db.Add(source);}}
  var topics=(await db.Set<KnowledgeTopic>().ToListAsync()).ToDictionary(t=>t.Key);var facts=await db.Set<TopicAnswer>().ToListAsync();
  foreach(var topic in data.Topics){if(topic.Key.Length is <1 or >180||topic.Aliases.Length==0)throw new InvalidDataException("Topic key and aliases required.");if(!topics.TryGetValue(topic.Key,out var row)){row=new KnowledgeTopic{Key=topic.Key};db.Add(row);topics[topic.Key]=row;}row.NameEn=topic.NameEn;row.NameAr=topic.NameAr;row.Group=topic.Group;row.AliasesJson=JsonSerializer.Serialize(new{aliases=topic.Aliases,category=topic.Category});await db.SaveChangesAsync();
   foreach(var f in topic.Answers){if(f.Language is not("en" or "ar")||f.Text.Length is <20 or >12000||!sources.ContainsKey(f.SourceUrl)||f.Purpose.Length>80)throw new InvalidDataException("Invalid topic fact.");var existing=facts.FirstOrDefault(a=>a.TopicId==row.Id&&a.Purpose==f.Purpose&&a.Language==f.Language);if(existing==null){existing=new TopicAnswer{TopicId=row.Id,Purpose=f.Purpose,Language=f.Language};db.Add(existing);facts.Add(existing);}existing.Text=f.Text;existing.DataSource=sources[f.SourceUrl];}
  }
  var existingQuestions=(await db.Questions.ToListAsync()).GroupBy(q=>q.Language+":"+Normalize.Text(q.Text)).ToDictionary(g=>g.Key,g=>g.First());var existingLinks=await db.Set<DatasetRecord>().ToListAsync();var linkRows=existingLinks.ToDictionary(r=>r.Dataset+":"+r.NativeId);var links=linkRows.Keys.ToHashSet();int added=0;
  var categories=(await db.Categories.ToListAsync()).ToDictionary(c=>c.Name);var intents=await db.Intents.ToListAsync();
  foreach(var dataset in data.Datasets){int inserted=0,linked=0;var categoryName="External QA";if(!categories.TryGetValue(categoryName,out var category)){category=new Category{Name=categoryName,ArabicName="أسئلة وأجوبة خارجية موثقة"};db.Add(category);categories[categoryName]=category;}var intentName=dataset.Name+" external questions";var intent=intents.FirstOrDefault(i=>i.Name==intentName);if(intent==null){intent=new Intent{Name=intentName,Category=category};intents.Add(intent);db.Add(intent);}
   foreach(var r in dataset.Records){if(r.Id.Length is <1 or >180||r.Question.Length is <10 or >400||r.Answer.Length is <20 or >12000||r.Language is not("en" or "ar")||!sources.ContainsKey(r.SourceUrl))throw new InvalidDataException("Invalid external QA record.");if(!links.Add(dataset.Name+":"+r.Id)){var metadata=linkRows[dataset.Name+":"+r.Id];metadata.Topic=r.Topic;metadata.Purpose=r.Purpose;continue;}var key=r.Language+":"+Normalize.Text(r.Question);if(!existingQuestions.TryGetValue(key,out var question)){question=new Question{Text=r.Question,Normalized=Normalize.Text(r.Question),Language=r.Language,Intent=intent,Response=new Response{Text=r.Answer,DataSource=sources[r.SourceUrl]}};db.Add(question);existingQuestions[key]=question;inserted++;added++;}else linked++;
    // Resolve database-generated IDs in bounded batches; source and record provenance remain separate from answers.
    db.Add(new DatasetRecord{Dataset=dataset.Name,NativeId=r.Id,Question=question,Purpose=r.Purpose,Topic=r.Topic});
   }
   var auditKey=data.Version+"/"+dataset.Name;var audit=new DatasetAudit{Key=auditKey,Json=JsonSerializer.Serialize(new{dataset=dataset.Name,source=dataset.Audit,insertedQuestions=inserted,linkedExistingQuestions=linked,records=dataset.Records.Count,importedAt=DateTime.UtcNow})};db.Add(audit);
  }
  db.Add(new KnowledgeImport{Version=data.Version,AddedQuestions=added});await db.SaveChangesAsync();await tx.CommitAsync();
 }
}
