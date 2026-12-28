using System.Text;
using System.Text.Json;

namespace DeskPilot;

// Hints only. Exchange filters the thread and turn first. Final text and
// completed turn status remain authoritative even for a one-command plan.
internal sealed class PlanStream(Action firstDelta,Action<VisualAction> prefix)
{
    string? item;
    readonly StringBuilder buffer=new();
    bool finished;
    static string? Get(JsonElement p,string name)=>p.TryGetProperty(name,out var v)&&v.ValueKind==JsonValueKind.String?v.GetString():null;
    internal void Receive(string? method,JsonElement p){
        if(finished)return;
        if(method=="item/started"&&p.TryGetProperty("item",out var obj)&&obj.ValueKind==JsonValueKind.Object&&
           Get(obj,"type")=="agentMessage"&&Get(obj,"phase")=="final_answer"){
            if(item!=null||obj.TryGetProperty("moderation",out var mod)&&mod.ValueKind!=JsonValueKind.Null){finished=true;return;}
            item=Get(obj,"id");
        }
        if(item==null)return;
        if(method=="item/completed"&&p.TryGetProperty("item",out var done)&&Get(done,"id")==item){finished=true;return;}
        if(method!="item/agentMessage/delta"||Get(p,"itemId")!=item||Get(p,"delta") is not {Length:>0} part)return;
        if(buffer.Length==0)firstDelta();
        if(part.Length>14000-buffer.Length){finished=true;return;}
        buffer.Append(part);
        if(part.IndexOfAny([',',']'])<0||!buffer.ToString().Contains('}'))return;
        try{
            var raw=Encoding.UTF8.GetBytes(buffer.ToString());
            var reader=new Utf8JsonReader(raw,false,new JsonReaderState(new JsonReaderOptions{MaxDepth=5}));
            if(!reader.Read()||reader.TokenType!=JsonTokenType.StartArray||!reader.Read()||
                reader.TokenType!=JsonTokenType.StartObject||!JsonDocument.TryParseValue(ref reader,out var doc))return;
            using(doc){
                var rest=((ReadOnlySpan<byte>)raw.AsSpan((int)reader.BytesConsumed)).TrimStart(" \r\n\t"u8);
                if(rest.IsEmpty)return;
                finished=true;
                if(rest[0]!=(byte)','&&rest[0]!=(byte)']')return;
                var command=VisualAction.Parse("["+doc.RootElement.GetRawText()+"]")[0];
                prefix(command);
            }
        }catch(JsonException){finished=true;}
    }
    internal static bool CanApproach(VisualAction a,bool enabled,Frame frame)=>
        enabled&&a.Op is ("click" or "doubleClick" or "move" or "scroll")&&a.Fits(frame);
}
