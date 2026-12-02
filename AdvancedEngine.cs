using System.Text.Json;
using System.Text.RegularExpressions;

public sealed class AdvancedEngine(BotDb db) {
 public async Task<EngineResult> Reply(string input,string language,int? category,ConversationMemory memory,KnowledgeGraph? graph=null){
  try{return await ReplyCore(input,language,category,memory,graph);}catch(RegexMatchTimeoutException){var g=graph??await KnowledgeGraphCache.Get(db);Clear(memory);memory.LastIntentId=null;return new(g.Setting("clarify.answer",memory.Language),"system.clarification",0,"rule-timeout",null,memory.Language,[],true);}
 }
 async Task<EngineResult> ReplyCore(string input,string language,int? category,ConversationMemory memory,KnowledgeGraph? graph){
  var g=graph??await KnowledgeGraphCache.Get(db);var n=Normalize.Text(input);var subject=Regex.Replace(input,@"\bwhat\s+(?:does|do)\s+(.*?)\s+mean\b","$1",RegexOptions.IgnoreCase);var canonical=g.Lexicon.Apply(subject);var tokens=Normalize.Tokens(canonical);bool ar=Regex.IsMatch(input,@"[\u0621-\u064A\u066E-\u06D3]");
  var requestedLanguage=QuestionPurpose.RequestedLanguage(input);if(requestedLanguage!=null)language=requestedLanguage;else if(ar)language="ar";else if(Regex.IsMatch(input,"[A-Za-z]"))language="en";else language=memory.Language;
  memory.Language=language;
  EngineResult System(string key,string intent,string method,bool unanswered=false)=>new(g.Setting(key,language),intent,0,method,null,language,[],unanswered);
  if(g.Matches("reset",n)){Clear(memory);memory.LastIntentId=null;return System("reset.answer","system.reset","reset");}
  if(g.Matches("greeting.pattern",n))return System("greeting.answer","system.greeting","greeting");
  if(g.Matches("help.pattern",n))return System("help.answer","system.help","help");
  if(g.Matches("outside.pattern",n)||g.Matches("advice.pattern",n)){Clear(memory);memory.LastIntentId=null;return System("outside.answer","system.out_of_domain","boundary",true);}
  if(Regex.IsMatch(input,@"\b(?:current|today|live|latest|tomorrow|next week)\b.*\b(?:price|stock|exchange rate|market quote)\b|\b(?:price|quote)\b.*\b(?:today|now|tomorrow|next week)\b",RegexOptions.IgnoreCase)||g.Matches("live.pattern",n))return System("sensitive","system.time_sensitive","time-sensitive",true);
  var priorityRunner=new RuleRuntime(g);if(memory.PendingRule is {} choiceKey){var choiceRule=g.Rules.FirstOrDefault(r=>r.Key==choiceKey&&r.Kind=="decision");if(choiceRule!=null&&priorityRunner.AcceptsDecision(choiceRule,input,memory)){var choice=priorityRunner.Run(choiceRule,input,language,memory,true);if(choice!=null)return choice;}}var startedDecision=priorityRunner.FindStart(input,canonical,memory);if(startedDecision?.Kind=="decision"){var decision=priorityRunner.Run(startedDecision,input,language,memory,false);if(decision!=null)return decision;}
  var naturalMath=NaturalMath.Reply(input,language,g,memory);if(naturalMath!=null)return naturalMath;
  var purposeReply=g.PurposeKnowledge.Reply(input,language,memory,g,category);if(purposeReply!=null)return purposeReply;
  if(g.Matches("ambiguous.pattern",n))return System("ambiguous.answer","system.clarification","ambiguous",true);
  var last=g.Documents.FirstOrDefault(d=>d.Id==memory.LastIntentId);if(category.HasValue&&last!=null&&!last.Questions.Any(q=>q.Intent.CategoryId==category)){last=null;memory.LastIntentId=null;}
  if(last!=null&&(g.Matches("switch.en",n)||g.Matches("switch.ar",n)||g.Matches("example.pattern",n)||g.Matches("elaborate.pattern",n))){
   var previousRule=g.Rules.FirstOrDefault(r=>r.Key==memory.LastRule&&r.Kind=="calculation");
   if(previousRule!=null&&memory.LastCalculationInput!=null&&!g.Matches("example.pattern",n)){var repeated= new RuleRuntime(g).Run(previousRule,memory.LastCalculationInput,language,memory,true);if(repeated!=null)return repeated;}
   var q=last.InLanguage(language);if(q==null)return System("translation.answer","system.clarification","translation-unavailable");
   if(g.Matches("example.pattern",n)){var example=last.Profile?.Local("example",language);if(string.IsNullOrWhiteSpace(example))return System("example.missing","system.clarification","context-clarification");return new(example,last.Name,1,"context-example",q,language,Suggest(g,last,language),false,true,null,last.Canonical,"examples");}
   return new(q.Response.Text,last.Name,1,"context-follow-up",q,language,Suggest(g,last,language),false,true,null,last.Canonical,QuestionPurpose.Detect(input));
  }
  // Explicit independent requests are detected; a comparison remains one purpose.
  if(!g.Matches("purpose.comparison",n)&&Regex.IsMatch(input,@"\b(?:and|also explain)\b|;|وكمان",RegexOptions.IgnoreCase)){
   var parts=Regex.Split(input,@"\b(?:and(?: also)?|also explain)\b|;|وكمان",RegexOptions.IgnoreCase).Where(x=>x.Trim().Length>0).Take(3).ToArray();
   bool dependentClause=parts.Skip(1).Any(part=>Regex.IsMatch(part,@"\b(?:it|its|this|that|they|them)\b|(?:^| )(?:هذا|ذلك|هي|هو)(?: |$)",RegexOptions.IgnoreCase));
   bool explicitRequests=Regex.IsMatch(input,@"\b(?:and also|also explain)\b|;|وكمان",RegexOptions.IgnoreCase)||!dependentClause&&parts.All(part=>{var significant=Normalize.Tokens(g.Lexicon.Apply(part));return g.Documents.Any(doc=>{var title=doc.TitleTokens;return title.Count>0&&title.All(significant.Contains);});});
   if(parts.Length>1&&explicitRequests)return new(g.Setting("multiple.answer",language),"system.multiple_intents",0,"multiple-intent-clarification",null,language,parts.Select(x=>x.Trim()).ToList(),true);
  }
  var runner=new RuleRuntime(g);
  var fresh=runner.FindStart(input,canonical,memory);
  if(fresh!=null){var reply=runner.Run(fresh,input,language,memory,false);if(reply!=null)return reply;}
  if(memory.PendingRule is {} pendingKey){var pr=g.Rules.FirstOrDefault(r=>r.Key==pendingKey);if(pr?.Kind=="decision"&&runner.AcceptsDecision(pr,input,memory)){var reply=runner.Run(pr,input,language,memory,true);if(reply!=null)return reply;}}
  var frequency=g.TokenFrequency;
  var contextTokens=new HashSet<string>();
  if(g.Settings.TryGetValue("context.qualifiers",out var qualifiers)){foreach(var phrase in JsonSerializer.Deserialize<string[]>(qualifiers)!){var normalized=g.Lexicon.Apply(phrase);var contextWords=Normalize.Tokens(normalized);if(tokens.Count>contextWords.Count&&(" "+canonical+" ").Contains(" "+normalized+" "))foreach(var word in contextWords)contextTokens.Add(word);}}
  double Weight(string t)=>(contextTokens.Contains(t)?.18:1)*(1+Math.Log(1+(double)g.Documents.Count/(1+frequency.GetValueOrDefault(t))));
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
   if(d.Profile is {} profile){if(d.ConditionalPatterns.Any(pattern=>pattern.IsMatch(n))){best=Math.Max(best,.96);method="conditional-intent";}var required=profile.Array("required").Select(x=>g.Lexicon.Apply(x.GetString()!)).ToArray();if(required.Length>0&&!required.Any(r=>canonical.Contains(r)))best=0;var excluded=profile.Array("excluded").Select(x=>Normalize.Text(x.GetString()!));if(excluded.Any(x=>n.Contains(x)))best=0;}
   ranked.Add((d,best,method));
  }
  var sorted=ranked.OrderByDescending(r=>r.Method=="conditional-intent"?r.Doc.Profile?.Number("routingPriority",0)??0:0).ThenByDescending(r=>r.Score).ThenByDescending(r=>r.Doc.TitleTokens.Count>0&&r.Doc.TitleTokens.All(tokens.Contains)).ToList();var first=sorted.FirstOrDefault();
  if(memory.PendingRule!=null&&(first.Doc==null||first.Score<.88)&&!Regex.IsMatch(n,@"^(?:what|how|why|explain|define|كيف|شو|ما|اشرح|فهمني)\s",RegexOptions.IgnoreCase)){
   var pending=g.Rules.FirstOrDefault(r=>r.Key==memory.PendingRule);if(pending!=null){var reply=runner.Run(pending,input,language,memory,true);if(reply!=null)return reply;}
  }
  if(memory.PendingRule!=null&&Regex.IsMatch(n,@"^(?:what|how|why|explain|define|كيف|شو|ما|اشرح|فهمني)\s",RegexOptions.IgnoreCase))Clear(memory);
  if(first.Doc==null||first.Score<g.NumberSetting("matching.minimum",.78,.5,1)){Clear(memory);memory.LastIntentId=null;return System("fallback","system.unknown","fallback",true);}
  bool Named(IntentDocument doc){var title=Normalize.Tokens(doc.Canonical);return title.Count>0&&title.All(tokens.Contains);}
  double Tier((IntentDocument Doc,double Score,string Method) candidate)=>candidate.Method=="conditional-intent"?candidate.Doc.Profile?.Number("routingPriority",0)??0:0;
  bool specificNamedTopic=sorted.Count>1&&Named(first.Doc)&&(!Named(sorted[1].Doc)||first.Doc.TitleTokens.Count>sorted[1].Doc.TitleTokens.Count&&sorted[1].Doc.TitleTokens.IsSubsetOf(first.Doc.TitleTokens))&&tokens.Where(t=>!contextTokens.Contains(t)).All(first.Doc.TitleTokens.Contains);
  if(first.Score<.995&&sorted.Count>1&&Tier(first)==Tier(sorted[1])&&!specificNamedTopic&&sorted[1].Score>=first.Score-g.NumberSetting("matching.margin",.055,0,.3)){var options=sorted.Take(3).Select(x=>x.Doc.InLanguage(language)?.Text).Where(x=>x!=null).Cast<string>().ToList();return new(g.Setting("clarify.answer",language),"system.clarification",0,"ambiguous",null,language,options,true);}
  Clear(memory);memory.LastIntentId=first.Doc.Id;var question=first.Doc.InLanguage(language)!;
  var requiredPurpose=QuestionPurpose.Detect(input);var facetKey=requiredPurpose=="how_to"?"guidance":requiredPurpose=="examples"?"example":requiredPurpose;if(requiredPurpose is "causes" or "effects" or "benefits" or "disadvantages" or "how_to"){var facet=first.Doc.Profile?.Local(facetKey,language);if(string.IsNullOrWhiteSpace(facet))return new(language=="ar"?"تعرفت على الموضوع، لكن لا تتوفر إجابة موثقة لهذا الغرض تحديداً. اسأل عن التعريف أو موضوع آخر.":"I recognized the topic, but do not have a verified answer for this particular purpose. Ask its definition or another topic.","system.clarification",0,"unsupported-purpose",question,language,[],true,false,null,first.Doc.Canonical,requiredPurpose);return new(facet,first.Doc.Name,Math.Round(first.Score,3),"legacy-purpose/"+requiredPurpose,question,language,[],false,false,null,first.Doc.Canonical,requiredPurpose);}
  var answer=question.Response.Text;var purpose=new[]{"comparison","example","guidance","explanation"}.FirstOrDefault(p=>g.Matches("purpose."+p,n));
  if(purpose!=null){var specific=first.Doc.Profile?.Local(purpose,language);if(!string.IsNullOrWhiteSpace(specific))answer=specific;else if(purpose=="example")return new(g.Setting("example.missing",language),"system.clarification",0,"purpose-clarification",question,language,Suggest(g,first.Doc,language),true);}
  return new(answer,first.Doc.Name,Math.Round(first.Score,3),purpose==null?first.Method:first.Method+"/"+purpose,question,language,Suggest(g,first.Doc,language),false,false,null,first.Doc.Canonical,requiredPurpose);
 }
 public static void Clear(ConversationMemory m){m.PendingRule=null;m.PendingSlot=null;m.Node=null;m.Slots.Clear();m.LastRule=null;m.LastCalculationInput=null;m.LastTopicKey=null;m.LastPurpose=null;m.LastComparisonKeys.Clear();}
 static List<string> Suggest(KnowledgeGraph g,IntentDocument d,string language)=>g.Documents.Where(x=>x.Id!=d.Id&&x.Questions.Any(q=>q.Intent.CategoryId==d.Questions[0].Intent.CategoryId)).Select(x=>x.InLanguage(language)?.Text).Where(x=>x!=null).Take(3).Cast<string>().ToList();
}
