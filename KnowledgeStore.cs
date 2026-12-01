using Microsoft.EntityFrameworkCore;

// Separate bounded table reads avoid large SQL join/sort memory grants on a
// shared local SQL Server. All matching data is still re-read for every request.
public static class KnowledgeStore {
 public static async Task<List<Intent>> Intents(BotDb db){var intents=await db.Intents.AsNoTracking().ToListAsync();var keywords=(await db.Keywords.AsNoTracking().ToListAsync()).ToLookup(x=>x.IntentId);foreach(var i in intents)i.Keywords=keywords[i.Id].ToList();return intents;}
 public static async Task<List<Question>> Load(BotDb db){
  var questions=await db.Questions.AsNoTracking().ToListAsync();var intents=(await Intents(db)).ToDictionary(x=>x.Id);var categories=(await db.Categories.AsNoTracking().ToListAsync()).ToDictionary(x=>x.Id);var sources=(await db.DataSources.AsNoTracking().ToListAsync()).ToDictionary(x=>x.Id);var responses=(await db.Responses.AsNoTracking().ToListAsync()).ToDictionary(x=>x.QuestionId);var alternatives=(await db.AlternativeQuestions.AsNoTracking().ToListAsync()).ToLookup(x=>x.QuestionId);
  foreach(var i in intents.Values)i.Category=categories[i.CategoryId];foreach(var r in responses.Values)r.DataSource=sources[r.DataSourceId];foreach(var q in questions){q.Intent=intents[q.IntentId];q.Response=responses[q.Id];q.Alternatives=alternatives[q.Id].ToList();}return questions;
 }
}
