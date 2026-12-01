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
public record Match(Question? Question,double Confidence,string Method,bool Sensitive=false);
public class MatchingEngine(BotDb db,IConfiguration config){
 public async Task<Match> Find(string input,string language,int? categoryId){
  string n=Normalize.Text(input);var tokens=Normalize.Tokens(input);
  if(config["Bot:Domain"]=="finance"){
   string[] changing=["current rate","today","latest","right now","current exchange rate","live price","سعر اليوم","حاليا","الحالي","اسعار اليوم","سعر الصرف الحالي","سعر السهم الحالي","الان"];
   if(changing.Any(x=>n.Contains(Normalize.Text(x))))return new(null,0,"time-sensitive",true);
  }
  var questions=(await KnowledgeStore.Load(db)).Where(q=>q.Language==language&&(!categoryId.HasValue||q.Intent.CategoryId==categoryId)).ToList();var ranked=new List<(Question Q,double Score,string Method)>();
  foreach(var q in questions){
   double score=0;string method="intent";
   if(q.Normalized==n||q.Alternatives.Any(a=>a.Normalized==n)){score=1;method="exact";}
   else {var patterns=q.Alternatives.Select(a=>a.Normalized).Append(q.Normalized).Concat(q.Intent.Keywords.Select(k=>k.Text));
    foreach(var p in patterns){var pt=Normalize.Tokens(p);if(pt.Count==0||tokens.Count==0)continue;double hits=0;
     foreach(var t in pt){if(tokens.Contains(t))hits++;else if(t.Length>=4&&tokens.Any(w=>w.Length>=4&&Normalize.Distance(t,w)<=(t.Length>=8?2:1)))hits+=.8;}
     double coverage=hits/pt.Count;double precision=hits/tokens.Count;double candidate=coverage*.7+Math.Min(precision,1)*.3;
     // Avoid confident answers when only one word of a compound term matches.
     if(coverage<.7)candidate*=.5;
     if(candidate>score)score=candidate;
    }
   }
   ranked.Add((q,score,method));
  }
  var ordered=ranked.OrderByDescending(x=>x.Score).ToList();if(ordered.Count==0||ordered[0].Score<.72)return new(null,ordered.FirstOrDefault().Score,"fallback");
  var best=ordered[0];if(best.Score<.99&&ordered.Count>1&&ordered[1].Score>=best.Score-.035&&ordered[1].Q.IntentId!=best.Q.IntentId)return new(null,best.Score,"ambiguous");
  return new(best.Q,Math.Round(best.Score,3),best.Method);
 }
}

