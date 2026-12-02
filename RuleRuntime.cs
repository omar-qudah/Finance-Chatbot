using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

public sealed class RuleRuntime(KnowledgeGraph graph) {
 static readonly TimeSpan Timeout=TimeSpan.FromMilliseconds(100);
 static readonly System.Collections.Concurrent.ConcurrentDictionary<string,Regex> patterns=new();
 static Regex Rx(string s){if(patterns.Count>512)patterns.Clear();return patterns.GetOrAdd(s,static p=>new Regex(p,RegexOptions.IgnoreCase|RegexOptions.CultureInvariant,Timeout));}
 string Numbers(string s){s=Regex.Replace(Normalize.Numbers(s),"[\\u064B-\\u065F\\u0670\\u0640]","").Replace('أ','ا').Replace('إ','ا').Replace('آ','ا');s=NumberWords.Replace(s.ToLowerInvariant());if(graph.Settings.TryGetValue("number.aliases",out var data)){foreach(var p in JsonSerializer.Deserialize<Dictionary<string,string>>(data)!.OrderByDescending(p=>p.Key.Length))s=Rx(@"(?<![\p{L}\p{N}])"+Regex.Escape(p.Key)+@"(?![\p{L}\p{N}])").Replace(s,p.Value);}return s;}
 public bool AcceptsDecision(RuleDefinition rule,string input,ConversationMemory memory){var d=JsonDocument.Parse(rule.Json).RootElement;if(memory.Node==null)return false;var node=d.GetProperty("nodes").GetProperty(memory.Node);return node.Array("options").Any(o=>o.Array("aliases").Any(a=>graph.Lexicon.Apply(a.GetString()!)==graph.Lexicon.Apply(input)))||node.Text("numberNext")!=""&&double.TryParse(Numbers(input).Trim(),NumberStyles.Float,CultureInfo.InvariantCulture,out _);}
 public RuleDefinition? FindStart(string input,string canonical,ConversationMemory memory){
  var numericText=Numbers(input);bool numeric=Rx(@"\d").IsMatch(numericText);

  foreach(var r in graph.Rules.Where(r=>r.Kind!="knowledge").OrderByDescending(r=>JsonDocument.Parse(r.Json).RootElement.Number("priority",0))){var d=JsonDocument.Parse(r.Json).RootElement;
   if(d.Text("aggregate")=="arithmetic"){
    var expr=numericText;foreach(var prefix in d.Array("prefixes").Select(x=>x.GetString()!))expr=Rx("^"+Regex.Escape(prefix)+@"\s*").Replace(expr,"");
    if(Rx(@"^\s*[-+\d().\s*/^]+\s*$").IsMatch(expr)&&Rx(@"[+*/^()-]").IsMatch(expr)&&numeric)return r;continue;
   }
   bool alias=d.Array("aliases").Any(a=>{var phrase=graph.Lexicon.Apply(a.GetString()!);return (" "+canonical+" ").Contains(" "+phrase+" ") || (" "+Normalize.Text(input)+" ").Contains(" "+Normalize.Text(a.GetString()!)+" ");});
   var triggerText=numericText;if(d.Text("ignoreTriggerNumbers") is {Length:>0} ignored)triggerText=Rx(Regex.Escape(ignored).Replace("/",@"\s*[/ ]\s*")).Replace(triggerText,"");
   bool hasNumber=Rx(@"\d").IsMatch(triggerText);
   if(alias&&(r.Kind=="decision"||hasNumber||graph.Matches("calculate.pattern",Normalize.Text(input))))return r;
  }
  if(memory.LastRule!=null&&numeric&&graph.Matches("change.pattern",Normalize.Text(input))&&!graph.Documents.Any(doc=>doc.Id!=memory.LastIntentId&&(" "+canonical+" ").Contains(" "+doc.Canonical+" ")))return graph.Rules.FirstOrDefault(r=>r.Key==memory.LastRule);
  return null;
 }
 public EngineResult? Run(RuleDefinition rule,string input,string language,ConversationMemory memory,bool pending){
  var d=JsonDocument.Parse(rule.Json).RootElement;var q=graph.QuestionForRule(rule,language);var numberText=Numbers(input);bool reuse=memory.LastRule==rule.Key&&graph.Matches("change.pattern",Normalize.Text(input));
  EngineResult Make(string text,string method,List<string>? suggestions=null,bool failed=false,Dictionary<string,double>? values=null){if(method=="calculation"&&!failed&&values!=null){memory.LastCalculationInput=input;var currency=Rx(@"[$€£]|\b(?:USD|JOD|EUR|GBP)\b|دينار|دولار").Match(input);if(currency.Success)text+="\n"+(language=="ar"?"وحدة المبالغ كما وردت في السؤال: ":"Amount unit as supplied: ")+currency.Value+".";}return new(text,failed?"system.clarification":rule.Key,failed?0:1,method,q,language,suggestions??[],failed,pending||reuse,values,rule.Key,rule.Kind=="decision"?"how_to":"calculation");}
  if(rule.Kind=="decision"){
   if(!pending||memory.PendingRule!=rule.Key){AdvancedEngine.Clear(memory);memory.PendingRule=rule.Key;memory.Node=d.Text("start");}
   else{
    var node=d.GetProperty("nodes").GetProperty(memory.Node!);JsonElement? selected=null;
    foreach(var option in node.Array("options"))if(option.Array("aliases").Any(a=>graph.Lexicon.Apply(a.GetString()!)==graph.Lexicon.Apply(input))){selected=option;break;}
    if(selected.HasValue)memory.Node=selected.Value.Text("next");
    else if(node.Text("numberNext")!=""&&double.TryParse(numberText.Trim(),NumberStyles.Float,CultureInfo.InvariantCulture,out var num)&&num>=node.Number("min",0)&&num<=node.Number("max",10000)){memory.Slots[node.Text("slot","value")]=num;memory.Node=num<=node.Number("threshold",2)?node.Text("numberNext"):node.Text("elseNext");}
    else return Make(graph.Setting("choice.invalid",language)+"\n"+node.Local("text",language),"decision-clarification",node.Array("options").Select(x=>x.Local("label",language)).ToList(),true);
   }
   var current=d.GetProperty("nodes").GetProperty(memory.Node!);var answer=current.Local("text",language);var choices=current.Array("options").Select(x=>x.Local("label",language)).ToList();
   if(current.TryGetProperty("terminal",out var terminal)&&terminal.GetBoolean()){memory.PendingRule=null;memory.Node=null;memory.LastIntentId=rule.IntentId;}
   return Make(answer,"decision-tree",choices);
  }
  if(!pending&&!reuse){memory.Slots.Clear();memory.PendingSlot=null;memory.PendingRule=null;memory.Node=null;memory.LastCalculationInput=null;memory.LastIntentId=rule.IntentId;memory.LastRule=rule.Key;}
  if(rule.Key is "calc.circle" or "calc.rectangle"){
   numberText=Rx(@"(?<=\d)(cm|mm|km|m|سم|ملم|متر|م)\b").Replace(numberText," $1");
   var units=Rx(@"\b(?:centimeters?|centimetres?|cm|millimeters?|millimetres?|mm|kilometers?|kilometres?|km|meters?|metres?|m|سم|ملم|متر|م|feet|foot|inches?|ft)\b").Matches(numberText).Select(m=>m.Value.ToLowerInvariant()).Select(u=>u is "سم"||u.StartsWith("cent")||u=="cm"?"cm":u is "ملم"||u.StartsWith("milli")||u=="mm"?"mm":u.StartsWith("kilo")||u=="km"?"km":u is "feet" or "foot" or "ft"?"ft":u is "inch" or "inches" or "in"?"in":"m").Distinct().ToList();
   if(Rx(@"\d\s*in\b(?!\s+(?:meters?|metres?|centimeters?|centimetres?|cm|mm|km))").IsMatch(numberText)&&!units.Contains("in"))units.Add("in");
   if(units.Count>1)return Make(language=="ar"?"استخدم وحدة طول واحدة متسقة قبل الحساب؛ المدخلات تخلط وحدات مختلفة.":"Use one consistent length unit before calculating; the input mixes different units.","calculation-validation",failed:true);
  }
  if(Rx(@"\b(?:nan|infinity|million|billion|half|quarter)\b|مليون|مليار|نصف(?!\s*(?:سنوي|القطر|قطر))|ربع(?!\s+سنوي)|(?<=\d)e[+-]?\d|\d+(?:\.\d+){2,}").IsMatch(numberText))return Make(graph.Setting("calculation.invalid",language),"calculation-validation",failed:true);
  var function=CalculationFunctions.Run(d,numberText,language);
  if(function!=null){if(function.Invalid)return Make(function.Answer,"calculation-validation",failed:true);if(function.Missing){memory.PendingRule=rule.Key;return Make(function.Answer,"slot-filling");}AdvancedEngine.Clear(memory);memory.LastRule=rule.Key;memory.LastIntentId=rule.IntentId;return Make(function.Answer,"calculation",values:function.Values);}

  if(d.Text("aggregate")=="arithmetic"){
   string expr=numberText;foreach(var prefix in d.Array("prefixes").Select(x=>x.GetString()!))expr=Rx("^"+Regex.Escape(prefix)+@"\s*").Replace(expr,"");
   try{var value=RuleMath.Evaluate(expr);AdvancedEngine.Clear(memory);memory.LastIntentId=rule.IntentId;return Make(Format(d.Local("answer",language),new Dictionary<string,double>{{"result",value}}),"calculation",values:new(){{"result",value}});}catch(ArgumentException){return Make(graph.Setting("calculation.invalid",language),"calculation-validation",failed:true);}
  }
  var slots=d.Array("slots").ToList();
  if(d.Text("aggregate") is "mean" or "median"){
   var values=Rx(@"(?<![\p{L}\d.])-?\d+(?:\.\d+)?(?![\p{L}\d]|\.\d)").Matches(numberText).Select(m=>double.Parse(m.Value,CultureInfo.InvariantCulture)).ToArray();
   if(values.Length<2||values.Length>100||values.Any(v=>Math.Abs(v)>1e9)){memory.PendingRule=rule.Key;return Make(d.Local("prompt",language),"slot-filling");}
   var ordered=values.OrderBy(x=>x).ToArray();double result=d.Text("aggregate")=="mean"?values.Average():ordered.Length%2==1?ordered[ordered.Length/2]:(ordered[ordered.Length/2-1]+ordered[ordered.Length/2])/2;
   memory.PendingRule=null;memory.LastRule=rule.Key;memory.LastIntentId=rule.IntentId;return Make(Format(d.Local("answer",language),new Dictionary<string,double>{{"result",result},{"count",values.Length}}),"calculation",values:new(){{"result",result}});
  }
  bool captured=false;var invalid=new List<string>();
  var combinedDuration=Rx(@"(?<y>-?\d+(?:\.\d+)?)\s*(?:years?|سنوات|سنه|سنة|سنين|عام)\s*(?:and|و)?\s*(?<m>-?\d+(?:\.\d+)?)\s*(?:months?|شهر|اشهر|أشهر)").Match(numberText);
  foreach(var slot in slots)if(slot.TryGetProperty("values",out var named))foreach(var value in named.EnumerateObject().OrderByDescending(v=>v.Name.Length))if(Rx(@"(?<![\p{L}])"+Regex.Escape(value.Name)+@"(?![\p{L}])").IsMatch(numberText)){memory.Slots[slot.Text("name")]=value.Value.GetDouble();captured=true;break;}
  foreach(var slot in slots){var name=slot.Text("name");foreach(var pattern in slot.Array("patterns")){var m=Rx(@"(?<![\p{L}\p{N}])(?:و)?(?:"+pattern.GetString()+@")(?![\p{L}\p{N}]|\.\d)").Match(numberText);if(!m.Success)continue;var str=m.Groups["value"].Success?m.Groups["value"].Value:m.Groups[1].Value;if(!double.TryParse(str,NumberStyles.Float,CultureInfo.InvariantCulture,out var value))continue;
     if(name=="months"&&m.Groups["years"].Success)value*=12;
     if(name=="years"&&m.Groups["months"].Success)value/=12;
     if((name is "years" or "months")&&combinedDuration.Success){var y=double.Parse(combinedDuration.Groups["y"].Value,CultureInfo.InvariantCulture);var mo=double.Parse(combinedDuration.Groups["m"].Value,CultureInfo.InvariantCulture);if(y<0||mo<0){invalid.Add(slot.Local("label",language));continue;}value=name=="months"?y*12+mo:y+mo/12;}
     if(value<slot.Number("min",double.MinValue)||value>slot.Number("max",double.MaxValue)||slot.TryGetProperty("integer",out var whole)&&whole.GetBoolean()&&Math.Abs(value-Math.Round(value))>1e-9){invalid.Add(slot.Local("label",language));continue;}
     memory.Slots[name]=value;captured=true;break;}}
  // A bare number only fills an explicitly requested slot; it is never guessed into unrelated fields.
  if(pending&&memory.PendingSlot!=null&&double.TryParse(numberText.Trim(),NumberStyles.Float,CultureInfo.InvariantCulture,out var bare)){
   var slot=slots.FirstOrDefault(s=>s.Text("name")==memory.PendingSlot);if(slot.ValueKind!=JsonValueKind.Undefined){if(bare>=slot.Number("min",double.MinValue)&&bare<=slot.Number("max",double.MaxValue)){memory.Slots[memory.PendingSlot]=bare;captured=true;}else invalid.Add(slot.Local("label",language));}
  }
  if(invalid.Count>0)return Make(graph.Setting("calculation.invalid",language)+" "+string.Join(", ",invalid),"calculation-validation",failed:true);
  if(d.TryGetProperty("defaults",out var defaults))foreach(var p in defaults.EnumerateObject())if(!memory.Slots.ContainsKey(p.Name))memory.Slots[p.Name]=p.Value.GetDouble();
  var missing=slots.Where(s=>!memory.Slots.ContainsKey(s.Text("name"))).ToList();
  if(missing.Count>0){memory.PendingRule=rule.Key;memory.LastRule=rule.Key;memory.PendingSlot=missing[0].Text("name");string prompt=missing[0].Local("prompt",language);if(pending&&!captured)prompt=graph.Setting("slot.invalid",language)+"\n"+prompt;return Make(prompt,pending&&!captured?"slot-clarification":"slot-filling",failed:pending&&!captured);}
  try{
   var calculated=new Dictionary<string,double>(memory.Slots);JsonElement formulaBlock=d;
   foreach(var c in d.Array("cases"))if(RuleMath.Evaluate(c.Text("when"),calculated)!=0){if(c.TryGetProperty("invalid",out var invalidCase)&&invalidCase.GetBoolean())return Make(c.Local("answer",language),"calculation-validation",failed:true);formulaBlock=c;break;}
   foreach(var f in formulaBlock.GetProperty("formulas").EnumerateObject())calculated[f.Name]=RuleMath.Evaluate(f.Value.GetString()!,calculated);
   string answer=Format(formulaBlock.Local("answer",language),calculated);if(answer.Length==0)answer=Format(d.Local("answer",language),calculated);
   memory.PendingRule=null;memory.PendingSlot=null;memory.LastRule=rule.Key;memory.LastIntentId=rule.IntentId;
   return Make(answer,"calculation",values:calculated);
  }catch(Exception e)when(e is ArgumentException or ArithmeticException or OverflowException){memory.PendingRule=rule.Key;return Make(graph.Setting("calculation.invalid",language),"calculation-validation",failed:true);}
 }
 static string Format(string text,IReadOnlyDictionary<string,double> values)=>Regex.Replace(text,@"\{([A-Za-z_][A-Za-z_0-9]*)(?::([^}]+))?\}",m=>values.TryGetValue(m.Groups[1].Value,out var v)?v.ToString(m.Groups[2].Success?m.Groups[2].Value:"0.##",CultureInfo.InvariantCulture):m.Value);
}
