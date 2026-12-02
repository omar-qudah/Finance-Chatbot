// A process-local knowledge snapshot; session state always stays in its own SQL row.
public static class KnowledgeGraphCache {
 static readonly SemaphoreSlim gate=new(1,1);static KnowledgeGraph? current;static DateTime loaded;static long generation,loadedGeneration=-1;
 public static void Invalidate()=>Interlocked.Increment(ref generation);
 public static async Task<KnowledgeGraph> Get(BotDb db){
  var expected=Interlocked.Read(ref generation);if(current!=null&&loadedGeneration==expected&&DateTime.UtcNow-loaded<TimeSpan.FromMinutes(2))return current;
  await gate.WaitAsync();try{expected=Interlocked.Read(ref generation);if(current==null||loadedGeneration!=expected||DateTime.UtcNow-loaded>=TimeSpan.FromMinutes(2)){var graph=await KnowledgeGraph.Load(db);current=graph;loaded=DateTime.UtcNow;loadedGeneration=expected;}return current;}finally{gate.Release();}
 }
}
