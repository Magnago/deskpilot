using DeskPilot;
using System.Diagnostics;
using System.Text.Json;
using System.IO;
using Pane=DeskPilot.Desktop.Pane;

// Isolated synthetic Chrome pages. The planner sees only rendered pixels,
// receipts and a question. Exact scroll offsets and answers stay in the lab.
internal static class ScanRoute
{
    static async Task<string> Ask(object message,CancellationToken ct){
        Console.WriteLine(JsonSerializer.Serialize(message));
        return await Console.In.ReadLineAsync(ct)??throw new IOException("Study browser disconnected.");
    }
    internal static async Task<int> Run(string test){
        using var lifetime=new CancellationTokenSource(TimeSpan.FromMinutes(6));
        var ct=lifetime.Token;
        bool planner=test!="--scan-browser";
        bool alternate=test is "--scan-extra" or "--scan-tail";
        int faults=0;
        int[] cases=planner?(alternate?[4,5]:[0,1]):Enumerable.Range(0,8).ToArray();
        foreach(int index in cases)
        foreach(bool robot in new[]{index%2==1,index%2==0}){
            if(test=="--scan-tail"&&(index!=5||robot))continue;
            bool up=(index&1)!=0;
            int h=new[]{560,560,540,400,506,612,540,320}[index];
            int header=new[]{58,58,60,54,72,78,60,58}[index];
            int step=new[]{340,340,100,110,302,352,0,96}[index];
            int row=new[]{14,67,16,69,13,65,40,70}[index];
            int seed=1490+index;
            int direction=up?1:-1;
            string goal=alternate?
                $"Encontre o código da linha {row:D2} nesta tabela. Use apenas a rolagem vertical nesta página. Responda só com o código numérico de quatro dígitos.":
                $"Find the code in row {row:D2} in this table. Use only vertical scrolling on this page. Reply only with the four-digit code.";
            var state=new SessionBehavior(seed);
            state.Begin(goal,false);
            if(!state.InspectScroll)throw new Exception("Reading scope not recognized");
            var human=robot?null:state.Hands;
            var pace=robot?Pace.Robot:Pace.Humanized;
            async Task<Pane> Read(object request){
                var values=JsonSerializer.Deserialize<double[]>(await Ask(request,ct))!;
                return new Pane("table",new(0,0,960,h),values[0]){ViewSize=values[1]};
            }
            var pane=await Read(new{op="start",index,h,header,step,up,seed,alternate});
            var owner=new WindowContext(1,1,1,1,null);
            var review=new ResultReview();
            async Task<Frame> View(){
                var bytes=Convert.FromBase64String(await Ask(new{op="capture"},ct));
                using var stream=new MemoryStream(bytes);
                using var bitmap=new Bitmap(stream);
                if(bitmap.Size!=new Size(960,h))throw new Exception("Unexpected page size");
                return Frame.Encode(bitmap,1,1,new(0,0,960,h));
            }
            var receipts=new List<string>();
            var gestures=new List<object>();
            var decisions=new List<string>();
            var calls=new List<double>();
            var positions=new List<double>{pane.Percent};
            int pauses=0,probes=0;
            string? answer=null;
            var timer=Stopwatch.StartNew();
            using var model=planner?new VisualModel(Provider.Terra):null;
            model?.PrepareSession(VisualAction.Instructions,ct);
            var frame=await View();
            bool stable=false;
            for(int round=1;round<=(planner?7:1);round++){
                state.Observe(owner,frame);
                VisualAction a=new("scroll",X:480,Y:h/2,Amount:direction*8);
                if(model!=null){
                    var packet=JsonSerializer.Serialize(new{goal,round,remainingDecisions=8-round,activeApp="Chrome",
                        image=new[]{960,h},executed=receipts,attention=robot?null:(object)state.Hint(),
                        reviewDraft=review.Draft,lastImageIsCurrent=true,screenAllowed=true});
                    int delay=review.Draft==null?human?.ReadingMilliseconds(frame)??0:0;
                    var at=Stopwatch.GetTimestamp();
                    string response;
                    try{response=await model.AskImages(VisualAction.Instructions,packet,[frame.Jpeg],ct);}
                    catch(InvalidOperationException){
                        decisions.Add("planner-unavailable");
                        calls.Add(Stopwatch.GetElapsedTime(at).TotalMilliseconds);
                        break;
                    }
                    var elapsed=Stopwatch.GetElapsedTime(at).TotalMilliseconds;
                    calls.Add(elapsed);
                    if(delay>elapsed)await Task.Delay((int)(delay-elapsed),ct);
                    VisualAction[] plan;
                    try{plan=VisualAction.Parse(response);}catch(JsonException){decisions.Add("invalid");break;}
                    if(plan.Length!=1){decisions.Add("batch-refused");break;}
                    a=plan[0];
                    decisions.Add(a.Op);
                    if(a.Op is "verified" or "done"){
                        var fresh=await View();
                        if(!review.Confirm(owner,frame,owner,fresh))break;
                        if(a.Op=="done"&&review.Defer(a.Value!,true,round,frame)){frame=fresh;continue;}
                        answer=(a.Op=="verified"?review.Draft:a.Value)?.Trim();
                        stable=answer!=null;
                        break;
                    }
                    if(a.Op!="scroll"||!a.Fits(frame))break;
                }
                review.Continued();
                int requested=a.Amount!.Value,sent=0;
                var before=pane.Percent;
                var watch=Stopwatch.StartNew();
                Task Pause(int ms){
                    pauses+=ms;
                    return planner?Task.Delay(ms,ct):Task.CompletedTask;
                }
                if(human!=null)await Pause(human.BeforeScroll());
                string? reason=await Desktop.DeliverWheel(human,requested,pane,1,
                    ()=>{probes++;return Task.FromResult<Pane?>(pane);},
                    delta=>{
                        pane=Read(new{op="tick",x=a.X,y=a.Y,delta}).GetAwaiter().GetResult();
                        sent+=delta;
                    },Pause,ct);
                var actual=a with{Amount=sent};
                if(sent!=0)state.Acted(actual,frame.ImageSize);
                if(reason!=null)receipts.Add(reason);
                receipts.Add($"scroll {sent} ticks");
                if(planner)await InputPacing.Transition(pace,human,actual,null,Environment.TickCount64,null,ct);
                frame=await View();
                positions.Add(pane.Percent);
                gestures.Add(new{requested,sent,before,after=pane.Percent,reason,ms=watch.Elapsed.TotalMilliseconds});
            }
            var total=timer.Elapsed.TotalMilliseconds;
            var evidence=JsonSerializer.Deserialize<JsonElement>(await Ask(new{op="finish",row,answer},ct));
            bool skipped=evidence.GetProperty("missing").GetArrayLength()>0;
            bool ok=planner?stable&&evidence.GetProperty("correct").GetBoolean()&&evidence.GetProperty("full").GetBoolean():
                !skipped&&evidence.GetProperty("events").GetInt32()>0;
            if(!ok)faults++;
            Console.WriteLine(JsonSerializer.Serialize(new{op="result",index,robot,planner,seed,up,step,h,header,row,goal,positions,
                gestures,pauses,probes,decisions,calls,answer,stable,tier=model?.Tier,total,evidence,skipped,ok}));
        }
        return faults==0?0:1;
    }
}
