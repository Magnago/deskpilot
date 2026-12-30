using System.Diagnostics;
using System.Text.Json;
using DeskPilot;

// Two unparented text controls. Simulate the time between pointer release
// and paste. No system clipboard, global mouse or global keyboard calls.
internal static partial class TextTransferTrial
{
    static async Task ClickPositions(){
        using var source=Editor(false);
        using var dest=Editor(false);
        source.Location=new Point(20,20);
        dest.Location=new Point(20,250);
        var owner=new WindowContext(1,91,1,1,null);
        using var b=new Bitmap(1024,600);
        var frame=Frame.Encode(b,1,91,new(0,0,1024,600));
        int failed=0;
        foreach(bool robot in new[]{false,true})
        foreach(bool cut in new[]{false,true})
        foreach(var scenario in new[]{"first","middle","last","empty","unicode","repeat","drift","different-focus","selected","value","late","replaced","cancel"}){
            using var cancel=new CancellationTokenSource();
            bool fault=scenario is "drift" or "different-focus" or "selected" or "value" or "late" or "replaced" or "cancel";
            string value=scenario switch{
                "empty"=>"","unicode"=>"água 🪁 café","repeat" or "drift"=>"one two one two",_=>"first last"};
            int index=scenario switch{"first" or "empty"=>0,"last"=>value.Length,"unicode"=>8,"repeat" or "drift"=>4,_=>6};
            source.Text="A Lima B";source.Select(2,4);
            dest.Text=value;
            var key=cut?"ctrl+x":"ctrl+c";
            var s=await Field(source);
            var d=await Field(dest);
            var plan=TransferPlan.Observe(owner,source.Handle,s,await Read(source),key)!;
            VisualAction[] batch=[new("key",key),new("click",X:60,Y:290),new("key","ctrl+v")];
            plan.Bind(owner,frame,batch,d,value,new(60,290));
            var port=new Port();
            var transfer=new Transfer(port);
            var prior=transfer.BeginCopy();
            var original=await Read(source);
            plan.RequireShortcut(owner,source.Handle,s,key,original);
            var copy=transfer.PrepareText(key,original)!;
            copy.Before(await Read(source));
            transfer.BeforeCopy(prior);
            string payload=source.SelectedText;
            if(cut)source.SelectedText="";
            port.stamp=new(12,91);
            await transfer.AwaitCopy(prior,91,()=>{},cancel.Token);
            await copy.Confirm(()=>Read(source),()=>{},cancel.Token);
            dest.Select(index,0);
            bool delivered=false,denied=false;
            double probeMs=0;
            long released=Environment.TickCount64;
            long started=Stopwatch.GetTimestamp();
            try{
#if !BASELINE78
                plan.PinClick(owner,dest.Handle,await Field(dest),await Read(dest));
                probeMs=Stopwatch.GetElapsedTime(started).TotalMilliseconds;
#endif
                if(scenario=="drift")dest.Select(index+8,0);
                if(scenario=="selected")dest.Select(index,1);
                if(scenario=="value"){dest.Text=value+"!";dest.Select(index,0);}
                if(scenario=="cancel")cancel.Cancel();
                await InputPacing.Transition(robot?Pace.Robot:Pace.Humanized,robot?null:new HumanInput(9184),
                    batch[1],batch[2],released,null,cancel.Token);
                cancel.Token.ThrowIfCancellationRequested();
                var range=await Read(dest);
                var field=await Field(dest);
                plan.RequireShortcut(owner,scenario=="different-focus"?source.Handle:dest.Handle,
                    scenario=="replaced"?field with{Identity=field.Identity+1}:field,"ctrl+v",range);
                var paste=transfer.PrepareText("ctrl+v",range)!;
                if(scenario=="late")dest.Select(0,0);
                paste.Before(await Read(dest));
                transfer.CheckCopy();
                dest.SelectedText=payload;
                delivered=true;
                await paste.Confirm(()=>Read(dest),()=>{},cancel.Token);
            }catch(Handoff){denied=true;}
            catch(OperationCanceledException)when(cancel.IsCancellationRequested){denied=true;}
            finally{transfer.Finish();}
            double ms=Stopwatch.GetElapsedTime(started).TotalMilliseconds;
            var expected=fault?(scenario=="value"?value+"!":value):value.Insert(index,"Lima");
            bool preserved=dest.Text==expected&&source.Text==(cut?"A  B":"A Lima B");
            bool ok=preserved&&denied==fault&&delivered!=fault;
            Console.WriteLine(JsonSerializer.Serialize(new{scenario,robot,cut,denied,delivered,preserved,ok,probeMs,ms}));
            if(!ok)failed++;
        }
        if(failed>0)throw new Exception($"{failed} click-only transfer failures");
    }
}
