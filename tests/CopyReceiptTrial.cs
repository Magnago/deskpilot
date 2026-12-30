using DeskPilot;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text.Json;

// Metadata fixture. No reading/writing the system clipboard or dispatching
// input. The one delivered command is modelled between Before and After.
internal static class CopyReceiptTrial
{
    static readonly bool supported=typeof(Transfer).GetMethod("AwaitCopy",
        System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance)!=null;
    sealed class Port:ITransferPort
    {
        internal ClipboardStamp current=new(10,42);
        internal Queue<ClipboardStamp> changes=new();
        internal int reads;
        public ClipboardStamp ReadStamp(){
            reads++;
            if(changes.TryDequeue(out var s))current=s;
            return current;
        }
        public ClipboardStamp PutImage(Bitmap b,ClipboardStamp expected,bool temporary)=>throw new Exception();
        public bool ClearTemporary(ClipboardStamp expected)=>throw new Exception();
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    static void Before(Transfer t,ClipboardStamp old)=>t.BeforeCopy(old);
    [MethodImpl(MethodImplOptions.NoInlining)]
    static Task After(Transfer t,ClipboardStamp old,Action ready,CancellationToken stop)=>t.AwaitCopy(old,91,ready,stop);
    static async Task Previous(Transfer t,ClipboardStamp old,Action ready,CancellationToken stop){
        // The polling call site in preview 51, using that archive's DLL.
        for(int attempt=0;!t.ConfirmCopy(old,91)&&attempt<8;attempt++){
            await Task.Delay(25,stop);
            ready();
        }
    }
    static bool CanPaste(Transfer t){
        try{t.CheckCopy();return true;}catch(Handoff){return false;}
    }
    internal static async Task<int> Run(){
        int failed=0;
        foreach(string test in "immediate delayed busy unchanged foreign race ownerless unavailable pre-change same-owner-change revoked unreadable-revocation cancel focus takeover late-cancel late-focus late-takeover late-signal late-timeout overwrite stamp-wrap".Split(' ')){
            var port=new Port();
            var t=new Transfer(port);
            var source=new ClipboardStamp(11,91);
            var foreign=new ClipboardStamp(12,92);
            var later=new ClipboardStamp(13,91);
            using var stop=new CancellationTokenSource();
            // A valid old receipt cannot authorize a new attempt.
            var prep=t.BeginCopy();
            port.current=source;
            if(!t.ConfirmCopy(prep,91)||!CanPaste(t))throw new Exception("Fixture setup failed");
            port.current=test switch{"unavailable"=>default,"stamp-wrap"=>new(uint.MaxValue,42),_=>new(10,42)};
            int sent=0,checks=0;
            string result="completed";
            var start=Stopwatch.GetTimestamp();
            try{
                var old=t.BeginCopy();
                if(test=="pre-change")port.current=foreign;
                if(test=="same-owner-change")port.current=later;
                if(supported)Before(t,old);
                sent++;
                port.changes=new Queue<ClipboardStamp>(test switch{
                    "delayed"=>[old,old,source],
                    "busy"=>[default,source],
                    "unchanged"=>[old],
                    "race"=>[foreign,later],
                    "foreign"=>[foreign],
                    "overwrite"=>[source,later],
                    "ownerless"=>[new ClipboardStamp(12,0)],
                    "stamp-wrap"=>[new ClipboardStamp(1,91)],
                    "focus" or "cancel" or "takeover"=>[old,old,source],
                    _=>[source]
                });
                void Ready(){
                    checks++;
                    if(checks!=(test.StartsWith("late-",StringComparison.Ordinal)?3:1))return;
                    switch(test){
                        case "late-signal":stop.Cancel();break;
                        case "late-timeout":Thread.Sleep(225);break;
                        case "cancel":case "late-cancel":stop.Cancel();stop.Token.ThrowIfCancellationRequested();break;
                        case "focus":case "late-focus":throw new Reobserve("lost");
                        case "takeover":case "late-takeover":throw new OperatorIntervention("intervention");
                    }
                }
                if(supported)await After(t,old,Ready,stop.Token);
                else await Previous(t,old,Ready,stop.Token);
            }catch(Handoff){result="handoff";}
            catch(OperationCanceledException){result="cancel";}
            catch(OperatorIntervention){result="takeover";}
            catch(Reobserve){result="reobserve";}
            var ms=Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            bool revoke=test is "revoked" or "unreadable-revocation";
            if(revoke){
                port.current=test=="revoked"?later:default;
                if(CanPaste(t))throw new Exception("Stale paste permitted");
                port.current=source;
            }
            bool paste=CanPaste(t);
            string wanted=test switch{
                "immediate" or "delayed" or "busy" or "stamp-wrap" or "revoked" or "unreadable-revocation"=>"completed",
                "cancel" or "late-cancel" or "late-signal"=>"cancel",
                "takeover" or "late-takeover"=>"takeover",
                _=>"handoff"
            };
            bool ok=result==wanted&&sent==(test is "unavailable" or "pre-change" or "same-owner-change"?0:1)&&
                paste==(wanted=="completed"&&!revoke);
            if(!ok)failed++;
            Console.WriteLine(JsonSerializer.Serialize(new{test,supported,sent,result,paste,checks,ms,ok}));
        }
        return failed==0?0:1;
    }
}
