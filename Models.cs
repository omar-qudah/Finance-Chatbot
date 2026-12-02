using Microsoft.EntityFrameworkCore;
using System.Text;
using System.Text.RegularExpressions;

public class Category { public int Id {get;set;} public string Name {get;set;}=""; public string ArabicName {get;set;}=""; }
public class Intent { public int Id {get;set;} public string Name {get;set;}=""; public int CategoryId {get;set;} public Category Category {get;set;}=null!; public List<Keyword> Keywords {get;set;}=[]; }
public class Keyword { public int Id {get;set;} public int IntentId {get;set;} public string Text {get;set;}=""; }
public class Question { public int Id {get;set;} public int IntentId {get;set;} public Intent Intent {get;set;}=null!; public string Text {get;set;}=""; public string Normalized {get;set;}=""; public string Language {get;set;}="en"; public List<AlternativeQuestion> Alternatives {get;set;}=[]; public Response Response {get;set;}=null!; }
public class AlternativeQuestion { public int Id {get;set;} public int QuestionId {get;set;} public string Text {get;set;}=""; public string Normalized {get;set;}=""; }
public class Response { public int Id {get;set;} public int QuestionId {get;set;} public string Text {get;set;}=""; public int DataSourceId {get;set;} public DataSource DataSource {get;set;}=null!; public bool TimeSensitive {get;set;} public DateTime UpdatedAt {get;set;}=DateTime.UtcNow; }
public class DataSource { public int Id {get;set;} public string Url {get;set;}=""; public string Title {get;set;}=""; public string License {get;set;}=""; public string Attribution {get;set;}=""; public string VerifiedOn {get;set;}=""; }
public class ChatSession { public Guid Id {get;set;}=Guid.NewGuid(); public string Owner {get;set;}=""; public string Title {get;set;}="New conversation"; public DateTime CreatedAt {get;set;}=DateTime.UtcNow; public List<ChatMessage> Messages {get;set;}=[]; }
public class ChatMessage { public long Id {get;set;} public Guid ChatSessionId {get;set;} public string Role {get;set;}=""; public string Text {get;set;}=""; public double? Confidence {get;set;} public string? SourceUrl {get;set;} public string? SourceTitle {get;set;} public string? License {get;set;} public string? Attribution {get;set;} public string? VerifiedOn {get;set;} public DateTime CreatedAt {get;set;}=DateTime.UtcNow; }
public class UnansweredQuestion { public int Id {get;set;} public Guid ChatSessionId {get;set;} public ChatSession ChatSession {get;set;}=null!; public string Text {get;set;}=""; public string Language {get;set;}="en"; public bool Reviewed {get;set;} public DateTime CreatedAt {get;set;}=DateTime.UtcNow; }
public class BotSetting { public string Key {get;set;}=""; public string Value {get;set;}=""; }
public class BotDb(DbContextOptions<BotDb> options):DbContext(options) {
 public DbSet<Category> Categories=>Set<Category>(); public DbSet<Intent> Intents=>Set<Intent>(); public DbSet<Keyword> Keywords=>Set<Keyword>(); public DbSet<Question> Questions=>Set<Question>(); public DbSet<AlternativeQuestion> AlternativeQuestions=>Set<AlternativeQuestion>(); public DbSet<Response> Responses=>Set<Response>(); public DbSet<DataSource> DataSources=>Set<DataSource>(); public DbSet<ChatSession> ChatSessions=>Set<ChatSession>(); public DbSet<ChatMessage> ChatHistory=>Set<ChatMessage>(); public DbSet<UnansweredQuestion> UnansweredQuestions=>Set<UnansweredQuestion>(); public DbSet<BotSetting> BotSettings=>Set<BotSetting>();
 protected override void OnModelCreating(ModelBuilder b){
  b.Entity<RuleDefinition>().ToTable("RuleDefinitions");b.Entity<RuleDefinition>().Property(x=>x.Key).HasMaxLength(180);b.Entity<RuleDefinition>().Property(x=>x.Kind).HasMaxLength(30);b.Entity<RuleDefinition>().HasIndex(x=>x.Key).IsUnique();b.Entity<RuleDefinition>().HasOne<Intent>().WithMany().HasForeignKey(x=>x.IntentId).OnDelete(DeleteBehavior.Restrict);
  b.Entity<PhraseSynonym>().ToTable("PhraseSynonyms");b.Entity<PhraseSynonym>().Property(x=>x.Variant).HasMaxLength(180);b.Entity<PhraseSynonym>().Property(x=>x.Canonical).HasMaxLength(180);b.Entity<PhraseSynonym>().HasIndex(x=>x.Variant).IsUnique();
  b.Entity<ConversationState>().ToTable("ConversationStates");b.Entity<ConversationState>().HasKey(x=>x.ChatSessionId);b.Entity<ConversationState>().HasOne<ChatSession>().WithOne().HasForeignKey<ConversationState>(x=>x.ChatSessionId).OnDelete(DeleteBehavior.Cascade);
  b.Entity<KnowledgeImport>().ToTable("KnowledgeImports");b.Entity<KnowledgeImport>().HasKey(x=>x.Version);b.Entity<KnowledgeImport>().Property(x=>x.Version).HasMaxLength(100);

  b.Entity<Category>().Property(x=>x.Name).HasMaxLength(120); b.Entity<Category>().HasIndex(x=>x.Name).IsUnique();
  b.Entity<Intent>().Property(x=>x.Name).HasMaxLength(180); b.Entity<Intent>().HasIndex(x=>new{x.CategoryId,x.Name}).IsUnique();
  b.Entity<Question>().Property(x=>x.Normalized).HasMaxLength(400);b.Entity<Question>().HasIndex(x=>new{x.Language,x.Normalized}).IsUnique();b.Entity<Question>().HasIndex(x=>x.IntentId);
  b.Entity<AlternativeQuestion>().Property(x=>x.Normalized).HasMaxLength(400);b.Entity<AlternativeQuestion>().HasIndex(x=>x.Normalized);
  b.Entity<Keyword>().Property(x=>x.Text).HasMaxLength(180);b.Entity<Keyword>().HasIndex(x=>new{x.IntentId,x.Text}).IsUnique();
  b.Entity<Question>().HasOne(x=>x.Response).WithOne().HasForeignKey<Response>(x=>x.QuestionId);
  b.Entity<Response>().HasOne(x=>x.DataSource).WithMany().OnDelete(DeleteBehavior.Restrict);
  b.Entity<DataSource>().Property(x=>x.Url).HasMaxLength(900);b.Entity<DataSource>().HasIndex(x=>x.Url).IsUnique();
  b.Entity<ChatSession>().Property(x=>x.Owner).HasMaxLength(80);b.Entity<ChatSession>().HasIndex(x=>new{x.Owner,x.CreatedAt});
  b.Entity<ChatMessage>().HasIndex(x=>new{x.ChatSessionId,x.Id});b.Entity<UnansweredQuestion>().HasIndex(x=>new{x.Reviewed,x.CreatedAt});
  b.Entity<BotSetting>().HasKey(x=>x.Key);b.Entity<BotSetting>().Property(x=>x.Key).HasMaxLength(80);
 }
}
public static class Normalize {
 static readonly System.Text.RegularExpressions.Regex Marks=new("[\\u064B-\\u065F\\u0670\\u0640]",System.Text.RegularExpressions.RegexOptions.Compiled);
 static readonly System.Text.RegularExpressions.Regex Punctuation=new(@"[^\p{L}\p{N}\s]",System.Text.RegularExpressions.RegexOptions.Compiled);
 static readonly System.Text.RegularExpressions.Regex Spaces=new(@"\s+",System.Text.RegularExpressions.RegexOptions.Compiled);
 public static string Numbers(string text){var b=new StringBuilder();foreach(char c in text.Normalize(NormalizationForm.FormKC)){if(c>='٠'&&c<='٩')b.Append((char)('0'+c-'٠'));else if(c>='۰'&&c<='۹')b.Append((char)('0'+c-'۰'));else if(c=='٫')b.Append('.');else if(c=='٪')b.Append('%');else if(c!='٬')b.Append(c);}var numeric=System.Text.RegularExpressions.Regex.Replace(b.ToString(),@"(?<=\d),(?=\d{3}(?:\D|$))","");return System.Text.RegularExpressions.Regex.Replace(numeric,@"(?<![\p{L}\d.])\.(?=\d)","0.");}
 public static string Text(string s){s=Numbers(s).ToLowerInvariant();s=Marks.Replace(s,"").Replace('أ','ا').Replace('إ','ا').Replace('آ','ا').Replace('ى','ي').Replace('ة','ه');s=Spaces.Replace(Punctuation.Replace(s," ")," ").Trim();return string.Join(' ',s.Split(' ',StringSplitOptions.RemoveEmptyEntries).Select(w=>{if(w.Length>5&&(w.StartsWith("بال")||w.StartsWith("وال")))return w[3..];if(w.Length>4&&w.StartsWith("لل"))return w[2..];if(w.Length>4&&w.StartsWith("ال"))return w[2..];return w;}));}
 public static HashSet<string> Tokens(string s)=>Text(Regex.Replace(Regex.Replace(s,@"\b(?:what\s+)?(?:does|do)\b(.*?)\bmean\b","$1",RegexOptions.IgnoreCase),@"\b(?:in (?:plain |simple )?|plain |simple )english\b","",RegexOptions.IgnoreCase)).Split(' ',StringSplitOptions.RemoveEmptyEntries).Where(x=>x.Length>1&&!Stop.Contains(x)).Select(w=>w.Length>4&&w.EndsWith('s')&&!w.EndsWith("ss")&&w!="https"?w[..^1]:w).ToHashSet();
 static readonly HashSet<string> Stop=["what","is","a","an","the","of","explain","define","how","do","i","does","can","you","please","tell","me","about","are","could","would","want","to","understand","meaning","in","plain","language","my","your","for","with","does","exactly","really","give","show","short","explanation","describe","clarify","beginner","beginners","used","basics","like","know","learn","need","brief","briefly","work","works","description","means","term","concept","ما","هو","هي","كيف","عن","في","من","لي","اشرح","عرف","هل","ان","هذا","هذه","شو","ايش","وش","شنو","يعني","بدي","بدنا","ممكن","لو","سمحت","معني","معنى","مقصود","بالمقصود","فكره","فكرتها","شغله","فايده","ببساطه","تعريف","اريد","اعرف","فهمني","وضحلي","بطريقه","سهله","بشكل","سهل","واضح","للمبتدئين","مبسط","مبسطه","عالسريع","بكلمات","تشرحلي","عرفلي","احكيلي","بيشتغل","بشتغل","يعمل","بتعني","بتعمل","بتسوي","بيسوي","وظيفته","وظيفتها"];
 public static int Distance(string a,string b){if(Math.Abs(a.Length-b.Length)>2||a.Length>60||b.Length>60)return 99;var d=new int[a.Length+1,b.Length+1];for(int i=0;i<=a.Length;i++)d[i,0]=i;for(int j=0;j<=b.Length;j++)d[0,j]=j;for(int i=1;i<=a.Length;i++)for(int j=1;j<=b.Length;j++){int c=a[i-1]==b[j-1]?0:1;d[i,j]=Math.Min(Math.Min(d[i-1,j]+1,d[i,j-1]+1),d[i-1,j-1]+c);if(i>1&&j>1&&a[i-1]==b[j-2]&&a[i-2]==b[j-1])d[i,j]=Math.Min(d[i,j],d[i-2,j-2]+1);}return d[a.Length,b.Length];}
}
