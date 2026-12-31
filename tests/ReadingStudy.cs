using DeskPilot;
using System.IO;
using System.Diagnostics;
using System.Text.Json;
using Pane=DeskPilot.Desktop.Pane;

// One test host for both archived and current controllers. All images are
// generated for this study. No desktop window, accessibility tree or OS input.
internal static class ReadingStudy
{
    static readonly WindowContext A=new(1,1,1,1,null),B=A with{Window=2};
    static void Log(object value)=>Console.WriteLine(JsonSerializer.Serialize(value));
    static Frame Page(int zone,int digit,int size=960,int background=255){
        using var b=new Bitmap(size,size*3/5);
        using var g=Graphics.FromImage(b);
        g.Clear(Color.FromArgb(background,background,background));
        g.ScaleTransform(size/960f,size/960f);
        using var font=new Font("Consolas",23,FontStyle.Regular,GraphicsUnit.Pixel);
        for(int i=1;i<=12;i++){
            int x=(i-1)%4*240+48,y=(i-1)/4*192+70;
            g.DrawString($"Item {i:D2}",font,Brushes.SteelBlue,x,y);
            g.DrawString($"$ 1{i:D2}.{(i==zone?digit:1)}0",font,Brushes.Black,x,y+32);
        }
        return Frame.Encode(b,1,1,new(0,0,b.Width,b.Height));
    }
    static int[] Zones(SessionBehavior state){
        var hint=JsonSerializer.SerializeToElement(state.Hint()).GetProperty("windowComparison");
        return hint.ValueKind==JsonValueKind.Null?[]:hint.GetProperty("inspectRegions").Deserialize<int[]>()!;
    }
    static void Visit(SessionBehavior state,Frame a,Frame b){
        state.Begin("Compare item prices",false);state.Observe(A,a);
        state.Acted(new("scroll",X:100,Y:125,Amount:-2),a.ImageSize);state.Observe(A,a);state.Reviewed();
        state.Begin("Read other page",false);state.Observe(B,a with{Handle=2});
        state.Begin("Compare current prices",false);state.Observe(A,b);
    }
    static void Move(SessionBehavior s,Frame next,int amount){
        s.Acted(new("scroll",X:100,Y:125,Amount:amount),next.ImageSize);s.Observe(A,next);
    }
    static SessionBehavior Start(Frame a,string task="Read the document"){
        var s=new SessionBehavior(3841,()=>10);
        s.Begin(task,false);s.Observe(A,a);
        return s;
    }
    internal static void Rules(){
        var a=Page(1,1);var b=Page(6,7);var c=Page(6,8);
        void Check(bool ok,string name)=>Checks.Check(ok,"reading / "+name);
        var state=Start(a);
        Visit(state,a,b);
        Check(Zones(state).SequenceEqual([6])&&state.ReturnStatus==ReturnCue.ImageChanged&&!state.AllowApproach,
            "single changed price flagged without inventing a layout change");
        Visit(state,a,Page(1,1,960,253));
        Check(Zones(state).Length==0&&state.ReturnStatus==ReturnCue.ImageChanged,"global brightness shift cannot localize a detail");
        Visit(state,a,a);
        Check(Zones(state).Length==0&&state.ReturnStatus==ReturnCue.SameView,"identical return has no new region");
        Visit(state,a,Page(6,8,720));
        Check(Zones(state).Length==0&&state.ReturnStatus==ReturnCue.LayoutChanged,"no detail across size change");
        foreach(var variant in new[]{"same","changed","window","new task","resume","batch","other input","fixed","wait","same direction","interrupted"}){
            var s=Start(a,variant=="fixed"?"Read exactly 5 ticks":"Read");
            Move(s,b,-5);Move(s,a,3);
            Check(!s.Rethink,"ordinary scroll reversal "+variant);
            switch(variant){
                case "window":s.Observe(B,a with{Handle=2});s.Observe(A,a);break;
                case "new task":s.Begin("Read",false);s.Observe(A,a);break;
                case "resume":s.Begin("Read",true);s.Observe(A,a);break;
                case "batch":s.Acted(new("click",X:5,Y:4),a.ImageSize);break;
                case "other input":s.Acted(new("key","tab"),a.ImageSize);s.Observe(A,a);break;
                case "wait":s.Observe(A,a);break;
                case "interrupted":s.InterruptedWrite(A);s.Observe(A,a);break;
            }
            Move(s,variant=="changed"?c:b,variant=="same direction"?2:-2);
            Move(s,a,2);
            Check((s.Cause==RecoveryCause.RepeatedRoute)==(variant is "same" or "wait"),"two exact round trips only "+variant);
        }
        Pane pane=new("p",new(0,0,400,480),50){ViewSize=20};
        string? Test(double percent,int sent=3,bool start=true,double size=20)=>
            new Desktop.ReadingStroke(pane,-1).Inspect(pane with{Percent=percent,ViewSize=size},sent,start);
        Check(Test(68)!=null&&Test(63)==null&&Test(70)!=null,"measure traveled screen share and next notch");
        Check(Test(51,size:18)!=null&&Test(49)!=null&&Test(100)!=null,"extent, direction and edge invalidate more scrolling");
        Check(Test(50,1)==null&&Test(50,2,false)==null&&Test(50,4,false)!=null&&Test(50,2)!=null,
            "allow delayed response and stop a stationary gesture");
        Check(new Desktop.ReadingStroke(pane,1).Inspect(pane with{Percent=30},4,true)!=null,
            "upward movement uses the same overlap");
        Check(new Desktop.ReadingStroke(pane,-1).Inspect(null,2,false)!=null&&
            new Desktop.ReadingStroke(pane,-1).Inspect(pane with{Id="other"},1,true)!=null,"no carry into a different pane");
        Check(!Start(a,"Read after scrolling 3 times").InspectScroll&&!Start(a,"Leia depois de rolar 3 linhas").InspectScroll,
            "explicit units in either language");
        Check(new Desktop.ReadingStroke(pane,-1).Inspect(pane with{Percent=60,ViewSize=double.NaN},2,true)==null,
            "unsupported pane extent cannot predict a distance");
    }
    internal static async Task Delivery(){
        Pane origin=new("document",new(0,0,600,300),0){ViewSize=10};
        static Task NoDelay(int ms)=>throw new Exception("Unexpected artificial Robot delay");
        static Task<Pane?> NoRead()=>throw new Exception("Unexpected read");
        var sent=new List<int>();
        await Desktop.DeliverWheel(null,-8,null,1,NoRead,sent.Add,NoDelay,default);
        Checks.Check(sent.SequenceEqual([-8]),"fixed count outside reading keeps combined Robot delivery");
        sent.Clear();
        await Desktop.DeliverWheel(null,8,origin,1,NoRead,sent.Add,NoDelay,default);
        Checks.Check(sent.Count==0,"reading up from the top never wheels the parent");
        using var stop=new CancellationTokenSource();
        try{
            await Desktop.DeliverWheel(null,-8,origin,1,()=>{
                stop.Cancel();
                return Task.FromResult<Pane?>(origin with{Percent=1});
            },sent.Add,NoDelay,stop.Token);
            throw new Exception("Ignored cancellation");
        }catch(OperationCanceledException)when(stop.IsCancellationRequested){}
        Checks.Check(sent.SequenceEqual([-1]),"operator intervention during feedback prevents the next notch");
        sent.Clear();
        var reason=await Desktop.DeliverWheel(null,-8,origin,1,()=>Task.FromResult<Pane?>(origin with{Id="other"}),
            sent.Add,NoDelay,default);
        Checks.Check(sent.SequenceEqual([-1])&&reason!=null,"nested panel change breaks the Robot burst");
        sent.Clear();
        var timer=System.Diagnostics.Stopwatch.StartNew();
        bool delayed=false;
        await Desktop.DeliverWheel(null,-2,origin,1,()=>{
            delayed=timer.ElapsedMilliseconds>=12;
            return Task.FromResult<Pane?>(delayed?origin with{Percent=1}:origin);
        },sent.Add,NoDelay,default);
        Checks.Check(delayed&&sent.SequenceEqual([-1,-1]),"wait for a late pane update without replaying a wheel tick");
        foreach(int direction in new[]{-1,1})
        foreach(bool robot in new[]{false,true})
        foreach(string fault in new[]{"jump","delayed","stalled","changed","replaced","reversed","growing","mid-stall","cancel","invalid","edge"}){
            sent.Clear();
            using var token=new CancellationTokenSource();
            var first=origin with{Bounds=new(0,0,760,640),Percent=50,ViewSize=20};
            int samples=0;
            Task<Pane?> Probe(){
                samples++;
                if(fault=="cancel"&&samples==2)token.Cancel();
                var pos=fault switch{
                    "invalid"=>double.NaN,
                    "delayed" when samples<3=>50,
                    "stalled" or "replaced" or "cancel" or "changed"=>50,
                    "edge"=>direction>0?0:100,
                    "reversed"=>50+direction*3,
                    "growing"=>50-direction*(samples==1?2:12),
                    "mid-stall"=>50-direction*3,
                    _=>50-direction*15
                };
                return Task.FromResult<Pane?>(first with{Percent=pos,Id=fault=="replaced"&&samples==2?"parent":first.Id,
                    ViewSize=fault=="changed"?24:20});
            }
            int pauses=0;
            try{
                reason=await Desktop.DeliverWheel(robot?null:new HumanInput(218),direction*8,first,1,Probe,
                    sent.Add,ms=>{pauses+=ms;return Task.CompletedTask;},token.Token);
                Checks.Check(fault!="cancel"&&reason!=null&&sent.Count==(fault is "growing" or "mid-stall"?2:1)&&
                    sent.All(x=>x==direction)&&(robot?pauses==0:pauses>0)&&
                    (fault switch{"delayed" or "stalled"=>samples==3,"replaced"=>samples==2,"mid-stall"=>samples==4,_=>true}),
                    $"reading feedback / {direction} / {robot} / {fault}");
            }catch(OperationCanceledException)when(fault=="cancel"&&token.IsCancellationRequested){
                Checks.Check(sent.Count==1&&samples==2,"cancel during repeated observation before another wheel event");
            }
        }
        foreach(int scale in new[]{1,2,3}){
            sent.Clear();
            var pane=origin with{Bounds=new(0,0,500*scale,240*scale)};
            await Desktop.DeliverWheel(null,-8,pane,scale,
                ()=>Task.FromResult<Pane?>(pane with{Percent=sent.Count*100d/45}),sent.Add,NoDelay,default);
            Checks.Check(sent.SequenceEqual([-1,-1,-1]),"same overlap at display scale "+scale);
        }
    }
    internal static int Run(){
        long time=0;
        var session=new SessionBehavior(8521,()=>time);
        foreach(int size in new[]{640,960,1440}){
            var a=Page(1,1,size);
            for(int zone=1;zone<=12;zone++){
                var b=Page(zone,7,size);
                var watch=Stopwatch.StartNew();
                Visit(session,a,b);
                watch.Stop();
                var hint=JsonSerializer.SerializeToElement(session.Hint());
                var zones=Zones(session);
                bool stale=hint.GetProperty("priorReview").ValueKind!=JsonValueKind.Null;
                var loop=Start(a);
                Move(loop,b,-5);Move(loop,a,4);
                bool premature=loop.Rethink;
                Move(loop,b,-3);Move(loop,a,2);
                time+=80000;
                Log(new{size,zone,zones,time,stale,approach=session.AllowApproach,premature,
                    cause=loop.Cause.ToString(),cue=session.ReturnStatus.ToString(),ms=watch.Elapsed.TotalMilliseconds});
            }
        }
        return 0;
    }
    static async Task<string> Response(object op,CancellationToken ct){
        Log(op);
        return await Console.In.ReadLineAsync(ct)??throw new Exception("Missing browser response");
    }
    static async Task<Frame> Image(int zone,bool change,CancellationToken ct){
        string line=await Response(new{op="image",zone,change},ct);
        if(line.Length>350000)throw new Exception("Unexpected image size");
        using var stream=new MemoryStream(Convert.FromBase64String(line));
        using var bitmap=new Bitmap(stream);
        if(bitmap.Size!=new Size(960,576))throw new Exception("Unexpected study page");
        return Frame.Encode(bitmap,1,1,new(0,0,960,576));
    }
    static async Task<double> Position(object op,CancellationToken ct)=>
        double.Parse(await Response(op,ct),System.Globalization.CultureInfo.InvariantCulture);
    internal static async Task<int> Browser(bool planner){
        using var stop=new CancellationTokenSource(TimeSpan.FromMinutes(3));
        var ct=stop.Token;
        if(planner){
            using var model=new VisualModel(Provider.Terra);
            model.PrepareSession(VisualAction.Instructions,ct);
            foreach(int zone in new[]{3,10}){
                var a=await Image(zone,false,ct);
                var b=await Image(zone,true,ct);
                var state=new SessionBehavior(5610+zone);
                Visit(state,a,b);
                string goal=$"Read the current price of Item {zone:D2}. Reply only with the number, including the two digits after the decimal point. No dollar sign. Do not interact.";
                string? draft=null;
                for(int round=1;round<=2;round++){
                    var page=round==1?b:await Image(zone,true,ct);
                    if(!ResultReview.SameFrame(b,page))throw new Exception("Unstable page");
                    var packet=JsonSerializer.Serialize(new{goal,round,activeApp="Practice list",observeOnly=true,
                        attention=state.Hint(),image=new[]{960,576},screenAllowed=true,lastImageIsCurrent=true,reviewDraft=draft});
                    var timer=Stopwatch.StartNew();
                    var actions=VisualAction.Parse(await model.Ask(VisualAction.Instructions,packet,page.Jpeg,ct));
                    timer.Stop();
                    if(actions is not [var action]||round==1&&action.Op!="done"||round==2&&action.Op!="verified")
                        throw new Exception("Unexpected read-only decision");
                    if(round==1)draft=action.Value?.Trim();
                    Log(new{op="result",zone,round,draft,zones=Zones(state),decision=action.Op,ms=timer.Elapsed.TotalMilliseconds,tier=model.Tier});
                }
            }
            return 0;
        }
        foreach(int zone in Enumerable.Range(1,12)){
            var a=await Image(zone,false,ct);var b=await Image(zone,true,ct);
            var state=new SessionBehavior(6801+zone);
            Visit(state,a,b);
            Log(new{op="region",zone,zones=Zones(state),cue=state.ReturnStatus.ToString()});
        }
        foreach(var mode in new[]{"Human","Robot","Fixed"})
        foreach(int height in new[]{320,540})
        foreach(int step in new[]{0,60,115})
        foreach(int direction in new[]{-1,1}){
            var state=new SessionBehavior(5230+height+step+direction);
            state.Begin(mode=="Fixed"?"Read after exactly 8 ticks":"Read the next section",false);
            double first=await Position(new{op="start",height,step,direction},ct);
            Pane original=new("study",new(0,0,760,height),first);
            int sent=0,checks=0,scheduled=0;
            double seen=first;
            Pane? pane=state.InspectScroll?original with{ViewSize=height/32d}:null;
            string? reason=await Desktop.DeliverWheel(mode=="Robot"?null:state.Hands,direction*8,pane,1,
                ()=>{
                    checks++;
                    return Task.FromResult<Pane?>(original with{Percent=seen,ViewSize=height/32d});
                },amount=>{
                    seen=Position(new{op="tick",amount},ct).GetAwaiter().GetResult();
                    sent+=Math.Abs(amount);
                },ms=>{scheduled+=ms;return Task.CompletedTask;},ct);
            Log(new{op="wheel",mode,height,step,direction,sent,checks,scheduled,reason});
        }
        return 0;
    }
}
