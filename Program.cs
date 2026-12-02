using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Threading.RateLimiting;
using System.Text.Json;
using System.Diagnostics;

var builder=WebApplication.CreateBuilder(args);
builder.Configuration.AddUserSecrets(System.Reflection.Assembly.GetExecutingAssembly(),optional:true);
var cs=builder.Configuration.GetConnectionString("Default")??throw new InvalidOperationException("Configure ConnectionStrings:Default in dotnet user-secrets. See README.");
var expectedDb=builder.Configuration["Bot:Database"]!;
var parsed=new Microsoft.Data.SqlClient.SqlConnectionStringBuilder(cs);
if(parsed.InitialCatalog!=expectedDb||!new[]{"EducationChatbotDB","FinanceChatbotDB"}.Contains(expectedDb))throw new InvalidOperationException("Connection database must be the dedicated chatbot database.");
builder.Services.AddDbContext<BotDb>(o=>o.UseSqlServer(cs));builder.Services.AddScoped<AdvancedEngine>();
builder.Services.AddAuthentication("Admin").AddCookie("Admin",o=>{o.Cookie.Name=builder.Configuration["Bot:Name"]+".Admin";o.Cookie.HttpOnly=true;o.Cookie.SameSite=SameSiteMode.Strict;o.ExpireTimeSpan=TimeSpan.FromHours(4);o.Events.OnRedirectToLogin=c=>{c.Response.StatusCode=401;return Task.CompletedTask;};o.Events.OnRedirectToAccessDenied=c=>{c.Response.StatusCode=403;return Task.CompletedTask;};});
builder.Services.AddAuthorization();
builder.Services.AddRateLimiter(o=>{o.RejectionStatusCode=429;o.AddPolicy("login",ctx=>RateLimitPartition.GetFixedWindowLimiter(ctx.Connection.RemoteIpAddress?.ToString()??"local",_=>new FixedWindowRateLimiterOptions{PermitLimit=8,Window=TimeSpan.FromMinutes(5)}));o.AddPolicy("chat",ctx=>RateLimitPartition.GetFixedWindowLimiter(ctx.Connection.RemoteIpAddress?.ToString()??"local",_=>new FixedWindowRateLimiterOptions{PermitLimit=60,Window=TimeSpan.FromMinutes(1)}));});
var app=builder.Build();
app.Use(async(ctx,next)=>{
 ctx.Response.Headers["X-Content-Type-Options"]="nosniff";ctx.Response.Headers["X-Frame-Options"]="DENY";ctx.Response.Headers["Referrer-Policy"]="no-referrer";
 ctx.Response.Headers["Content-Security-Policy"]="default-src 'self'; script-src 'self'; style-src 'self'; img-src 'self' data:; connect-src 'self'; frame-ancestors 'none'; base-uri 'none'; form-action 'self'";
 if(ctx.Request.Path.StartsWithSegments("/api")){ctx.Response.Headers.CacheControl="no-store";
  if(ctx.Request.Method is "POST" or "PUT" or "DELETE" or "PATCH"){
   var origin=ctx.Request.Headers.Origin.ToString();
   if(ctx.Request.Headers["X-Requested-With"]!="XMLHttpRequest"||(origin.Length>0&&origin!=$"{ctx.Request.Scheme}://{ctx.Request.Host}")){ctx.Response.StatusCode=403;await ctx.Response.WriteAsJsonAsync(new{error="Same-origin AJAX header required."});return;}
  }
 }
 try{await next();if(ctx.Request.Path.StartsWithSegments("/api/admin")&&ctx.Request.Method is ("POST" or "PUT" or "DELETE" or "PATCH")&&ctx.Response.StatusCode<300&&!ctx.Request.Path.Value!.EndsWith("/evaluate"))KnowledgeGraphCache.Invalidate();}catch(DbUpdateException){ctx.Response.StatusCode=409;await ctx.Response.WriteAsJsonAsync(new{error="The record conflicts with existing data or is still in use."});}catch(ArgumentException e){ctx.Response.StatusCode=400;await ctx.Response.WriteAsJsonAsync(new{error=e.Message});}
});
app.UseDefaultFiles();app.UseStaticFiles();app.UseAuthentication();app.UseAuthorization();app.UseRateLimiter();
using(var scope=app.Services.CreateScope()){await Seed.Run(scope.ServiceProvider.GetRequiredService<BotDb>(),app.Environment.ContentRootPath);await AdvancedImport.Run(scope.ServiceProvider.GetRequiredService<BotDb>(),app.Environment.ContentRootPath,builder.Configuration["Import:File"]);await PurposeImport.Run(scope.ServiceProvider.GetRequiredService<BotDb>(),app.Environment.ContentRootPath,builder.Configuration["PurposeImport:File"]);}
if(builder.Configuration.GetValue<bool>("ImportOnly")){Console.WriteLine("Knowledge import completed; already-applied versions are skipped.");return;}
string Owner(HttpContext c){var key=builder.Configuration["Bot:Name"]+".Visitor";var id=c.Request.Cookies[key];if(id==null||!Guid.TryParse(id,out _)){id=Guid.NewGuid().ToString();c.Response.Cookies.Append(key,id,new CookieOptions{HttpOnly=true,SameSite=SameSiteMode.Strict,IsEssential=true,MaxAge=TimeSpan.FromDays(180)});}return id;}
void CheckText(string? s,int max=400){if(string.IsNullOrWhiteSpace(s)||s.Length>max)throw new ArgumentException($"Text is required and must be at most {max} characters.");}
app.MapGet("/api/config",async(BotDb db)=>new{name=builder.Configuration["Bot:Name"],domain=builder.Configuration["Bot:Domain"],count=await db.Questions.CountAsync(),languages=await db.Questions.GroupBy(q=>q.Language).Select(g=>new{language=g.Key,count=g.Count()}).ToListAsync(),categories=await db.Categories.AsNoTracking().OrderBy(c=>c.Name).ToListAsync()});
app.MapGet("/api/health",async(BotDb db)=>Results.Ok(new{status=await db.Database.CanConnectAsync()?"ok":"unavailable",database=expectedDb,entries=await db.Questions.CountAsync()}));
app.MapGet("/api/suggestions",async(BotDb db,string? language,int? categoryId)=>await db.Questions.AsNoTracking().Where(q=>q.Language==(language=="ar"?"ar":"en")&&(!categoryId.HasValue||q.Intent.CategoryId==categoryId)).OrderBy(q=>q.Id).Take(8).Select(q=>new{q.Id,q.Text}).ToListAsync());
app.MapGet("/api/sessions",async(BotDb db,HttpContext c)=>{var owner=Owner(c);return await db.ChatSessions.Where(s=>s.Owner==owner).OrderByDescending(s=>s.CreatedAt).Select(s=>new{s.Id,s.Title,s.CreatedAt}).Take(100).ToListAsync();});
app.MapPost("/api/sessions",async(BotDb db,HttpContext c)=>{var s=new ChatSession{Owner=Owner(c)};db.ChatSessions.Add(s);await db.SaveChangesAsync();return Results.Ok(new{s.Id,s.Title});});
app.MapGet("/api/sessions/{id:guid}",async(Guid id,BotDb db,HttpContext c)=>{var owner=Owner(c);if(!await db.ChatSessions.AnyAsync(s=>s.Id==id&&s.Owner==owner))return Results.NotFound();return Results.Ok(await db.ChatHistory.Where(m=>m.ChatSessionId==id).OrderBy(m=>m.Id).ToListAsync());});
app.MapDelete("/api/sessions/{id:guid}",async(Guid id,BotDb db,HttpContext c)=>{var owner=Owner(c);var s=await db.ChatSessions.SingleOrDefaultAsync(s=>s.Id==id&&s.Owner==owner);if(s==null)return Results.NotFound();db.ChatSessions.Remove(s);await db.SaveChangesAsync();return Results.NoContent();});
app.MapPost("/api/chat",async(ChatRequest req,BotDb db,AdvancedEngine engine,HttpContext c)=>{
 CheckText(req.Message);var owner=Owner(c);var session=await db.ChatSessions.SingleOrDefaultAsync(s=>s.Id==req.SessionId&&s.Owner==owner);if(session==null)return Results.NotFound();
 var state=await db.Set<ConversationState>().FindAsync(session.Id);var memory=state==null?new ConversationMemory{Language=req.Language=="ar"?"ar":"en"}:JsonSerializer.Deserialize<ConversationMemory>(state.Json)!;
 var result=await engine.Reply(req.Message,req.Language=="ar"?"ar":"en",req.CategoryId,memory);var source=result.Question?.Response.DataSource;
 if(result.Unanswered)db.UnansweredQuestions.Add(new UnansweredQuestion{ChatSessionId=session.Id,Text=req.Message,Language=result.Language});
 if(!await db.ChatHistory.AnyAsync(m=>m.ChatSessionId==session.Id))session.Title=req.Message[..Math.Min(65,req.Message.Length)];
 db.ChatHistory.Add(new ChatMessage{ChatSessionId=session.Id,Role="user",Text=req.Message});db.ChatHistory.Add(new ChatMessage{ChatSessionId=session.Id,Role="assistant",Text=result.Answer,Confidence=result.Confidence,SourceUrl=source?.Url,SourceTitle=source?.Title,License=source?.License,Attribution=source?.Attribution,VerifiedOn=source?.VerifiedOn});
 if(state==null){state=new ConversationState{ChatSessionId=session.Id};db.Add(state);}state.Json=JsonSerializer.Serialize(memory);state.UpdatedAt=DateTime.UtcNow;await db.SaveChangesAsync();
 return Results.Ok(new{answer=result.Answer,confidence=result.Confidence,method=result.Method,source,language=result.Language,suggestions=result.Suggestions,intent=result.Intent,contextUsed=result.ContextUsed,values=result.Values,topic=result.Topic,purpose=result.Purpose,requestType=result.ContextUsed?"follow_up":result.Purpose});
}).RequireRateLimiting("chat");
app.MapPost("/api/admin/login",async(LoginRequest req,HttpContext ctx)=>{
 var stored=builder.Configuration["Admin:PasswordHash"];bool valid=false;
 if(stored!=null&&req.Password!=null&&req.Password.Length<=256){var p=stored.Split(':');if(p.Length==2){var computed=Rfc2898DeriveBytes.Pbkdf2(req.Password,Convert.FromBase64String(p[0]),210000,HashAlgorithmName.SHA256,32);valid=CryptographicOperations.FixedTimeEquals(computed,Convert.FromBase64String(p[1]));}}
 if(!valid)return Results.Unauthorized();await ctx.SignInAsync("Admin",new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name,"Administrator")],"Admin")));return Results.Ok(new{authenticated=true});
}).RequireRateLimiting("login");
var admin=app.MapGroup("/api/admin").RequireAuthorization();
admin.MapGet("/dataset-audit",async(BotDb db)=>new{datasets=await db.Set<DatasetAudit>().AsNoTracking().ToListAsync(),externalRecords=await db.Set<DatasetRecord>().CountAsync(),topics=await db.Set<KnowledgeTopic>().CountAsync(),purposeAnswers=await db.Set<TopicAnswer>().CountAsync()});
admin.MapGet("/topic-answers",async(BotDb db)=>new{topics=await db.Set<KnowledgeTopic>().AsNoTracking().ToListAsync(),answers=await db.Set<TopicAnswer>().AsNoTracking().Include(a=>a.DataSource).ToListAsync()});
admin.MapGet("/me",()=>new{authenticated=true});admin.MapPost("/logout",async(HttpContext c)=>{await c.SignOutAsync("Admin");return Results.NoContent();});
admin.MapGet("/stats",async(BotDb db)=>new{questions=await db.Questions.CountAsync(),sessions=await db.ChatSessions.CountAsync(),messages=await db.ChatHistory.CountAsync(),unanswered=await db.UnansweredQuestions.CountAsync(x=>!x.Reviewed),languages=await db.Questions.GroupBy(x=>x.Language).Select(g=>new{language=g.Key,count=g.Count()}).ToListAsync()});
admin.MapGet("/questions",async(BotDb db,string? search)=>(await KnowledgeStore.Load(db)).Where(q=>search==null||q.Text.Contains(search,StringComparison.OrdinalIgnoreCase)||q.Response.Text.Contains(search,StringComparison.OrdinalIgnoreCase)).OrderBy(q=>q.Id).ToList());
admin.MapGet("/taxonomy",async(BotDb db)=>new{categories=await db.Categories.AsNoTracking().ToListAsync(),intents=await KnowledgeStore.Intents(db),sources=await db.DataSources.AsNoTracking().ToListAsync()});
async Task<IResult> SaveQuestion(int? id,QuestionInput input,BotDb db){
 CheckText(input.Text);CheckText(input.Answer,12000);if(input.Language is not("en" or "ar"))return Results.BadRequest(new{error="Language must be en or ar."});
 if(!await db.Intents.AnyAsync(i=>i.Id==input.IntentId)||!await db.DataSources.AnyAsync(s=>s.Id==input.SourceId))return Results.BadRequest(new{error="Choose an existing intent and source."});
 var q=id.HasValue?await db.Questions.Include(q=>q.Response).Include(q=>q.Alternatives).SingleOrDefaultAsync(q=>q.Id==id):new Question();if(q==null)return Results.NotFound();
 q.Text=input.Text.Trim();q.Normalized=Normalize.Text(q.Text);q.Language=input.Language;q.IntentId=input.IntentId;
 if(q.Response==null)q.Response=new Response();q.Response.Text=input.Answer.Trim();q.Response.DataSourceId=input.SourceId;q.Response.TimeSensitive=input.TimeSensitive;q.Response.UpdatedAt=DateTime.UtcNow;
 db.AlternativeQuestions.RemoveRange(q.Alternatives);q.Alternatives=(input.Alternatives??[]).Where(s=>!string.IsNullOrWhiteSpace(s)&&s.Length<=400).Distinct().Take(30).Select(s=>new AlternativeQuestion{Text=s,Normalized=Normalize.Text(s)}).ToList();
 if(!id.HasValue)db.Questions.Add(q);await db.SaveChangesAsync();return Results.Ok(new{q.Id});
}
admin.MapPost("/questions",async(QuestionInput i,BotDb db)=>await SaveQuestion(null,i,db));admin.MapPut("/questions/{id:int}",async(int id,QuestionInput i,BotDb db)=>await SaveQuestion(id,i,db));
admin.MapDelete("/questions/{id:int}",async(int id,BotDb db)=>{var q=await db.Questions.FindAsync(id);if(q==null)return Results.NotFound();db.Questions.Remove(q);await db.SaveChangesAsync();return Results.NoContent();});
admin.MapPost("/categories",async(CategoryInput i,BotDb db)=>{CheckText(i.Name,120);var c=new Category{Name=i.Name.Trim(),ArabicName=i.ArabicName};db.Categories.Add(c);await db.SaveChangesAsync();return Results.Ok(c);});
admin.MapPut("/categories/{id:int}",async(int id,CategoryInput i,BotDb db)=>{CheckText(i.Name,120);var c=await db.Categories.FindAsync(id);if(c==null)return Results.NotFound();c.Name=i.Name.Trim();c.ArabicName=i.ArabicName;await db.SaveChangesAsync();return Results.Ok(c);});
admin.MapDelete("/categories/{id:int}",async(int id,BotDb db)=>{var c=await db.Categories.FindAsync(id);if(c==null)return Results.NotFound();if(await db.Intents.AnyAsync(i=>i.CategoryId==id))return Results.Conflict(new{error="Move or remove the category's intents first."});db.Categories.Remove(c);await db.SaveChangesAsync();return Results.NoContent();});
async Task<IResult> SaveIntent(int? id,IntentInput i,BotDb db){CheckText(i.Name,180);if(!await db.Categories.AnyAsync(c=>c.Id==i.CategoryId))return Results.BadRequest(new{error="Unknown category."});var intent=id.HasValue?await db.Intents.Include(x=>x.Keywords).SingleOrDefaultAsync(x=>x.Id==id):new Intent();if(intent==null)return Results.NotFound();intent.Name=i.Name.Trim();intent.CategoryId=i.CategoryId;db.Keywords.RemoveRange(intent.Keywords);intent.Keywords=i.Keywords.Select(Normalize.Text).Where(x=>x.Length>0&&x.Length<=180).Distinct().Take(30).Select(x=>new Keyword{Text=x}).ToList();if(!id.HasValue)db.Intents.Add(intent);await db.SaveChangesAsync();return Results.Ok(new{intent.Id});}
admin.MapPost("/intents",async(IntentInput i,BotDb db)=>await SaveIntent(null,i,db));admin.MapPut("/intents/{id:int}",async(int id,IntentInput i,BotDb db)=>await SaveIntent(id,i,db));
admin.MapDelete("/intents/{id:int}",async(int id,BotDb db)=>{var i=await db.Intents.FindAsync(id);if(i==null)return Results.NotFound();if(await db.Questions.AnyAsync(q=>q.IntentId==id))return Results.Conflict(new{error="Move or remove questions first."});db.Intents.Remove(i);await db.SaveChangesAsync();return Results.NoContent();});
admin.MapPost("/sources",async(SourceInput i,BotDb db)=>{CheckText(i.Title,200);if(!Uri.TryCreate(i.Url,UriKind.Absolute,out var u)||u.Scheme!="https")return Results.BadRequest(new{error="Source must be an HTTPS URL."});CheckText(i.License,200);var s=new DataSource{Url=i.Url,Title=i.Title,License=i.License,Attribution=i.Attribution,VerifiedOn=DateTime.UtcNow.ToString("yyyy-MM-dd")};db.DataSources.Add(s);await db.SaveChangesAsync();return Results.Ok(s);});
admin.MapGet("/unanswered",async(BotDb db)=>await db.UnansweredQuestions.AsNoTracking().OrderBy(x=>x.Reviewed).ThenByDescending(x=>x.CreatedAt).Take(500).ToListAsync());
admin.MapPut("/unanswered/{id:int}",async(int id,ReviewInput i,BotDb db)=>{var q=await db.UnansweredQuestions.FindAsync(id);if(q==null)return Results.NotFound();q.Reviewed=i.Reviewed;await db.SaveChangesAsync();return Results.NoContent();});
admin.MapGet("/settings",async(BotDb db)=>await db.BotSettings.AsNoTracking().ToListAsync());
admin.MapPut("/settings/{key}",async(string key,SettingInput i,BotDb db)=>{CheckText(i.Value,6000);var s=await db.BotSettings.FindAsync(key);if(s==null)return Results.NotFound();s.Value=i.Value;await db.SaveChangesAsync();return Results.NoContent();});
admin.MapGet("/rules",async(BotDb db)=>await db.Set<RuleDefinition>().AsNoTracking().ToListAsync());
admin.MapGet("/synonyms",async(BotDb db)=>await db.Set<PhraseSynonym>().AsNoTracking().ToListAsync());
admin.MapGet("/knowledge-metrics",async(BotDb db)=>{var questions=await KnowledgeStore.Load(db);var graph=await KnowledgeGraph.Load(db);return new{runtimeCanonicalIntents=graph.Documents.Count,intents=await db.Intents.CountAsync(),bilingualIntents=questions.GroupBy(q=>q.IntentId).Count(g=>g.Any(q=>q.Language=="ar")&&g.Any(q=>q.Language=="en")),expressions=questions.GroupBy(q=>q.Language).Select(g=>new{language=g.Key,questions=g.Count(),unique=g.SelectMany(q=>q.Alternatives.Select(a=>Normalize.Text(a.Text)).Append(Normalize.Text(q.Text))).Distinct().Count()}),rules=await db.Set<RuleDefinition>().CountAsync(),synonyms=await db.Set<PhraseSynonym>().CountAsync(),imports=await db.Set<KnowledgeImport>().AsNoTracking().ToListAsync()};});
admin.MapPost("/evaluate",async(List<EvaluationScenario> scenarios,BotDb db,AdvancedEngine engine)=>{
 if(scenarios.Count>250||scenarios.Any(s=>s.Turns.Count>8||s.Turns.Any(t=>string.IsNullOrWhiteSpace(t.Text)||t.Text.Length>400)))return Results.BadRequest();var graph=await KnowledgeGraph.Load(db);var results=new List<object>();
 foreach(var scenario in scenarios){var memory=new ConversationMemory{Language=scenario.Language=="ar"?"ar":"en"};var turns=new List<object>();foreach(var turn in scenario.Turns){var timer=Stopwatch.StartNew();var r=await engine.Reply(turn.Text,scenario.Language,null,memory,graph);timer.Stop();turns.Add(new{text=turn.Text,intent=r.Intent,answer=r.Answer,method=r.Method,confidence=r.Confidence,contextUsed=r.ContextUsed,values=r.Values,topic=r.Topic,purpose=r.Purpose,requestType=r.ContextUsed?"follow_up":r.Purpose,source=r.Question?.Response.DataSource.Url,elapsedMs=timer.Elapsed.TotalMilliseconds});}results.Add(new{id=scenario.Id,turns});}return Results.Ok(results);
});
app.MapGet("/admin",()=>Results.Redirect("/admin.html"));
app.Run();
public record ChatRequest(Guid SessionId,string Message,string? Language,int? CategoryId);
public record LoginRequest(string Password);
public record QuestionInput(string Text,string Answer,string Language,int IntentId,int SourceId,string[]? Alternatives,bool TimeSensitive);
public record CategoryInput(string Name,string ArabicName);
public record IntentInput(string Name,int CategoryId,string[] Keywords);
public record SourceInput(string Url,string Title,string License,string Attribution);
public record ReviewInput(bool Reviewed);
public record SettingInput(string Value);

public record EvaluationTurn(string Text);
public record EvaluationScenario(string Id,string Language,List<EvaluationTurn> Turns);
