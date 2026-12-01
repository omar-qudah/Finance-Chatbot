using Microsoft.EntityFrameworkCore;
using System.Text.RegularExpressions;
using System.Text.Json;

public class ConversationMemory {public int? LastIntentId {get;set;}public string? PendingRule {get;set;}public string? Node {get;set;}public string? PendingSlot {get;set;}public Dictionary<string,double> Slots {get;set;}=[];public string Language {get;set;}="en";public string? LastRule {get;set;} }
public record EngineResult(string Answer,string Intent,double Confidence,string Method,Question? Question,string Language,List<string> Suggestions,bool Unanswered=false,bool ContextUsed=false,Dictionary<string,double>? Values=null);
public sealed class SynonymLexicon {
 sealed class Node {public Dictionary<string,Node> Children=new();public string? Value;}
 readonly Node root=new();
 public SynonymLexicon(IEnumerable<PhraseSynonym> synonyms){foreach(var s in synonyms){var variant=Normalize.Text(s.Variant);var canonical=Normalize.Text(s.Canonical);if(variant==canonical)continue;var n=root;foreach(var token in variant.Split(' ',StringSplitOptions.RemoveEmptyEntries)){if(!n.Children.TryGetValue(token,out var next)){next=new Node();n.Children[token]=next;}n=next;}n.Value=canonical;}}
 public string Apply(string text){var words=Normalize.Text(text).Split(' ',StringSplitOptions.RemoveEmptyEntries);var result=new List<string>();for(int i=0;i<words.Length;){var node=root;string? value=null;int consumed=0;for(int j=i;j<words.Length&&node.Children.TryGetValue(words[j],out var next);j++){node=next;if(node.Value!=null){value=node.Value;consumed=j-i+1;}}if(value!=null){result.Add(value);i+=consumed;}else result.Add(words[i++]);}return string.Join(' ',result);}
}
public sealed class IntentDocument {
 public int Id;public string Name="";public string Canonical="";public List<Question> Questions=[];public List<(string Text,HashSet<string> Tokens,bool Keyword)> Patterns=[];public JsonElement? Profile;
 public Question? InLanguage(string language)=>Questions.Where(q=>q.Language==language).OrderByDescending(q=>q.IntentId==Id).ThenBy(q=>q.Id).FirstOrDefault();
}
public sealed class KnowledgeGraph {
 public List<IntentDocument> Documents=[];public List<RuleDefinition> Rules=[];public SynonymLexicon Lexicon=null!;public Dictionary<string,string> Settings=[];
 public static async Task<KnowledgeGraph> Load(BotDb db){
  var questions=await KnowledgeStore.Load(db);var rules=await db.Set<RuleDefinition>().AsNoTracking().Where(r=>r.Enabled).ToListAsync();var lexicon=new SynonymLexicon(await db.Set<PhraseSynonym>().AsNoTracking().ToListAsync());var g=new KnowledgeGraph{Lexicon=lexicon,Rules=rules,Settings=(await db.BotSettings.AsNoTracking().ToListAsync()).ToDictionary(x=>x.Key,x=>x.Value)};
  foreach(var group in questions.GroupBy(q=>lexicon.Apply(q.Intent.Name))){var primary=group.OrderByDescending(q=>rules.Any(r=>r.IntentId==q.IntentId&&r.Kind=="knowledge")).ThenBy(q=>q.Id).First();var doc=new IntentDocument{Id=primary.IntentId,Name=primary.Intent.Name,Canonical=group.Key,Questions=group.ToList()};var profile=rules.FirstOrDefault(r=>r.IntentId==doc.Id&&r.Kind=="knowledge");if(profile!=null)doc.Profile=JsonDocument.Parse(profile.Json).RootElement.Clone();
   foreach(var q in group){foreach(var p in q.Alternatives.Select(a=>a.Text).Append(q.Text))Add(p,false);foreach(var k in q.Intent.Keywords)Add(k.Text,true);}Add(primary.Intent.Name,true);g.Documents.Add(doc);
   void Add(string s,bool keyword){var text=lexicon.Apply(s);if(!doc.Patterns.Any(p=>p.Text==text))doc.Patterns.Add((text,Normalize.Tokens(text),keyword));}
  }return g;
 }
 public string Setting(string key,string language)=>Settings.GetValueOrDefault(key+"."+language,Settings.GetValueOrDefault("fallback."+language,"Please rephrase your question."));
 public bool Matches(string key,string text){if(!Settings.TryGetValue(key,out var pattern)||pattern.Length==0)return false;return Regex.IsMatch(text,pattern,RegexOptions.IgnoreCase|RegexOptions.CultureInvariant,TimeSpan.FromMilliseconds(100));}
 public Question? QuestionForRule(RuleDefinition r,string lang)=>Documents.SelectMany(d=>d.Questions).Where(q=>q.IntentId==r.IntentId).OrderByDescending(q=>q.Language==lang).ThenBy(q=>q.Id).FirstOrDefault();
}
public static class RuleJson {
 public static string Text(this JsonElement e,string key,string fallback="")=>e.TryGetProperty(key,out var p)&&p.ValueKind==JsonValueKind.String?p.GetString()!:fallback;
 public static string Local(this JsonElement e,string key,string language)=>e.TryGetProperty(key,out var p)?p.ValueKind==JsonValueKind.String?p.GetString()!:p.Text(language,p.Text("en")):"";
 public static IEnumerable<JsonElement> Array(this JsonElement e,string key)=>e.TryGetProperty(key,out var p)&&p.ValueKind==JsonValueKind.Array?p.EnumerateArray():Enumerable.Empty<JsonElement>();
 public static double Number(this JsonElement e,string key,double fallback)=>e.TryGetProperty(key,out var p)&&p.ValueKind==JsonValueKind.Number?p.GetDouble():fallback;
}
