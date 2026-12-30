using System.Text.Json;

namespace DeskPilot;

// Tool-free CLI exchanges emit one result. usage is per exchange, while
// total_cost_usd is cumulative for that particular Claude process.
internal readonly record struct TokenUsage(long Input,long Writes,long Reads,long Output,int Calls=1)
{
    public long Total=>Input+Writes+Reads+Output;
    public static TokenUsage operator +(TokenUsage a,TokenUsage b)=>
        new(a.Input+b.Input,a.Writes+b.Writes,a.Reads+b.Reads,a.Output+b.Output,a.Calls+b.Calls);
    public static TokenUsage operator -(TokenUsage a,TokenUsage b)=>
        new(a.Input-b.Input,a.Writes-b.Writes,a.Reads-b.Reads,a.Output-b.Output,a.Calls-b.Calls);
    // Codex inputTokens includes cached tokens. Don't count reasoning twice.
    internal static TokenUsage Terra(JsonElement data){
        long N(string key)=>data.TryGetProperty(key,out var value)&&value.TryGetInt64(out var v)&&v>=0?v:0;
        var input=N("inputTokens");var output=N("outputTokens");
        var read=N("cachedInputTokens");var write=N("cacheWriteInputTokens");
        if(input+output==0||input+output!=N("totalTokens")||read+write>input)return default;
        return new(input-read-write,write,read,output);
    }
    public static TokenUsage Parse(JsonElement message){
        if(!message.TryGetProperty("usage",out var u)||u.ValueKind!=JsonValueKind.Object)return default;
        long Get(string key)=>u.TryGetProperty(key,out var n)&&n.ValueKind==JsonValueKind.Number&&n.TryGetInt64(out var v)&&v>=0?v:0;
        return new(Get("input_tokens"),Get("cache_creation_input_tokens"),Get("cache_read_input_tokens"),Get("output_tokens"));
    }
    public string Summary()=>Calls==0?"No usage reported":$"{Total:N0} tokens  ·  {Input:N0} in  ·  {Writes:N0} cache write  ·  {Reads:N0} cache read  ·  {Output:N0} out";
}

// All ticks use the same monotonic clock. An early handshake can span
// work outside the decision. Only the wait belongs to decision latency.
internal readonly record struct TerraTiming(long Startup,long Initialized,long Requested,long Ready,long Accepted,long Completed)
{
    internal void Report(InteractionTiming metrics){
        if(Startup!=0){
            metrics.Record("terra-init",Startup,Initialized);
            metrics.Record("terra-wait",Requested,Ready);
        }
        metrics.Record("terra-submit",Ready,Accepted);
        metrics.Record("terra-response",Accepted,Completed);
    }
}

internal sealed class UsageMeter
{
    internal TerraTiming? LastTerraTiming{get;set;}
    public TimeSpan ModelTime{get;private set;}
    public void Timed(TimeSpan elapsed)=>ModelTime+=elapsed;
    public TokenUsage Last{get;private set;}
    public TokenUsage Total{get;private set;}
    public decimal? ListUSD{get;private set;}
    public int Missing{get;private set;}
    decimal prior;
    public void NewProcess(){prior=ListUSD??0;}
    internal void ObserveTerra(TokenUsage usage){
        Last=usage;Total+=usage;
        if(usage.Calls==0)Missing++;
    }
    public void Observe(JsonElement result){
        var data=Last=TokenUsage.Parse(result);
        if(data.Calls==0)Missing++;
        Total+=data;
        if(result.TryGetProperty("total_cost_usd",out var cost)&&cost.ValueKind==JsonValueKind.Number&&
           cost.TryGetDecimal(out var usd)&&usd>=0)ListUSD=prior+usd;
    }
    public string SessionLabel(){
        var label=$"{Total.Total:N0} tokens"+(Missing>0?" (partial)":"");
        return ListUSD is decimal usd?label+$"   ·   US$ {usd:F6} list":label;
    }
}
