using System.Diagnostics;
using System.Text.Json;
using DeskPilot;

// One private, newline-delimited pipe to the local browser fixture. Commands
// contain only fixed test coordinates. No connection to a native Desktop.
internal static class BrowserGrip
{
    static string Exchange(object packet){
        Console.WriteLine(JsonSerializer.Serialize(packet));
        return Task.Run(Console.ReadLine).WaitAsync(TimeSpan.FromSeconds(4)).GetAwaiter().GetResult()
            ??throw new Exception("Browser closed");
    }
    internal static async Task<int> Run(){
        using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(80));
        foreach(bool robot in new[]{false,true})
        foreach(string scenario in new[]{"clean","approach","mid","last","lost","transfer","repeat"}){
            Point start=new(95,140),end=new(626,220);
            var s=new SessionBehavior(9847+scenario.Length);
            s.Begin("Move the lab card into the folder",false);
            var hand=robot?null:s.Hands;
            var token=timeout.Token;
            Desktop.GripState state=default;
            var target=new Desktop.Field(false,false,false,false,14,new(545,160,162,120),"1.1",false);
            bool same=true;
            int samples=0,checks=0;
            Point point=start;
            void Action(string op){
                var fields=Exchange(new{op,robot,scenario,x=point.X,y=point.Y}).Split(' ');
                state=fields[0] switch{
                    "origin"=>new(1,2,1,0),"other"=>new(1,3,1,0),"none"=>new(1,0,0,0),
                    _=>throw new Exception("Unknown owner")
                };
                same=fields[1]=="original";
            }
            void Match(){
                var observed=same?target:target with{RuntimeId="1.2"};
                if(!Desktop.SameDragTarget(target,observed))throw new Reobserve("Replaced test destination");
            }
            var grip=new Desktop.Grip(1,()=>state,token);
            Task Verify(){
                checks++;grip.Guard();Action("probe");grip.Guard();Match();
                return Task.CompletedTask;
            }
            async Task Travel(Point destination,Func<Task>? inspect){
                var path=hand?.Pointer(point,destination,dragging:true);
                var clock=Stopwatch.StartNew();
                var origin=point;
                while(point!=destination||path is {Done:false}){
                    token.ThrowIfCancellationRequested();
                    if(inspect!=null&&Desktop.Halfway(origin,point,destination)){
                        await inspect();inspect=null;
                    }
                    var next=path?.Next(clock.Elapsed.TotalMilliseconds)??destination;
                    if(next==point){await Task.Delay(1,token);continue;}
                    grip.Guard();
                    point=next;
                    Action("move");samples++;
                    if(hand!=null)await Task.Delay(hand.MotionTick(path!.Progress),token);
                }
            }
            Action("begin");
            Match();
            string status="ok";
            try{
                Action("approach");Match();
                await grip.Run(down=>Action(down?"down":"up"),
                    ()=>Desktop.GuideDrag(start,end,hand,token,Travel,Verify),()=>Action("cancel"));
            }catch(Reobserve){status="changed";}
            catch(Handoff){status="lost";}
            string expected=scenario switch{"clean" or "repeat"=>"ok","lost" or "transfer"=>"lost",_=>"changed"};
            if(status!=expected||state.Capture!=0)throw new Exception("Unexpected drag outcome "+scenario+" "+status);
            if(Exchange(new{op="result",scenario,robot,status,samples,checks})!="ok")throw new Exception("Missing confirmation");
        }
        return 0;
    }
}
