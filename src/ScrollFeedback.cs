using System.Runtime.InteropServices;
using System.Windows.Automation;

namespace DeskPilot;
internal sealed partial class Desktop
{
    internal bool VisualReading{get;init;}
    internal bool RobotReading{get;init;}
    // Set while screens are gathered without the model, so that none is passed over.
    internal bool OneViewOnly{get;set;}
    internal int WheelSent{get;private set;}
    // The page just before the last wheel turn, for telling when it has come to rest.
    internal Glimpse? BeforeWheel{get;private set;}
    internal string? WheelStop{get;private set;}
    internal int UnconfirmedScrolls{get;private set;}
    internal const string NoPaneMovement="No pane movement confirmed. Inspect before scrolling further.";
    internal double GlideSeconds{get;private set;}
    internal readonly record struct Pane(string Id,System.Windows.Rect Bounds,double Percent)
    {
        // Percentage of the entire document that fits in the viewport.
        // Some providers do not expose a usable extent.
        internal double ViewSize{get;init;}
        internal bool AtEdge(int direction)=>direction>0?Percent<=0:Percent>=100;
        internal string? StopReason(Pane? next,int direction){
            if(next is not {} seen||seen.Id!=Id||seen.Bounds!=Bounds)return "Recheck the scrolling area.";
            if(seen.AtEdge(direction))return "Reached the edge of the pane.";
            if((seen.Percent-Percent)*direction>.1)return "Unexpected scroll direction. Check the pane.";
            return null;
        }
    }
    // One reading gesture, never a source of input. Percent is measured
    // against the scrollable range, not against the entire document.
    internal sealed class ReadingStroke
    {
        readonly Pane origin;
        readonly int direction;
        Pane last;
        int next=1,measured;
        readonly double limit;
        internal bool CanPair{get;private set;}
        internal ReadingStroke(Pane first,int sign,double dpiScale=1){
            origin=last=first;
            direction=sign;
            // UIA bounds include fixed bars. On short panels, reserving
            // only a percentage can leave less than one visible line.
            double height=first.Bounds.Height/Math.Max(1,dpiScale);
            limit=Math.Clamp(1-88/Math.Max(1,height),.55,.88);
        }
        internal bool Probe(int sent,bool start)=>sent>0&&(start||sent>=next);
        // A tall pane does not imply small wheel increments. Check the
        // first notch before committing to another and keep all estimates
        // local to this gesture. A repeated reading is not a new notch.
        internal bool Pending(Pane? current)=>current is {} at&&at.Id==last.Id&&at.Bounds==last.Bounds&&
            at.Percent==last.Percent&&at.ViewSize.Equals(last.ViewSize)&&!at.AtEdge(direction);
        internal string? Inspect(Pane? current,int sent,bool start){
            CanPair=false;
            if(last.StopReason(current,direction) is {} reason)return reason;
            var at=current!.Value;
            if(!double.IsFinite(at.Percent)||at.Percent<0||at.Percent>100)
                return "Cannot verify the scroll position. Inspect the current pane.";
            double delta=(last.Percent-at.Percent)*direction;
            int events=sent-measured;
            last=at;measured=sent;
            double progress=(origin.Percent-at.Percent)*direction;
            if(progress<0||delta<0)return "Unexpected scroll direction. Inspect the current pane.";
            if(at.ViewSize is >0 and <100&&origin.ViewSize is >0 and <100&&
               Math.Abs(at.ViewSize-origin.ViewSize)>origin.ViewSize*.025)
                return "The document extent changed. Check the new content.";
            if(progress==0){
                next=sent+1;
                return (sent>=4||sent>=2&&start)?NoPaneMovement:null;
            }
            double extent=origin.ViewSize;
            if(extent is not (>0 and <100)||at.ViewSize is not (>0 and <100)){
                next=sent+1;
                return null;
            }
            double unit=(100-extent)/(100*extent);
            double screens=progress*unit;
            // A small first response can hide a larger later step. Use
            // the greater of the recent and whole-gesture rates.
            double rate=Math.Max(screens/sent,delta*unit/Math.Max(1,events));
            if(screens>=.78||screens+rate>limit+1e-8){
                CanPair=screens>=.35&&screens<=limit+1e-8&&at.ViewSize==extent&&at.Id.Length>0;
                return "Stopped after observed movement. Check the newly visible rows before continuing.";
            }
            int ahead=(int)Math.Min(3,Math.Floor((Math.Min(.78,limit)-screens)/rate+1e-8));
            next=sent+(sent==1?1:Math.Clamp(ahead,1,3));
            return null;
        }
    }
    internal static Pane? VerticalPane(AutomationElement node,System.Windows.Rect bounds){
        if(node.TryGetCurrentPattern(ScrollPattern.Pattern,out var value)&&value is ScrollPattern scroll&&
           node.GetRuntimeId() is {Length:>0} id){
            var vertical=scroll.Current;
            if(vertical.VerticallyScrollable&&vertical.VerticalScrollPercent is >=0 and <=100)
                return new Pane(string.Join(".",id),bounds,vertical.VerticalScrollPercent){ViewSize=vertical.VerticalViewSize};
        }
        return null;
    }
    static Pane? ReadPane(Point point,bool strict){
        try{
            var at=new System.Windows.Point(point.X,point.Y);
            var node=AutomationElement.FromPoint(at);
            // Chromium exposes overflow containers in raw UIA but often
            // omits them from the control view. Follow just one ancestor
            // chain so a moving inner pane is not mistaken for a fixed page.
            bool chromium=node?.Current.FrameworkId=="Chrome";
            var walker=chromium?TreeWalker.RawViewWalker:TreeWalker.ControlViewWalker;
            for(int i=0;i<(chromium?20:9)&&node!=null;i++){
                var info=node.Current;
                if(info.IsPassword||info.ControlType==ControlType.Window)return null;
                if(strict&&(!info.IsEnabled||info.IsOffscreen||info.ControlType==ControlType.Edit||
                   info.ControlType==ControlType.ComboBox||info.ControlType==ControlType.Slider||
                   info.ControlType==ControlType.Spinner||info.ControlType==ControlType.List))return null;
                if(info.BoundingRectangle.Contains(at)&&VerticalPane(node,info.BoundingRectangle) is {} pane)return pane;
                node=walker.GetParent(node);
            }
        }catch(Exception e)when(e is InvalidOperationException or COMException or ElementNotAvailableException){}
        return null;
    }
    // Optional orientation before the first comparison decision. Unlike a
    // wheel probe this must not move, or assume the location of, the cursor.
    internal async Task<string?> ComparisonEdge(WindowContext ctx,Frame frame){
        var pair=await CentralPane(ctx,frame,true);
        return ScanPair.Edge(frame.Bounds,pair?.First,pair?.Second);
    }
    internal async Task<ReadingExtent.Position?> ReadingPosition(WindowContext ctx,Frame frame,int direction){
        var pair=await CentralPane(ctx,frame,false);
        return pair is {} p&&p.First==p.Second?new(ctx,frame.Bounds,p.First,direction):null;
    }
    static readonly SemaphoreSlim readingProbe=new(1);
    async Task<(Pane First,Pane Second)?> CentralPane(WindowContext ctx,Frame frame,bool edgeOnly){
        if(frame.Host!=null||frame.Handle!=ctx.Window||frame.Pid!=ctx.Pid||Hidden.Length!=0||
           AccessGate.Stuck(ctx.Pid)||!ctx.Valid||!frame.SameWindow())return null;
        var a=Locate(frame,frame.ImageSize.Width*2/5,frame.ImageSize.Height/2);
        var b=Locate(frame,frame.ImageSize.Width*3/5,frame.ImageSize.Height*2/3);
        bool Ready(){
            Guard(ctx.Window);
            return ctx.Valid&&frame.SameWindow()&&Hidden.Length==0&&!AccessGate.Stuck(ctx.Pid)&&
                GetAncestor(WindowFromPoint(a),2)==ctx.Window&&GetAncestor(WindowFromPoint(b),2)==ctx.Window&&
                Popups(ctx.Window).Count==0;
        }
        if(!Ready()||!edgeOnly&&!readingProbe.Wait(0))return null;
        using var limit=CancellationTokenSource.CreateLinkedTokenSource(stop);
        limit.CancelAfter(100);
        var token=limit.Token;
        var start=InteractionTiming.Now;
        try{
            var result=await Task.Run<(Pane,Pane)?>(()=>{
                try{
                    if(token.IsCancellationRequested)return null;
                    var first=ReadPane(a,true);
                    if(first==null||edgeOnly&&first.Value.Percent is not (0 or 100)||token.IsCancellationRequested)return null;
                    return ReadPane(b,true) is {} second?(first.Value,second):null;
                }finally{if(!edgeOnly)readingProbe.Release();}
            }).WaitAsync(token);
            return Ready()?result:null;
        }catch(OperationCanceledException)when(!stop.IsCancellationRequested){return null;}
        finally{Metrics.Record(edgeOnly?"comparison-edge":"reading-position",start);}
    }
    async Task<Pane?> ReadPaneWithin(WindowContext ctx,Point p,bool strict=false){
        if(AccessGate.Stuck(ctx.Pid))return null;
        Check(ctx,p);
        try{return await Task.Run(()=>ReadPane(p,strict),stop).WaitAsync(TimeSpan.FromMilliseconds(150),stop);}
        catch(TimeoutException){return null;}
        finally{Check(ctx,p);}
    }
    async Task Wheel(WindowContext ctx,Point p,int amount,ScanPair? scan,Frame reference,WheelTrail? trail){
        WheelSent=0;WheelStop=null;GlideSeconds=0;
        BeforeWheel=pace==Pace.Robot&&Web(ctx)?Glimpse.Take(Frame.Rect(ctx.Window)):null;
        bool inspect=human?.Behavior?.InspectScroll==true||pace==Pace.Robot&&(RobotReading||OneViewOnly);
        var probe=inspect?ReadPaneWithin(ctx,p):null;
        if(human!=null)await Task.Delay(human.BeforeScroll(),stop);
        var pane=probe!=null?await probe:null;
        // A browser pane of known height takes one turn of the wheel, always less than the
        // pane itself, so that no line is skipped. The next picture shows the result.
        if(pace==Pace.Robot&&scan==null&&trail==null&&Web(ctx)&&pane is {ViewSize:>0 and <100} known){
            int direction=Math.Sign(amount);
            if(known.AtEdge(direction)){WheelStop="Already at this edge. Check the active pane before scrolling again.";return;}
            amount=direction*Math.Min(Math.Abs(amount),OneView(known.Bounds.Height,GetDpiForWindow(ctx.Window)/96d,SystemInformation.MouseWheelScrollLines));
            Check(ctx,p);
            Send(new Input{MouseFlags=0x800,Wheel=amount*120});
            WheelSent=amount;
            return;
        }
        bool unmeasured=inspect&&Math.Abs(amount)>1&&pane is not {ViewSize:>0 and <100};
        var focus=scan==null&&!unmeasured?0:KeyFocus(ctx.Window);
        bool Ready(){
            Check(ctx,p);
            return ctx.Valid&&SharedMouse.At==p&&focus!=0&&KeyFocus(ctx.Window)==focus&&
                Hidden.Length==0&&!AccessGate.Stuck(ctx.Pid)&&Popups(ctx.Window).Count==0;
        }
        bool VisualReady()=>Ready()&&reference.SameWindow();
        async Task<Frame?> Image(){
            var start=InteractionTiming.Now;
            try{
                var view=await Look(ctx,allowLive:false);
                return Hidden.Length==0&&!AccessGate.Stuck(ctx.Pid)?view:null;
            }finally{Metrics.Record("scroll-visual",start);}
        }
        WheelView? visual=null;
        if(unmeasured&&VisualReading&&reference.Host==null&&VisualReady()&&
           (pane==null||pane.Value.Bounds.Height>=reference.Bounds.Height*.92)){
            if(pane!=null){trail?.Clear();trail=null;}
            trail?.Begin(ctx,focus,reference,amount);
            visual=new(reference,Image,VisualReady,trail:trail);
        }else trail?.Clear();
        // If a protected observation is unavailable, make only one
        // reading step. Fixed wheel counts never enter this branch.
        bool single=visual==null&&(unmeasured||scan!=null&&pane==null);
        if(single)amount=Math.Sign(amount);
        async Task<bool> Observe(Pane at,int sent){
            var start=InteractionTiming.Now;
            try{
                return await scan!.Observe(at,sent,()=>Look(ctx,allowLive:false),
                    ()=>ReadPaneWithin(ctx,p,true),Ready,stop);
            }finally{Metrics.Record("scroll-midpoint",start);}
        }
        var glide=scan==null&&!single?human?.Behavior?.Target?.Glide(amount):null;
        WheelStop=await DeliverWheel(human,amount,pane,pane==null?1:GetDpiForWindow(ctx.Window)/96d,
            ()=>ReadPaneWithin(ctx,p,scan is {FirstTicks:>0}),delta=>{
                Check(ctx,p);
                if(scan is {FirstTicks:>0}&&!Ready()||visual!=null&&!VisualReady())
                    throw new Reobserve("Reading interrupted. Check the current view.");
                Send(new Input{MouseFlags=0x800,Wheel=delta*120});
                WheelSent+=delta;
            },ms=>Task.Delay(ms,stop),stop,scan==null?null:Observe,visual,glide);
        if(WheelStop==NoPaneMovement)UnconfirmedScrolls++;
        GlideSeconds=(glide?.SpentMs??0)/1000;
        trail?.Finish(WheelSent);
        if(single)WheelStop??="No reliable scroll extent. Inspect the current view.";
    }
    // Wheel steps that keep at least 88 pixels, or 15 percent, of the last view on screen.
    internal static int OneView(double height,double scale,int lines){
        double tick=Math.Max(1,lines<=0?3:lines)*100d/3*scale;
        return (int)Math.Clamp(Math.Floor(Math.Min(height*.85,height-88*scale)/tick),1,10);
    }
    // Robot has no artificial timer. A single combined delta is interpreted
    // as a single line step by some controls. Use individual events only
    // for reading, with pane or image feedback before continuing.
    internal static async Task<string?> DeliverWheel(HumanInput? human,int amount,Pane? pane,double scale,
        Func<Task<Pane?>> sample,Action<int> send,Func<int,Task> pause,CancellationToken stop,
        Func<Pane,int,Task<bool>>? observe=null,WheelView? visual=null,ReadingGlide? glide=null){
        stop.ThrowIfCancellationRequested();
        if(human==null&&pane==null&&visual==null){send(amount);return null;}
        var direction=Math.Sign(amount);
        if(pane?.AtEdge(direction)==true)
            return "Already at this edge. Check the active pane before scrolling again.";
        var reading=pane is {} first?new ReadingStroke(first,direction,scale):null;
        var ticks=glide?.Ticks??human?.Scroll(amount)??Enumerable.Repeat(new WheelTick(direction,0,false),Math.Abs(amount));
        int sent=0,firstPart=0;
        foreach(var tick in ticks){
            int delay=tick.Pause;
            if(glide!=null&&sent!=0&&tick.Starts&&glide.Next() is >0 and var dwell){
                // Read before the movement checks, so that they stay fresh.
                if(glide.LooksBack(dwell)){
                    int back=Math.Min(3000,dwell/3);
                    await pause(dwell-back-350);
                    stop.ThrowIfCancellationRequested();
                    send(-direction);
                    try{await pause(back);}
                    finally{if(!stop.IsCancellationRequested)send(direction);}
                    await pause(350);
                }else await pause(dwell);
                stop.ThrowIfCancellationRequested();
                glide.Spent(dwell);
            }
            if(sent!=0&&visual!=null){
                var start=InteractionTiming.Now;
                if(await visual.Inspect(direction,stop) is {} halt)return halt;
                delay-=(int)System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            }
            if(delay>0)await pause(delay);
            stop.ThrowIfCancellationRequested();
            if(reading!=null&&reading.Probe(sent-firstPart,tick.Starts)){
                // Delivery can return before the app consumes the wheel.
                // Re-read the same pane, never retry by sending input.
                var current=await sample();
                stop.ThrowIfCancellationRequested();
                for(int retry=0;retry<2&&reading.Pending(current);retry++){
                    // UIA can return the same cached position repeatedly in a
                    // single browser frame. Poll again after a frame boundary.
                    // The guard in sample checks focus and pointer again.
                    await Task.Delay(retry==0?16:40,stop);
                    current=await sample();
                    stop.ThrowIfCancellationRequested();
                }
                if(reading.Pending(current))return NoPaneMovement;
                if(reading.Inspect(current,sent-firstPart,tick.Starts) is {} reason){
                    if(firstPart!=0||!reading.CanPair||observe==null||current is not {} at||
                       !await observe(at,sent))return reason;
                    stop.ThrowIfCancellationRequested();
                    firstPart=sent;
                    reading=new ReadingStroke(at,direction,scale);
                }
            }
            send(tick.Direction);
            sent++;
        }
        return null;
    }
}
