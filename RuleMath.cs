using System.Globalization;
using System.Text.RegularExpressions;

// Closed arithmetic grammar: never evaluates C#, JavaScript, SQL or arbitrary code.
public sealed class RuleMath {
 readonly string[] tokens; readonly IReadOnlyDictionary<string,double> vars;int index;
 RuleMath(string input,IReadOnlyDictionary<string,double> values){
  var matches=Regex.Matches(input,@"\d+(?:\.\d+)?(?:[eE][+-]?\d+)?|[A-Za-z_][A-Za-z_0-9]*|==|!=|<=|>=|[+*/^(),?:<>\-]",RegexOptions.CultureInvariant,TimeSpan.FromMilliseconds(100));
  if(string.Concat(matches.Select(m=>m.Value))!=Regex.Replace(input,@"\s+",""))throw new ArgumentException("Unsupported arithmetic syntax.");
  tokens=matches.Select(m=>m.Value).ToArray();vars=values;if(tokens.Length>160)throw new ArgumentException("Expression is too long.");
 }
 public static double Evaluate(string input,IReadOnlyDictionary<string,double>? values=null){var p=new RuleMath(input,values??new Dictionary<string,double>());var result=p.Conditional();if(p.index!=p.tokens.Length||!double.IsFinite(result)||Math.Abs(result)>1e15)throw new ArgumentException("Expression has an invalid or excessive result.");return result;}
 bool Eat(string s){if(index<tokens.Length&&tokens[index]==s){index++;return true;}return false;}
 void Need(string s){if(!Eat(s))throw new ArgumentException("Expected "+s);}
 double Conditional(){var c=Compare();if(!Eat("?"))return c;var a=Conditional();Need(":");var b=Conditional();return c!=0?a:b;}
 double Compare(){var a=Add();foreach(var op in new[]{"==","!=","<=",">=","<",">"})if(Eat(op)){var b=Add();return (op switch{"=="=>a==b,"!="=>a!=b,"<="=>a<=b,">="=>a>=b,"<"=>a<b,_=>a>b})?1:0;}return a;}
 double Add(){var a=Multiply();while(true){if(Eat("+"))a+=Multiply();else if(Eat("-"))a-=Multiply();else return a;}}
 double Multiply(){var a=Unary();while(true){if(Eat("*"))a*=Unary();else if(Eat("/")){var b=Unary();if(b==0)throw new ArgumentException("Division by zero.");a/=b;}else return a;}}
 double Unary(){if(Eat("+"))return Unary();if(Eat("-"))return -Unary();return Power();}
 double Power(){var a=Primary();if(Eat("^"))a=Math.Pow(a,Unary());return a;}
 double Primary(){if(Eat("(")){var v=Conditional();Need(")");return v;}if(index>=tokens.Length)throw new ArgumentException("Incomplete expression.");var t=tokens[index++];if(double.TryParse(t,NumberStyles.Float,CultureInfo.InvariantCulture,out var number))return number;
  if(Eat("(")){var args=new List<double>();if(!Eat(")")){do{args.Add(Conditional());}while(Eat(","));Need(")");}return(t,args.Count) switch{("sqrt",1)=>Math.Sqrt(args[0]),("log",1)=>Math.Log(args[0]),("ceil",1)=>Math.Ceiling(args[0]),("floor",1)=>Math.Floor(args[0]),("abs",1)=>Math.Abs(args[0]),("round",1)=>Math.Round(args[0],MidpointRounding.AwayFromZero),("round",2)=>Math.Round(args[0],checked((int)args[1]),MidpointRounding.AwayFromZero),("pow",2)=>Math.Pow(args[0],args[1]),("min",2)=>Math.Min(args[0],args[1]),("max",2)=>Math.Max(args[0],args[1]),_=>throw new ArgumentException("Unsupported function or argument count.")};}
  if(vars.TryGetValue(t,out var value))return value;if(t=="pi")return Math.PI;throw new ArgumentException("Unknown variable.");
 }
}
