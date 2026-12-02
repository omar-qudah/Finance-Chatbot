using Microsoft.EntityFrameworkCore;
using System.Text.RegularExpressions;
using System.Text.Json;

public class ConversationMemory {public int? LastIntentId {get;set;}public string? PendingRule {get;set;}public string? Node {get;set;}public string? PendingSlot {get;set;}public Dictionary<string,double> Slots {get;set;}=[];public string Language {get;set;}="en";public string? LastRule {get;set;}public string? LastCalculationInput {get;set;}public string? LastTopicKey {get;set;}public string? LastPurpose {get;set;}public List<string> LastComparisonKeys {get;set;}=[]; }
public record EngineResult(string Answer,string Intent,double Confidence,string Method,Question? Question,string Language,List<string> Suggestions,bool Unanswered=false,bool ContextUsed=false,Dictionary<string,double>? Values=null,string? Topic=null,string? Purpose=null);
public sealed class SynonymLexicon {
 sealed class Node {public Dictionary<string,Node> Children=new();public string? Value;}
 readonly Node root=new();public List<PhraseSynonym> Rows {get;}
 public SynonymLexicon(IEnumerable<PhraseSynonym> synonyms){var rows=synonyms.ToList();Rows=rows;foreach(var s in rows){var canonical=Normalize.Text(s.Canonical);Add(canonical,canonical);}foreach(var s in rows)Add(Normalize.Text(s.Variant),Normalize.Text(s.Canonical));}
 void Add(string phrase,string value){var n=root;foreach(var token in phrase.Split(' ',StringSplitOptions.RemoveEmptyEntries)){if(!n.Children.TryGetValue(token,out var next)){next=new Node();n.Children[token]=next;}n=next;}n.Value=value;}
 public string Apply(string text){var words=Normalize.Text(text).Split(' ',StringSplitOptions.RemoveEmptyEntries);var result=new List<string>();for(int i=0;i<words.Length;){var node=root;string? value=null;int consumed=0;for(int j=i;j<words.Length&&node.Children.TryGetValue(words[j],out var next);j++){node=next;if(node.Value!=null){value=node.Value;consumed=j-i+1;}}if(value!=null){result.Add(value);i+=consumed;}else result.Add(words[i++]);}return string.Join(' ',result);}
}
public sealed class IntentDocument {
 public int Id;public string Name="";public string Canonical="";public HashSet<string> TitleTokens=[];public List<Regex> ConditionalPatterns=[];public List<Question> Questions=[];public List<(string Text,HashSet<string> Tokens,bool Keyword)> Patterns=[];public JsonElement? Profile;
 public Question? InLanguage(string language)=>Questions.Where(q=>q.Language==language).OrderByDescending(q=>q.IntentId==Id).ThenBy(q=>q.Id).FirstOrDefault();
}
public sealed class KnowledgeGraph {
 public List<(string Text,string Canonical)> NamedMentions=[];public PurposeKnowledge PurposeKnowledge=null!;public List<IntentDocument> Documents=[];public List<RuleDefinition> Rules=[];public SynonymLexicon Lexicon=null!;public Dictionary<string,string> Settings=[];public Dictionary<string,int> TokenFrequency=[];
 readonly System.Collections.Concurrent.ConcurrentDictionary<string,Regex> settingPatterns=new();
 static readonly System.Collections.Concurrent.ConcurrentDictionary<string,Regex> sharedPatterns=new();
 public static Regex RulePattern(string pattern){if(sharedPatterns.Count>512)sharedPatterns.Clear();return sharedPatterns.GetOrAdd(pattern,static text=>{try{return new Regex(text,RegexOptions.IgnoreCase|RegexOptions.CultureInvariant|RegexOptions.NonBacktracking,TimeSpan.FromMilliseconds(250));}catch(NotSupportedException){return new Regex(text,RegexOptions.IgnoreCase|RegexOptions.CultureInvariant,TimeSpan.FromMilliseconds(250));}});}
 public static async Task<KnowledgeGraph> Load(BotDb db){
  var questions=await KnowledgeStore.Load(db);var rules=await db.Set<RuleDefinition>().AsNoTracking().Where(r=>r.Enabled).ToListAsync();var lexicon=new SynonymLexicon(await db.Set<PhraseSynonym>().AsNoTracking().ToListAsync());var g=new KnowledgeGraph{Lexicon=lexicon,Rules=rules,Settings=(await db.BotSettings.AsNoTracking().ToListAsync()).ToDictionary(x=>x.Key,x=>x.Value)};
  g.PurposeKnowledge=await PurposeKnowledge.Load(db,questions);
  foreach(var group in questions.Where(q=>!g.PurposeKnowledge.DatasetRecords.ContainsKey(q.Id)).GroupBy(q=>lexicon.Apply(q.Intent.Name))){var primary=group.OrderByDescending(q=>rules.Any(r=>r.IntentId==q.IntentId&&r.Kind=="knowledge"&&r.Key.StartsWith("comprehensive.knowledge."))).ThenByDescending(q=>rules.Any(r=>r.IntentId==q.IntentId&&r.Kind=="knowledge")).ThenBy(q=>q.Id).First();var doc=new IntentDocument{Id=primary.IntentId,Name=group.Key,Canonical=group.Key,Questions=group.ToList()};var profile=rules.FirstOrDefault(r=>r.IntentId==doc.Id&&r.Kind=="knowledge");if(profile!=null)doc.Profile=JsonDocument.Parse(profile.Json).RootElement.Clone();
   doc.TitleTokens=Normalize.Tokens(doc.Canonical);if(doc.Profile is {} conditions)doc.ConditionalPatterns=conditions.Array("patterns").Select(p=>RulePattern(p.GetString()!)).ToList();foreach(var q in group){foreach(var p in q.Alternatives.Select(a=>a.Text).Append(q.Text))Add(p,false);foreach(var k in q.Intent.Keywords)Add(k.Text,true);}Add(primary.Intent.Name,true);g.Documents.Add(doc);
   void Add(string s,bool keyword){var text=lexicon.Apply(s);if(!doc.Patterns.Any(p=>p.Text==text))doc.Patterns.Add((text,Normalize.Tokens(text),keyword));}
  }g.NamedMentions=g.Documents.Select(d=>(QuestionPurpose.TopicText(d.Canonical),d.Canonical)).Concat(lexicon.Rows.Select(s=>(QuestionPurpose.TopicText(s.Variant),lexicon.Apply(s.Canonical)))).Where(p=>p.Item1.Length>=3&&g.Documents.Any(d=>d.Canonical==p.Item2)).Distinct().OrderByDescending(p=>p.Item1.Length).ToList();g.TokenFrequency=g.Documents.SelectMany(d=>d.Patterns.SelectMany(p=>p.Tokens).Distinct()).GroupBy(t=>t).ToDictionary(x=>x.Key,x=>x.Count());return g;
 }
 public string Setting(string key,string language)=>Settings.GetValueOrDefault(key+"."+language,Settings.GetValueOrDefault("fallback."+language,"Please rephrase your question."));
 public double NumberSetting(string key,double fallback,double minimum,double maximum)=>Settings.TryGetValue(key,out var text)&&double.TryParse(text,System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out var n)&&n>=minimum&&n<=maximum?n:fallback;
 public bool Matches(string key,string text){if(!Settings.TryGetValue(key,out var pattern)||pattern.Length==0)return false;return settingPatterns.GetOrAdd(key,_=>RulePattern(pattern)).IsMatch(text);}
 public Question? QuestionForRule(RuleDefinition r,string lang)=>Documents.SelectMany(d=>d.Questions).Where(q=>q.IntentId==r.IntentId).OrderByDescending(q=>q.Language==lang).ThenBy(q=>q.Id).FirstOrDefault();
}
public static class RuleJson {
 public static string Text(this JsonElement e,string key,string fallback="")=>e.TryGetProperty(key,out var p)&&p.ValueKind==JsonValueKind.String?p.GetString()!:fallback;
 public static string Local(this JsonElement e,string key,string language)=>e.TryGetProperty(key,out var p)?p.ValueKind==JsonValueKind.String?p.GetString()!:p.Text(language,p.Text("en")):"";
 public static IEnumerable<JsonElement> Array(this JsonElement e,string key)=>e.TryGetProperty(key,out var p)&&p.ValueKind==JsonValueKind.Array?p.EnumerateArray():Enumerable.Empty<JsonElement>();
 public static double Number(this JsonElement e,string key,double fallback)=>e.TryGetProperty(key,out var p)&&p.ValueKind==JsonValueKind.Number?p.GetDouble():fallback;
}
