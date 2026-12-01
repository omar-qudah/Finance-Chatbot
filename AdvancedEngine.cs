using System.Text.Json;
using System.Text.RegularExpressions;

public sealed class AdvancedEngine(BotDb db) {
 public async Task<EngineResult> Reply(string input,string language,int? category,ConversationMemory memory,KnowledgeGraph? graph=null){
  var g=graph??await KnowledgeGraph.Load(db);var n=Normalize.Text(input);var canonical=g.Lexicon.Apply(input);var tokens=Normalize.Tokens(canonical);bool ar=Regex.IsMatch(input,@"\p{IsArabic}");
  if(g.Matches("switch.en",n))language="en";else if(g.Matches("switch.ar",n))language="ar";else if(ar)language="ar";else if(Regex.IsMatch(input,@"\p{IsBasicLatin}")&&Regex.IsMatch(input,"[A-Za-z]"))language="en";else language=memory.Language;
  memory.Language=language;
  EngineResult System(string key,string intent,string method,bool unanswered=false)=>new(g.Setting(key,language),intent,0,method,null,language,[],unanswered);
  if(g.Matches("reset",n)){Clear(memory);memory.LastIntentId=null;return System("reset.answer","system.reset","reset");}
  if(g.Matches("greeting.pattern",n))return System("greeting.answer","system.greeting","greeting");
  if(g.Matches("help.pattern",n))return System("help.answer","system.help","help");
  if(g.Matches("outside.pattern",n)||g.Matches("advice.pattern",n)){Clear(memory);memory.LastIntentId=null;return System("outside.answer","system.out_of_domain","boundary",true);}
  if(g.Matches("live.pattern",n))return System("sensitive","system.time_sensitive","time-sensitive",true);
  var last=g.Documents.FirstOrDefault(d=>d.Id==memory.LastIntentId);
  if(last!=null&&(g.Matches("switch.en",n)||g.Matches("switch.ar",n)||g.Matches("example.pattern",n)||g.Matches("elaborate.pattern",n))){
   var q=last.InLanguage(language);if(q==null)return System("translation.answer","system.clarification","translation-unavailable");
   if(g.Matches("example.pattern",n)){var example=last.Profile?.Local("example",language);if(string.IsNullOrWhiteSpace(example))return System("example.missing","system.clarification","context-clarification");return new(example,last.Name,1,"context-example",q,language,Suggest(g,last,language),false,true);}
   return new(q.Response.Text,last.Name,1,"context-follow-up",q,language,Suggest(g,last,language),false,true);
  }
  var runner=new RuleRuntime(g);
  var fresh=runner.FindStart(input,canonical,memory);
  if(fresh!=null){var reply=runner.Run(fresh,input,language,memory,false);if(reply!=null)return reply;}
  if(memory.PendingRule is {} pendingKey){var pr=g.Rules.FirstOrDefault(r=>r.Key==pendingKey);if(pr?.Kind=="decision"&&runner.AcceptsDecision(pr,input,memory)){var reply=runner.Run(pr,input,language,memory,true);if(reply!=null)return reply;}}
  var frequency=g.Documents.SelectMany(d=>d.Patterns.SelectMany(p=>p.Tokens).Distinct()).GroupBy(t=>t).ToDictionary(x=>x.Key,x=>x.Count());
  double Weight(string t)=>1+Math.Log(1+(double)g.Documents.Count/(1+frequency.GetValueOrDefault(t)));
  var ranked=new List<(IntentDocument Doc,double Score,string Method)>();
  foreach(var d in g.Documents){if(category.HasValue&&!d.Questions.Any(q=>q.Intent.CategoryId==category))continue;if(d.InLanguage(language)==null)continue;
   double best=0;string method="weighted";
   foreach(var p in d.Patterns){if(p.Text==canonical){best=1;method="exact-or-synonym";break;}if(p.Tokens.Count==0||tokens.Count==0)continue;
    double hits=0;bool fuzzy=false;foreach(var t in p.Tokens){if(tokens.Contains(t))hits+=Weight(t);else if(t.Length>=4&& !tokens.Any(w=>frequency.ContainsKey(w)&&Normalize.Distance(t,w)<=1) &&tokens.Any(w=>w.Length>=4&&Normalize.Distance(t,w)<=(t.Length>=9?2:1))){hits+=.82*Weight(t);fuzzy=true;}}
    double coverage=hits/p.Tokens.Sum(Weight),precision=tokens.Sum(w=>p.Tokens.Contains(w)?Weight(w):p.Tokens.Any(t=>t.Length>=4&&w.Length>=4&&Normalize.Distance(t,w)<=(t.Length>=9?2:1))?.82*Weight(w):0)/tokens.Sum(Weight);
    double score=.68*coverage+.32*precision;
    if(coverage<.8)score*=.55;
    if(precision<.35)score*=.65;
    if(p.Keyword&&p.Tokens.Count==1&&frequency.GetValueOrDefault(p.Tokens.First())>12)score*=.7;
    if(score>best){best=score;method=fuzzy?"fuzzy-synonym":"weighted-keyword";}
   }
   if(d.Profile is {} profile){if(profile.Array("patterns").Any(p=>Regex.IsMatch(n,p.GetString()!,RegexOptions.IgnoreCase|RegexOptions.CultureInvariant,TimeSpan.FromMilliseconds(100)))){best=Math.Max(best,.96);method="conditional-intent";}var required=profile.Array("required").Select(x=>g.Lexicon.Apply(x.GetString()!)).ToArray();if(required.Length>0&&!required.Any(r=>canonical.Contains(r)))best=0;var excluded=profile.Array("excluded").Select(x=>Normalize.Text(x.GetString()!));if(excluded.Any(x=>n.Contains(x)))best=0;}
   ranked.Add((d,best,method));
  }
  var sorted=ranked.OrderByDescending(r=>r.Score).ThenByDescending(r=>Normalize.Tokens(r.Doc.Canonical).Count>0&&Normalize.Tokens(r.Doc.Canonical).All(tokens.Contains)).ToList();var first=sorted.FirstOrDefault();
  if(memory.PendingRule!=null&&(first.Doc==null||first.Score<.88)){
   var pending=g.Rules.FirstOrDefault(r=>r.Key==memory.PendingRule);if(pending!=null){var reply=runner.Run(pending,input,language,memory,true);if(reply!=null)return reply;}
  }
  if(first.Doc==null||first.Score<.78)return System("fallback","system.unknown","fallback",true);
  if(first.Score<.995&&sorted.Count>1&&sorted[1].Score>=first.Score-.055){var options=sorted.Take(3).Select(x=>x.Doc.InLanguage(language)?.Text).Where(x=>x!=null).Cast<string>().ToList();return new(g.Setting("clarify.answer",language),"system.clarification",0,"ambiguous",null,language,options,true);}
  Clear(memory);memory.LastIntentId=first.Doc.Id;var question=first.Doc.InLanguage(language)!;
  return new(question.Response.Text,first.Doc.Name,Math.Round(first.Score,3),first.Method,question,language,Suggest(g,first.Doc,language));
 }
 public static void Clear(ConversationMemory m){m.PendingRule=null;m.PendingSlot=null;m.Node=null;m.Slots.Clear();m.LastRule=null;}
 static List<string> Suggest(KnowledgeGraph g,IntentDocument d,string language)=>g.Documents.Where(x=>x.Id!=d.Id&&x.Questions.Any(q=>q.Intent.CategoryId==d.Questions[0].Intent.CategoryId)).Select(x=>x.InLanguage(language)?.Text).Where(x=>x!=null).Take(3).Cast<string>().ToList();
}
