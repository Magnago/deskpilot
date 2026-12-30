using DeskPilot;
using System.Reflection;
using System.Runtime.InteropServices;
using Pane=DeskPilot.Desktop.Pane;
using System.Windows.Automation;
using System.Windows.Interop;
using System.Windows.Threading;
using System.Windows.Input;
using System.Diagnostics;
using System.Text.Json;
using W=System.Windows;
using C=System.Windows.Controls;

// Private WPF surface. Compile this same source against the two older
// controller assemblies with LEGACY89 or LEGACY45 for comparison.
internal static class DocumentReading
{
    internal static int Run(bool jumps=false){
        var dispatcher=Dispatcher.CurrentDispatcher;
        int status=1;
        async void Start(){
            try{if(jumps)await Jumps();else await Exercise();status=0;}
            catch(Exception ex){Console.Error.WriteLine(ex);}
            finally{dispatcher.BeginInvokeShutdown(DispatcherPriority.Background);}
        }
        dispatcher.InvokeAsync(Start);
        Dispatcher.Run();
        return status;
    }
    [DllImport("user32.dll")] static extern bool IsWindowVisible(nint hwnd);
    static readonly bool adaptive=typeof(Desktop).GetNestedType("ReadingStroke",BindingFlags.NonPublic)!=null;
    static async Task Exercise(){
        foreach(int height in new[]{240,360,540})
        foreach(int header in new[]{0,64})
        foreach(bool robot in new[]{false,true})
            await Read(height,header,robot,32,false);
        foreach(var (height,header,row) in new[]{(294,52,26),(422,70,34)})
        foreach(bool up in new[]{false,true})
        foreach(bool robot in new[]{false,true})
            await Read(height,header,robot,row,up);
    }
    static async Task Jumps(){
        foreach(var (height,header,row,step) in new[]{(588,74,36,348),(704,82,42,418)})
        foreach(bool lag in new[]{false,true})
        foreach(bool up in new[]{false,true})
        foreach(bool robot in new[]{false,true})
            await Read(height,header,robot,row,up,step,lag);
    }
    static async Task Read(int height,int header,bool robot,int row,bool up,int step=0,bool lag=false){
        const int count=100;
        int direction=up?1:-1;
        const double width=760;
        using var host=new HwndSource(new HwndSourceParameters("DeskPilot private reader",(int)width,height){
            WindowStyle=unchecked((int)0x80000000),ExtendedWindowStyle=0x08000080});
        var article=new C.StackPanel();
        if(header>0)article.Children.Add(new C.Border{Height=header});
        for(int i=1;i<=count;i++)article.Children.Add(new C.TextBlock{Height=row,Text=$"Record {i:D3}    Group {(i*37+14)%97:D2}"});
        var viewer=new C.ScrollViewer{Width=width,Height=height,Content=article,VerticalScrollBarVisibility=C.ScrollBarVisibility.Visible};
        W.Automation.AutomationProperties.SetAutomationId(viewer,"isolated-reader");
        var layout=new C.Grid{Width=width,Height=height};
        layout.Children.Add(viewer);
        if(header>0)layout.Children.Add(new C.TextBlock{Text="Current entries",Height=header,VerticalAlignment=W.VerticalAlignment.Top,
            Background=W.Media.Brushes.LightSteelBlue});
        host.RootVisual=layout;
        layout.Measure(new W.Size(width,height));layout.Arrange(new W.Rect(0,0,width,height));layout.UpdateLayout();
        var hwnd=host.Handle;
        if(IsWindowVisible(hwnd))throw new Exception("Test surface must be hidden");
        var el=await Task.Run(()=>{
            var root=AutomationElement.FromHandle(hwnd);
            var target=root.FindFirst(TreeScope.Subtree,new PropertyCondition(AutomationElement.AutomationIdProperty,"isolated-reader"));
            if(target==null)throw new Exception("No viewer");
            return target;
        }).WaitAsync(TimeSpan.FromSeconds(5));
        int probes=0;double probeMs=0;
        async Task<(Pane pane,double extent)> Probe(){
            var timer=Stopwatch.StartNew();
            var value=await Task.Run(()=>{
#if LEGACY89 || LEGACY45
                var pattern=(ScrollPattern)el.GetCurrentPattern(ScrollPattern.Pattern);
                var p=new Pane(string.Join(".",el.GetRuntimeId()),el.Current.BoundingRectangle,pattern.Current.VerticalScrollPercent);
                return (p,pattern.Current.VerticalViewSize);
#else
                var p=Desktop.VerticalPane(el,el.Current.BoundingRectangle)??throw new Exception("Missing ScrollPattern");
                return (p,p.ViewSize);
#endif
            }).WaitAsync(TimeSpan.FromSeconds(2));
            probeMs+=timer.Elapsed.TotalMilliseconds;probes++;
            if(Math.Abs(value.p.Percent-100*viewer.VerticalOffset/viewer.ScrollableHeight)>.001||
               Math.Abs(value.Item2-100*viewer.ViewportHeight/viewer.ExtentHeight)>.001)
                throw new Exception("Stale UI Automation measurement");
            return value;
        }
        if(viewer.ViewportHeight!=height||viewer.ExtentHeight!=header+count*row)throw new Exception("Layout mismatch");
        int seed=6330+height+header;
        var state=new SessionBehavior(seed,()=>0);
        state.Begin("Read the full document",false);
        if(up){
            viewer.ScrollToEnd();
            viewer.UpdateLayout();
            if(viewer.VerticalOffset!=viewer.ScrollableHeight)throw new Exception("Expected bottom");
        }
        // A private control with a custom wheel increment. WPF applies
        // movement and reports the actual offset and extent through UIA.
        if(step!=0)viewer.AddHandler(Mouse.MouseWheelEvent,new MouseWheelEventHandler((_,e)=>{
            viewer.ScrollToVerticalOffset(viewer.VerticalOffset-step*e.Delta/120);
            e.Handled=true;
        }),true);
        int stale=0;
        var steps=new List<int>();var positions=new List<double>{viewer.VerticalOffset};
        long scheduled=0;
        var clock=Stopwatch.StartNew();
        while(up?viewer.VerticalOffset>0:viewer.VerticalOffset<viewer.ScrollableHeight){
            if(steps.Count>=120)throw new Exception("No progress");
            int sent=0;
            void Wheel(int delta){
                viewer.RaiseEvent(new MouseWheelEventArgs(Mouse.PrimaryDevice,Environment.TickCount,delta*120){RoutedEvent=Mouse.MouseWheelEvent});
                viewer.UpdateLayout();
                sent++;
            }
            if(!robot)scheduled+=state.Hands.BeforeScroll();
#if LEGACY89 || LEGACY45
            var ticks=robot?new[]{new WheelTick(direction*8,0,true)}:state.Hands.Scroll(direction*8);
            Pane? prior=null;
            Func<int,bool,double?,string?>? feedback=null;
            if(!robot){
                var (origin,extent)=await Probe();
                prior=origin;
#if LEGACY45
                var stroke=new Desktop.ReadingStroke(origin with{ViewSize=extent},direction);
                feedback=(n,start,pos)=>pos==null?(stroke.Probe(n,start)?"probe":null):
                    stroke.Inspect(origin with{Percent=pos.Value,ViewSize=extent},n,start);
#endif
            }
            foreach(var tick in ticks){
                scheduled+=tick.Pause;
                if(prior is {} from&&sent!=0&&(feedback==null?tick.Starts:feedback(sent,tick.Starts,null)!=null)){
                    var (seen,extent)=await Probe();
                    if(seen.Bounds!=from.Bounds||seen.Id!=from.Id)throw new Exception("View changed");
                    if((feedback==null?from.StopReason(seen,direction):feedback(sent,tick.Starts,seen.Percent))!=null)break;
                    prior=seen;
                }
                Wheel(tick.Direction);
            }
#else
            var (origin,extent)=await Probe();
            int samples=0;
            async Task<Pane?> Feedback(){
                // One stale report per gesture simulates a delayed provider.
                if(lag&&samples++==0){stale++;return origin;}
                return (await Probe()).pane;
            }
            await Desktop.DeliverWheel(robot?null:state.Hands,direction*8,origin,origin.Bounds.Height/height,
                Feedback,Wheel,ms=>{scheduled+=ms;return Task.CompletedTask;},default);
            if(step>0&&Math.Abs(viewer.VerticalOffset-Math.Clamp(positions[^1]-direction*sent*step,0,viewer.ScrollableHeight))>.01)
                throw new Exception("Unexpected wheel increment");
#endif
            if((viewer.VerticalOffset-positions[^1])*direction>=0||IsWindowVisible(hwnd))throw new Exception("Invalid wheel delivery");
            steps.Add(sent);positions.Add(viewer.VerticalOffset);
        }
        clock.Stop();
        // Top padding reserves the header on the first view. On later
        // views the header conceals the first part of the scrolled content.
        var missing=Enumerable.Range(1,count).Where(n=>!positions.Any(top=>
            (n-1)*row>=top&&n*row+header<=top+height)).ToArray();
        Console.WriteLine(JsonSerializer.Serialize(new{height,header,robot,up,seed,adaptive,count,row,step,lag,stale,steps,positions,
            missing,scheduled,probes,probeMs,elapsed=clock.Elapsed.TotalMilliseconds}));
    }
}
