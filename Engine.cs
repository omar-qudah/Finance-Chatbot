using Microsoft.EntityFrameworkCore;
using System.Text.Json;

public class SeedFile {public List<DataSource> Sources {get;set;}=[]; public List<SeedEntry> Entries {get;set;}=[]; public Dictionary<string,string> Settings {get;set;}=[]; public Dictionary<string,string> CategoryTranslations {get;set;}=[];}
public class SeedEntry {public string Category {get;set;}="";public string Term {get;set;}="";public string Language {get;set;}="en";public string Question {get;set;}="";public string[] Alternatives {get;set;}=[];public string[] Keywords {get;set;}=[];public string Answer {get;set;}="";public string SourceUrl {get;set;}="";public bool TimeSensitive {get;set;}}
public static class Seed {
 public static async Task Run(BotDb db,string root){
  await db.Database.EnsureCreatedAsync();if(await db.Questions.AnyAsync())return;
  var data=JsonSerializer.Deserialize<SeedFile>(await File.ReadAllTextAsync(Path.Combine(root,"Data","knowledge.json")),new JsonSerializerOptions{PropertyNameCaseInsensitive=true})!;
  using var tx=await db.Database.BeginTransactionAsync();var sources=data.Sources.DistinctBy(s=>s.Url).ToDictionary(s=>s.Url);db.DataSources.AddRange(sources.Values);
  var cats=data.Entries.Select(e=>e.Category).Distinct().ToDictionary(s=>s,s=>new Category{Name=s,ArabicName=data.CategoryTranslations.GetValueOrDefault(s,s)});db.Categories.AddRange(cats.Values);
  var intents=new Dictionary<string,Intent>();
  foreach(var e in data.Entries.DistinctBy(e=>e.Language+":"+Normalize.Text(e.Question))){var key=e.Category+":"+e.Term; if(!intents.TryGetValue(key,out var intent)){intent=new Intent{Name=e.Term,Category=cats[e.Category]};intents[key]=intent;db.Intents.Add(intent);}
   foreach(var k in e.Keywords.Select(Normalize.Text).Where(x=>x.Length>0).Distinct())if(!intent.Keywords.Any(x=>x.Text==k))intent.Keywords.Add(new Keyword{Text=k});
   db.Questions.Add(new Question{Text=e.Question,Normalized=Normalize.Text(e.Question),Language=e.Language,Intent=intent,Alternatives=e.Alternatives.Distinct().Select(a=>new AlternativeQuestion{Text=a,Normalized=Normalize.Text(a)}).ToList(),Response=new Response{Text=e.Answer,DataSource=sources[e.SourceUrl],TimeSensitive=e.TimeSensitive}});
  }
  db.BotSettings.AddRange(data.Settings.Select(s=>new BotSetting{Key=s.Key,Value=s.Value}));await db.SaveChangesAsync();await tx.CommitAsync();
 }
}
