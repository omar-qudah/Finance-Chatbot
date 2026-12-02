using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

public record FunctionResult(string Answer,Dictionary<string,double>? Values,bool Invalid=false,bool Missing=false);
public static class CalculationFunctions {
 static Regex Rx(string pattern)=>new(pattern,RegexOptions.IgnoreCase|RegexOptions.CultureInvariant,TimeSpan.FromMilliseconds(100));
 public static FunctionResult? Run(JsonElement definition,string input,string language){
  var kind=definition.Text("aggregate");if(kind is not("weighted" or "gpa" or "grade" or "variance" or "deviation" or "range"))return null;
  bool ar=language=="ar";
  FunctionResult Bad()=>new(ar?"القيم غير صالحة. استخدم أوزاناً موجبة، وعلامات ضمن السلم، ومدى رقمياً محدوداً.":"Invalid values. Use positive weights, grades within the scale, and bounded finite numbers.",null,true);
  FunctionResult Ask()=>new(definition.Local("prompt",language),null,Missing:true);
  if(Rx(@"\b(?:nan|infinity)\b|(?<=\d)e[+-]?\d|\d+(?:\.\d+){2,}").IsMatch(input))return Bad();
  if(kind=="grade"){
   var m=Rx(@"(?:earned|score|حصلت|علامتي|علامه|علامة)\s*[:=]?\s*(?<a>-?\d+(?:\.\d+)?)\s*(?:out of|of|/|من)\s*(?<b>-?\d+(?:\.\d+)?)").Match(input);if(!m.Success)return Ask();
   var earned=double.Parse(m.Groups["a"].Value,CultureInfo.InvariantCulture);var possible=double.Parse(m.Groups["b"].Value,CultureInfo.InvariantCulture);if(possible<=0||earned<0||earned>possible||possible>1e9)return Bad();double percentage=100*earned/possible;
   return new(ar?$"العلامة = {percentage:0.####}% = المحصل ÷ الممكن × 100. لم أحولها لتقدير حرفي لأن سلم المؤسسة يختلف.":$"Grade = {percentage:0.####}% = earned / possible × 100. No letter grade is assumed; institutional scales vary.",new(){{"percentage",percentage}});
  }
  if(kind is "weighted" or "gpa"){
   double scale=definition.Number("defaultScale",4);var sm=Rx(@"(?:scale|سلم|السلم)\s*[:=]?\s*(\d+(?:\.\d+)?)").Match(input);if(sm.Success)scale=double.Parse(sm.Groups[1].Value,CultureInfo.InvariantCulture);
   if(kind=="gpa"&&!definition.Array("scales").Any(s=>s.Number("maximum",-1)==scale))return Bad();
   var pairs=Rx(@"(?<![\p{L}\d.])(?<value>-?\d+(?:\.\d+)?|[A-F][+-]?)\s*:\s*(?<weight>-?\d+(?:\.\d+)?)(?![\p{L}\d]|\.\d)").Matches(input);if(pairs.Count==0)return Ask();if(pairs.Count>100)return Bad();
   var rawPairs=Rx(@"(?<key>[^\s,:]+)\s*:\s*[^\s,;]+").Matches(input).Where(m=>!new[]{"scale","سلم","السلم"}.Contains(m.Groups["key"].Value.ToLowerInvariant())).Count();if(rawPairs!=pairs.Count)return Bad();
   double weighted=0,sum=0;var scaleDefinition=definition.Array("scales").FirstOrDefault(s=>s.Number("maximum",-1)==scale);
   foreach(Match p in pairs){var raw=p.Groups["value"].Value;double value;if(!double.TryParse(raw,NumberStyles.Float,CultureInfo.InvariantCulture,out value)){
     if(kind!="gpa"||!scaleDefinition.TryGetProperty("letters",out var letters)||!letters.TryGetProperty(raw.ToUpperInvariant(),out var gp))return Bad();value=gp.GetDouble();}
    var weight=double.Parse(p.Groups["weight"].Value,CultureInfo.InvariantCulture);if(weight<=0||weight>1000||Math.Abs(value)>1e9||kind=="gpa"&&(value<0||value>scale))return Bad();weighted+=value*weight;sum+=weight;
   }
   double result=weighted/sum;if(!double.IsFinite(result))return Bad();
   if(kind=="gpa")return new(ar?$"المعدل GPA = {result:0.####} من {scale}، ومجموع الساعات {sum:0.##}. مجموع (نقاط المقرر × ساعاته) ÷ مجموع الساعات. السلم المستخدم مثال قابل للضبط وليس قاعدة موحدة لكل الجامعات.":$"GPA = {result:0.####} on a {scale}-point scale; credits = {sum:0.##}. Sum(grade points × credits) / sum(credits). The configured example scale is not a universal institutional policy.",new(){{"gpa",result},{"credits",sum},{"scale",scale}});
   return new(ar?$"المتوسط الموزون = {result:0.####}؛ مجموع (القيمة × الوزن) ÷ مجموع الأوزان.":$"Weighted average = {result:0.####}; sum(value × weight) / sum(weights).",new(){{"result",result},{"weight",sum}});
  }
  var values=Rx(@"(?<![\p{L}\d.])-?\d+(?:\.\d+)?(?![\p{L}\d]|\.\d)").Matches(input).Select(m=>double.Parse(m.Value,CultureInfo.InvariantCulture)).ToArray();
  if(values.Length==0)return Ask();if(values.Length>100||values.Any(v=>Math.Abs(v)>1e9))return Bad();
  if(kind=="range"){double range=values.Max()-values.Min();return new(ar?$"المدى = {range:0.####}؛ أكبر قيمة ناقص أصغر قيمة.":$"Range = {range:0.####}; maximum minus minimum.",new(){{"range",range}});}
  bool sample=Rx(@"\b(sample)\b|عينة|عينه").IsMatch(input);if(values.Length<(sample?2:1))return Bad();double mean=values.Average(),variance=values.Sum(v=>(v-mean)*(v-mean))/(values.Length-(sample?1:0)),deviation=Math.Sqrt(variance);string label=sample?(ar?"عينة: القسمة على n−1":"sample: divide by n−1"):(ar?"مجتمع: القسمة على n":"population: divide by n");
  return new(ar?$"التباين = {variance:0.####}، والانحراف المعياري = {deviation:0.####} ({label}). نحسب فروق القيم عن المتوسط ثم نربعها ونجمعها.":$"Variance = {variance:0.####}; standard deviation = {deviation:0.####} ({label}). Square each deviation from the mean, sum, then divide by the stated count.",new(){{"variance",variance},{"deviation",deviation},{"mean",mean}});
 }
}
