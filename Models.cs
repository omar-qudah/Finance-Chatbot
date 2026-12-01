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
 public static string Text(string s){s=s.Normalize(NormalizationForm.FormKC).ToLowerInvariant();s=Regex.Replace(s,"[\u064B-\u065F\u0670\u0640]","");s=s.Replace('أ','ا').Replace('إ','ا').Replace('آ','ا').Replace('ى','ي');return Regex.Replace(Regex.Replace(s,@"[^\p{L}\p{N}\s]"," "),@"\s+"," ").Trim();}
 public static HashSet<string> Tokens(string s)=>Text(s).Split(' ',StringSplitOptions.RemoveEmptyEntries).Where(x=>x.Length>1&&!Stop.Contains(x)).ToHashSet();
 static readonly HashSet<string> Stop=["what","is","a","an","the","of","explain","define","how","do","i","does","can","you","please","tell","me","about","are","ما","هو","هي","كيف","عن","في","من","لي","اشرح","عرف","هل","ان","هذا","هذه"];
 public static int Distance(string a,string b){if(Math.Abs(a.Length-b.Length)>3)return 99;var row=Enumerable.Range(0,b.Length+1).ToArray();for(int i=1;i<=a.Length;i++){int prev=row[0];row[0]=i;for(int j=1;j<=b.Length;j++){int old=row[j];row[j]=Math.Min(Math.Min(row[j]+1,row[j-1]+1),prev+(a[i-1]==b[j-1]?0:1));prev=old;}}return row[b.Length];}
}
