using DeskPilot;
using System.Diagnostics;
using System.Text.Json;
using Event=DeskPilot.Desktop.Input;

// No desktop input, screen observation, hardware registration or global hooks.
// A hidden message loop receives only test notifications. The dispatch sink
// accepts a controllable prefix instead of forwarding events to Windows.
internal static class TakeoverTrial
{
    static Event Key(ushort k,uint flags=0)=>new(){Kind=1,Key=k,KeyFlags=flags};
    static Event Mouse(uint flags)=>new(){MouseFlags=flags};
    static Event Text(uint flags)=>new(){Kind=1,Character=97,KeyFlags=flags|4};
    static bool Stops(Action action){
        try{action();return false;}
        catch(OperationCanceledException){return true;}
        catch(InvalidOperationException){return true;}
    }

    internal static void Rules(){
        Checks.Check(!TakeoverMonitor.Intervention(24,24,0)&&TakeoverMonitor.Intervention(24,24,1)&&
            TakeoverMonitor.Intervention(23,24,0)&&TakeoverMonitor.Intervention(uint.MaxValue,24,0),
            "header only device presence and malformed header fail closed");
        Desktop.RequireStill(new(3,7),new(3,7));
        bool stopped=false;
        try{Desktop.RequireStill(new(3,7),new(3,8));}catch(OperatorIntervention){stopped=true;}
        Checks.Check(stopped,"movement during planning requires operator action");
        var next=new WindowContext(9,33,23,1,null);
        int reads=0;
        var target=Desktop.AwaitTaskOwner(()=>++reads==3?next:null,()=>Task.CompletedTask,default).GetAwaiter().GetResult();
        Checks.Check(reads==3&&target==next,"passive dialog can settle without forcing activation");
        reads=0;stopped=false;
        try{Desktop.AwaitTaskOwner(()=>{reads++;return null;},()=>Task.CompletedTask,default).GetAwaiter().GetResult();}
        catch(OperatorIntervention){stopped=true;}
        Checks.Check(stopped&&reads==10,"foreign focus cannot trigger reactivation");
        using var c=new CancellationTokenSource();
        Checks.Check(Stops(()=>Desktop.AwaitTaskOwner(()=>{c.Cancel();return next;},()=>Task.CompletedTask,c.Token)
            .GetAwaiter().GetResult()),"cancel during owner lookup discards successor");

        foreach(var (action,down,up) in new (string,Event,Event)[]{
            ("drag",Mouse(2),Mouse(4)),("menu",Mouse(8),Mouse(16)),("shift",Key(16),Key(16,2)),
            ("extended",Key(39,1),Key(39,3)),("letter",Key(65),Key(65,2)),("unicode",Text(0),Text(2))}){
            using var token=new CancellationTokenSource();
            var sent=new List<Event>();
            var device=new Desktop.NativeDelivery(token.Token,b=>{sent.AddRange(b);return (uint)b.Length;});
            device.Send([down]);
            token.Cancel();
            bool blocked=Stops(()=>device.Send([Key(86),Key(86,2)]))&&Stops(()=>device.Send([Mouse(1)]))&&
                Stops(()=>device.Send([Mouse(0x800)]))&&Stops(()=>device.Send([Mouse(2),Mouse(4)]));
            device.Send([Key(18,2),up,up]);
            device.Release();
            Checks.Check(blocked&&device.Held==0&&sent.SequenceEqual([down,up]),"cancel allows only one owned release / "+action);
        }
        Event[] chord=[Key(17),Key(16),Key(86),Key(86,2),Key(16,2),Key(17,2)];
        for(int n=0;n<=chord.Length;n++){
            var sent=new List<Event>();int calls=0;
            var writer=new Desktop.NativeDelivery(default,b=>{
                int accepted=++calls==1?n:b.Length;
                sent.AddRange(b.Take(accepted));return (uint)accepted;
            });
            bool failed=Stops(()=>writer.Send(chord));
            bool locked=!failed||Stops(()=>writer.Send([Key(88)]));
            if(failed)writer.Send(chord[3..]);
            writer.Release();
            int held=Math.Min(n,chord.Length-n);
            Checks.Check(locked&&failed==(n<chord.Length)&&writer.Held==0&&
                sent.SequenceEqual(chord.Take(n).Concat(chord.TakeLast(held))),"partial chord prefix / "+n);
        }
        var attempts=0;
        var blockedUp=new Desktop.NativeDelivery(default,b=>++attempts==2?0u:(uint)b.Length);
        blockedUp.Send([Mouse(2)]);
        bool denied=Stops(()=>blockedUp.Send([Mouse(4)]));
        blockedUp.Release();
        Checks.Check(denied&&blockedUp.Held==0&&attempts==3,"failed mouse release retried during cleanup");
        var lost=new Desktop.NativeDelivery(default,b=>b[0].MouseFlags==2?1u:0u);
        lost.Send([Mouse(2)]);
        bool warned=false;
        try{lost.Release();}catch(Desktop.ReleaseFailure){warned=true;}
        Checks.Check(warned&&lost.Held==1,"unconfirmed release must be reported as a failure");
    }

    // Explicit opt-in. Only fixed text is sent, no desktop windows or images.
    internal static async Task<int> Planner(){
        using var lifetime=new CancellationTokenSource(TimeSpan.FromSeconds(100));
        using var model=new VisualModel(Provider.Terra);
        foreach(bool interrupt in new[]{true,false}){
            using var cancel=CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
            await using var watch=new TakeoverWatch(cancel);
            Control? receiver=null;
            Action<bool>? notify=null;
            await watch.Start(callback=>{
                notify=callback;
                receiver=new Control();_=receiver.Handle;
                return receiver;
            });
            model.PrepareSession(VisualAction.Instructions,lifetime.Token);
            string code=interrupt?"BLUE":"AMBER";
            var payload=JsonSerializer.Serialize(new{
                goal=$"No screen or computer actions. Reply with just the word {code}.",
                round=1,screenAllowed=false,observeOnly=true,executed=Array.Empty<string>()});
            var clock=Stopwatch.StartNew();
            double? signal=null,ack=null;
            int activePrefixes=0,actions=0;
            bool interrupted=false;
            var stream=new PlanStream(()=>{
                if(!interrupt)return;
                signal=clock.Elapsed.TotalMilliseconds;
                receiver!.BeginInvoke(()=>notify!(false));
                if(!cancel.Token.WaitHandle.WaitOne(2500))throw new Exception("Late guard");
                ack=clock.Elapsed.TotalMilliseconds;
            },prefix=>{
                if(cancel.IsCancellationRequested)return;
                activePrefixes++;
                if(prefix.Op!="done")actions++;
            });
            string? result=null;
            try{
                string raw=await model.AskImages(VisualAction.Instructions,payload,[],cancel.Token,stream);
                cancel.Token.ThrowIfCancellationRequested();
                var plan=VisualAction.Parse(raw);
                if(plan is not [{Op:"done"}])throw new Exception("Expected a text-only response.");
                result=plan[0].Value?.Trim();
            }catch(OperationCanceledException)when(watch.Taken){
                interrupted=true;
            }
            Console.WriteLine(JsonSerializer.Serialize(new{interrupt,interrupted,activePrefixes,actions,signal,ack,result,model.Tier,
                total=clock.Elapsed.TotalMilliseconds}));
            if(actions!=0||watch.Taken!=interrupt||interrupted!=interrupt||
                (interrupt?signal==null||ack==null||result!=null||activePrefixes!=0:result!=code||activePrefixes!=1))
                throw new Exception("Stale answer or unexpected interruption");
            if(interrupt)model.Dispose();
        }
        return 0;
    }

    internal static int Run(){
        Rules();
        for(int round=0;round<5;round++)
        foreach(var pace in new[]{Pace.Humanized,Pace.Robot})
        foreach(var phase in new[]{"idle","plan","click","keys","drag","escape","registration","listener","late"}){
            using var cancel=new CancellationTokenSource();
            var watch=new TakeoverWatch(cancel);
            Action<bool>? notify=null;
            Control? receiver=null;
            int subscribed=0;
            bool denied=false;
            int delivered=0;
            var gate=new Desktop.NativeDelivery(cancel.Token,b=>{delivered+=b.Length;return (uint)b.Length;});
            var motor=new Desktop(cancel.Token,pace);
            long start=0;double? latency=null;
            try{
                watch.Start(callback=>{
                    subscribed=Environment.CurrentManagedThreadId;
                    if(phase=="registration")throw new InvalidOperationException("Test registration failed");
                    notify=callback;receiver=new Control();_=receiver.Handle;return receiver;
                }).WaitAsync(TimeSpan.FromSeconds(3)).GetAwaiter().GetResult();
                if(subscribed==Environment.CurrentManagedThreadId||receiver==null)throw new Exception("Shared dispatcher");
                if(phase is "click" or "drag")gate.Send([Mouse(2)]);
                if(phase=="keys"){gate.Send([Key(16)]);gate.Send([Key(65)]);}
                if(phase is not ("idle" or "late")){
                    start=Stopwatch.GetTimestamp();
                    receiver.BeginInvoke(()=>{
                        if(phase=="listener")Application.ExitThread();
                        else {notify!(phase=="escape");notify!(false);}
                    });
                    // Deliberately do not pump the submitting thread.
                    if(!cancel.Token.WaitHandle.WaitOne(2500))throw new Exception("No takeover while UI blocked");
                    latency=Stopwatch.GetElapsedTime(start).TotalMilliseconds;
                    denied=Stops(()=>gate.Send([Key(86),Key(86,2)]));
                }
            }catch(InvalidOperationException)when(phase=="registration"&&watch.Failure!=null){denied=true;}
            finally{
                gate.Release();
                watch.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(3)).GetAwaiter().GetResult();
            }
            if(phase=="late")notify!(false);
            bool physical=phase is "plan" or "click" or "keys" or "drag" or "escape";
            bool fault=phase is "listener" or "registration";
            int expected=phase=="keys"?4:phase is "click" or "drag"?2:0;
            if((motor.Human!=null)!=(pace==Pace.Humanized)||watch.Taken!=physical||watch.Escape!=(phase=="escape")||
                denied!=(physical||fault)||fault!=(watch.Failure!=null)||gate.Held!=0||delivered!=expected||
                cancel.IsCancellationRequested!=(physical||phase=="listener")||receiver is {IsDisposed:false})
                throw new Exception("Unexpected takeover result in "+phase);
            Console.WriteLine(JsonSerializer.Serialize(new{round,pace=pace.ToString(),phase,denied,delivered,
                held=gate.Held,watch.Taken,watch.Escape,fault,latency}));
        }
        return 0;
    }
}
