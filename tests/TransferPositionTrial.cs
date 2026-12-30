using System.Diagnostics;
using System.Text.Json;
using DeskPilot;

// Unparented Windows controls only. Measure the controller's transitions and
// UIA reads with and without the shortcut. Local Select models key delivery.
// The times exclude physical actions, the clipboard and model inference.
internal static partial class TextTransferTrial
{
    static async Task Positions(){
        using var source=Editor(false);
        using var dest=Editor(false);
        source.Location=new Point(20,20);
        dest.Location=new Point(20,250);
        source.Text="de Lima.";source.Select(3,4);
        var owner=new WindowContext(1,91,1,1,null);
        var s=await Field(source);
        using var b=new Bitmap(1024,600);
        var frame=Frame.Encode(b,1,91,new(0,0,1024,600));
        int n=0;
        foreach(var key in new[]{"end","home","ctrl+a"})
        foreach(var scenario in new[]{"empty","exact","middle","partial","explicit","lost","changed","switched","moved"})
        foreach(bool robot in new[]{true,false}){
            bool fault=scenario is "lost" or "changed" or "switched" or "moved";
            string goal="Copy selected text and paste into Notes"+(scenario=="explicit"?" using the "+key+" key":"");
            var text=scenario=="empty"?"":"Lápis  42";
            bool canSkip=scenario=="empty"||!robot&&scenario is not ("middle" or "partial" or "explicit");
            var pace=robot?Pace.Robot:Pace.Humanized;
            int seed=880+n++;
            foreach(bool enabled in (seed/2)%2==0?new[]{false,true}:new[]{true,false}){
                if(!enabled&&fault)continue;
                dest.Text=text;
                var d=await Field(dest);
                var plan=TransferPlan.Observe(owner,source.Handle,s,await Read(source),"ctrl+c")!;
                VisualAction[] batch=[new("key","ctrl+c"),new("click",X:60,Y:290),new("key",key),new("key","ctrl+v")];
                plan.Bind(owner,frame,batch,d,text,new(60,290));
                void Place()=>dest.Select(key=="end"?text.Length:0,key=="ctrl+a"?text.Length:0);
                if(scenario is "middle" or "partial")dest.Select(2,scenario=="middle"?0:3);
                else Place();
                var human=robot?null:new HumanInput(seed);
                bool skipped=false,denied=false,delivered=false,injected=false;
                double checkMs=0;
                var t=Stopwatch.StartNew();
                try{
                    var released=Environment.TickCount64;
                    if(enabled)skipped=await plan.PreparePosition(pace,released,goal,key,()=>dest.Handle,async ()=>{
                        var at=Stopwatch.GetTimestamp();
                        var result=plan.OmitPlacement(owner,dest.Handle,await Field(dest),await Read(dest),goal,key);
                        checkMs=Stopwatch.GetElapsedTime(at).TotalMilliseconds;
                        return result;
                    },default);
                    if(!fault)await InputPacing.Transition(pace,human,batch[1],batch[skipped?3:2],released,null,default);
                    if(!skipped){
                        plan.RequireField(owner,await Field(dest));
                        plan.PinPlacement(dest.Handle);
                        Place();
                        if(!fault)await InputPacing.Transition(pace,human,batch[2],batch[3],Environment.TickCount64,null,default);
                    }
                    if(scenario=="lost")dest.Select(1,0);
                    if(scenario=="changed"){dest.Text="Lápis  43";Place();}
                    if(scenario=="moved")dest.Left++;
                    injected=fault;
                    plan.RequireShortcut(owner,scenario=="switched"?source.Handle:dest.Handle,await Field(dest),"ctrl+v",await Read(dest));
                    dest.SelectedText=source.SelectedText;
                    delivered=true;
                }catch(Handoff){denied=true;}
                t.Stop();
                if(scenario=="moved")dest.Left--;
                string expected=fault?(scenario=="changed"?"Lápis  43":text):key switch{
                    "home"=>"Lima"+text,"end"=>text+"Lima",_=>"Lima"};
                bool ok=denied==fault&&injected==fault&&delivered!=fault&&dest.Text==expected&&source.Text=="de Lima."&&
                    skipped==(enabled&&canSkip)&&(!robot||checkMs==0);
                Console.WriteLine(JsonSerializer.Serialize(new{key,scenario,robot,seed,enabled,skipped,checkMs,denied,injected,delivered,ok,ms=t.Elapsed.TotalMilliseconds}));
                if(!ok)throw new Exception("Unexpected placement "+key+" "+scenario);
            }
        }
    }
}
