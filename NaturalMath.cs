using System.Globalization;
using System.Text.RegularExpressions;

// Closed deterministic solvers. No code evaluation or external service is used.
public static class NaturalMath {
 static Regex Rx(string p)=>new(p,RegexOptions.IgnoreCase|RegexOptions.CultureInvariant,TimeSpan.FromMilliseconds(100));
 public static EngineResult? Reply(string input,string language,KnowledgeGraph g,ConversationMemory memory){
  if(!g.Rules.Any(r=>r.Key=="calc.arithmetic"))return null;
  var s=NumberWords.Replace(Normalize.Numbers(input).ToLowerInvariant());bool ar=language=="ar";
  EngineResult Result(string text,string intent,Dictionary<string,double>? values,bool failed=false){AdvancedEngine.Clear(memory);memory.LastIntentId=null;var rule=g.Rules.FirstOrDefault(r=>r.Key==intent);return new(text,failed?"system.clarification":intent,failed?0:1,failed?"math-validation":"symbolic-calculation",rule==null?null:g.QuestionForRule(rule,language),language,[],failed,false,values,intent.Replace("calc.",""),intent=="calc.linear"?"problem_solving":"calculation");}
  var equation=Rx(@"(?<left>[-+\d.x\s*/()]+)=(?<right>[-+\d.x\s*/()]+)").Match(s);
  if(equation.Success&&Rx(@"\bx\b|\dx").IsMatch(equation.Value)){
   try{var left=new LinearParser(equation.Groups["left"].Value).Parse();var right=new LinearParser(equation.Groups["right"].Value).Parse();double a=left.A-right.A,b=right.B-left.B;
    if(Math.Abs(a)<1e-12)return Result(ar?(Math.Abs(b)<1e-12?"المعادلة هوية ولها حلول لا نهائية ضمن المجال الحقيقي.":"المعادلة متناقضة ولا يوجد حل."):(Math.Abs(b)<1e-12?"This equation is an identity with infinitely many real solutions.":"This equation is inconsistent and has no solution."),"calc.linear",null,true);
    double x=b/a;if(!double.IsFinite(x)||Math.Abs(x)>1e12)throw new ArgumentException();string answer=ar?$"نجمع حدود x والثوابت مع إجراء نفس العملية للطرفين: {a:G8}x = {b:G8}. نقسم على {a:G8}: x = {x:G10}. تحقق بالتعويض في الطرفين.":$"Collect x terms and constants using the same operation on both sides: {a:G8}x = {b:G8}. Divide by {a:G8}: x = {x:G10}. Check by substituting into both sides.";return Result(answer,"calc.linear",new(){{"x",x},{"coefficient",a},{"constant",b}});
   }catch(ArgumentException){return Result(ar?"أدعم معادلة خطية بمتغير x واحد ومعاملات عددية، مثل 3x + 9 = 24. لا تقسم على متغير ولا تستخدم أسساً غير خطية.":"Use a linear equation in one variable x with numeric coefficients, such as 3x + 9 = 24. Variable divisors and nonlinear powers are unsupported.","calc.linear",null,true);}
  }
  if(s.Contains('=')&&s.Contains('x')&&Rx(@"solve|equation|حل|معادل").IsMatch(s))return Result(ar?"لم أتعرف على معادلة خطية صالحة. اكتب مثلاً 3x + 9 = 24.":"I could not parse a supported linear equation. Try 3x + 9 = 24.","calc.linear",null,true);
  var percent=Rx(@"(?<![\p{L}\d.])(?<p>-?\d+(?:\.\d+)?)\s*(?:%|percent|بالمئة|بالمئه)\s*(?:of|من)\s*(?<n>-?\d+(?:\.\d+)?)(?![\p{L}\d]|\.\d)").Match(s);
  if(percent.Success){double p=double.Parse(percent.Groups["p"].Value,CultureInfo.InvariantCulture),n=double.Parse(percent.Groups["n"].Value,CultureInfo.InvariantCulture);if(Math.Abs(p)>1e9||Math.Abs(n)>1e12)return Result(ar?"القيم خارج حدود الحساب المدعوم.":"Values exceed the supported calculation limits.","calc.percentage",null,true);double value=p/100*n;return Result(ar?$"{p:G8}% من {n:G10} = ({p:G8} ÷ 100) × {n:G10} = {value:G10}.":$"{p:G8}% of {n:G10} = ({p:G8} / 100) × {n:G10} = {value:G10}.","calc.percentage",new(){{"result",value},{"percentage",p},{"base",n}});}
  return null;
 }
 readonly record struct Linear(double A,double B){public static Linear operator +(Linear x,Linear y)=>new(x.A+y.A,x.B+y.B);public static Linear operator -(Linear x,Linear y)=>new(x.A-y.A,x.B-y.B);}
 sealed class LinearParser {
  readonly string text;int position,steps;public LinearParser(string raw){text=Rx(@"(?<=\d)\s*(?=x|\()|(?<=x)\s*(?=\()|(?<=\))\s*(?=x|\d|\()").Replace(raw,"*").Replace(" ","");if(text.Length>300||Rx(@"[^\d.x+*/()\-]").IsMatch(text))throw new ArgumentException();}
  void Limit(){if(++steps>500)throw new ArgumentException();}bool Eat(char c){Limit();if(position<text.Length&&text[position]==c){position++;return true;}return false;}
  public Linear Parse(){var value=Sum();if(position!=text.Length||!double.IsFinite(value.A)||!double.IsFinite(value.B))throw new ArgumentException();return value;}
  Linear Sum(){var value=Product();while(position<text.Length){if(Eat('+'))value+=Product();else if(Eat('-'))value-=Product();else break;}return value;}
  Linear Product(){var value=Atom();while(position<text.Length){if(Eat('*')){var b=Atom();if(value.A!=0&&b.A!=0)throw new ArgumentException();value=new(value.A*b.B+b.A*value.B,value.B*b.B);}else if(Eat('/')){var b=Atom();if(b.A!=0||b.B==0)throw new ArgumentException();value=new(value.A/b.B,value.B/b.B);}else break;}return value;}
  Linear Atom(){Limit();if(Eat('+'))return Atom();if(Eat('-')){var v=Atom();return new(-v.A,-v.B);}if(Eat('(')){var v=Sum();if(!Eat(')'))throw new ArgumentException();return v;}if(Eat('x'))return new(1,0);int start=position;while(position<text.Length&&(char.IsDigit(text[position])||text[position]=='.'))position++;if(start==position||!double.TryParse(text[start..position],NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out var number)||number>1e12)throw new ArgumentException();return new(0,number);}
 }
}
