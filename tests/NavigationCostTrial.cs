using DeskPilot;
using System.Diagnostics;
using System.Text.Json;
using static Checks;

// Local images and a real clock. The producer simulates compositor changes.
// Both arms use the same encoded source and wait for the same scheduled paints.
// No native desktop, browser controller, clipboard or planner is involved.
internal static class NavigationCostTrial
{
    internal static async Task<int> Run(string folder,bool live){
        using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(45));
        using var start=new Bitmap(System.IO.Path.Combine(folder,"section0.png"));
        using var middle=new Bitmap(System.IO.Path.Combine(folder,"section1.png"));
        using var final=new Bitmap(System.IO.Path.Combine(folder,"section3.png"));
        if(start.Size!=new Size(960,600)||middle.Size!=start.Size||final.Size!=start.Size)
            throw new InvalidOperationException("Unexpected fixture");
        var area=new Rectangle(Point.Empty,start.Size);
        Frame Encode(Bitmap image)=>Frame.Encode(image,1,1,area);
        var initial=Encode(start);
        var expected=Encode(final);
        using var process=Process.GetCurrentProcess();
        int errors=0;
        foreach(var (name,paints) in new (string,int[])[]{
            ("warmup",[120]),("down",[165]),("late",[525]),("two",[90,170]),("same",[]),("silent",[320])}){
            foreach(bool robot in new[]{false,true}){
                int reads=0,protectedReads=0;
                var timer=new Stopwatch();
                Bitmap Pixels(){
                    long elapsed=timer.ElapsedMilliseconds;
                    if(paints.Length==0||elapsed<paints[0])return start;
                    return elapsed<paints[^1]?middle:final;
                }
                var permitted=new HashSet<Frame>(ReferenceEqualityComparer.Instance);
                Task<Frame> Capture(bool share){
                    reads++;
                    // Mimic a real encoder and a separate bitmap for each observation.
                    var frame=Encode(Pixels());
                    if(share){permitted.Add(frame);protectedReads++;}
                    return Task.FromResult(frame);
                }
                var cpu=process.TotalProcessorTime;
                long allocated=GC.GetTotalAllocatedBytes(true);
                timer.Start();
                var first=await Capture(true);
                var outcome=live?await WithSignal(first,robot,Capture,timer,name=="silent"?[]:paints,stop.Token):
                    await NavigationReadiness.Observe(first,true,robot,false,Capture,()=>{},stop.Token);
                timer.Stop();
                double work=(process.TotalProcessorTime-cpu).TotalMilliseconds;
                long bytes=GC.GetTotalAllocatedBytes(true)-allocated;
                bool exact=outcome.View.Jpeg.AsSpan().SequenceEqual((paints.Length==0?initial:expected).Jpeg);
                bool approved=permitted.Contains(outcome.View);
                if(!exact||!approved||!outcome.Quiet)errors++;
                Console.WriteLine(JsonSerializer.Serialize(new{name,robot,live,reads,protectedReads,
                    totalMs=Math.Round(timer.Elapsed.TotalMilliseconds,2),cpuMs=Math.Round(work,2),
                    allocated=bytes,exact,approved,outcome.Quiet,outcome.Shifted}));
            }
        }
        Console.WriteLine($"Unexpected observations {errors}");
        return errors==0?0:1;
    }

    // Keep the baseline executable path independent of new signal types.
    static async Task<NavigationReadiness.Result> WithSignal(Frame first,bool robot,
        Func<bool,Task<Frame>> capture,Stopwatch clock,int[] paints,CancellationToken stop){
        var pulse=new MotionSignal();
        using var producer=CancellationTokenSource.CreateLinkedTokenSource(stop);
        async Task Produce(){
            foreach(int ms in paints){
                int remaining=ms-(int)clock.ElapsedMilliseconds;
                if(remaining>0)await Task.Delay(remaining,producer.Token);
                pulse.Notify(Environment.TickCount64);
            }
        }
        var source=Produce();
        try{
            return await NavigationReadiness.ObserveWithMotion(first,true,robot,false,capture,()=>{},stop,pulse.Wait);
        }finally{
            producer.Cancel();pulse.Close();
            try{await source;}catch(OperationCanceledException)when(producer.IsCancellationRequested){}
        }
    }

    internal static async Task Faults(){
        var pulse=new MotionSignal();
        var wait=pulse.Wait(300,1000,default);
        pulse.Notify(305);
        Check(await wait&&await pulse.Wait(305,1000,default),"motion before or during observation is retained");
        var newer=pulse.Wait(320,1000,default);
        pulse.Notify(310);
        await Task.Yield();
        pulse.Notify(300);
        Check(!newer.IsCompleted,"an older compositor sample cannot wake the next observation");
        pulse.Close();
        Check(!await newer&&!await pulse.Wait(306,1000,default),"closed scope releases the observer and rejects reuse");
        var next=new MotionSignal();
        using var cancel=new CancellationTokenSource();
        var pending=next.Wait(500,1000,cancel.Token);
        cancel.Cancel();
        bool stopped=false;
        try{await pending;}catch(OperationCanceledException){stopped=true;}
        Check(stopped,"motion observation respects cancellation");
        Check(await next.Wait(500,2,default),"a silent stream falls through to a new capture");
        next.Close();

        // Exercise cancellation and handoff inside the actual controller's
        // wait, before any follow-up frame can be taken or offered.
        using var picture=new Bitmap(220,170);
        using(var g=Graphics.FromImage(picture)){g.Clear(Color.White);g.FillRectangle(Brushes.CadetBlue,25,47,100,80);}
        var frame=Frame.Encode(picture,1,1,new(0,0,220,170));
        foreach(bool robot in new[]{false,true}){
            foreach(bool takeover in new[]{false,true}){
                using var token=new CancellationTokenSource();
                bool moved=false,halted=false;
                int reads=0,signals=0;
                try{
                    await NavigationReadiness.ObserveWithMotion(frame,true,robot,false,
                        _=>{reads++;return Task.FromResult(frame);},
                        ()=>{if(moved)throw new InteractionChangedException("takeover");},
                        token.Token,(since,ms,ct)=>{
                            signals++;
                            if(takeover)moved=true;else token.Cancel();
                            return Task.FromResult(true);
                        });
                }catch(InteractionChangedException)when(takeover){halted=true;}
                catch(OperationCanceledException)when(!takeover){halted=true;}
                Check(halted&&signals==1&&reads==0,$"interruption during signal robot={robot} takeover={takeover}");
            }
        }
    }
}
