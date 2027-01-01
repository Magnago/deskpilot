using System.Diagnostics;
using System.Text.Json;
using DeskPilot;
using static Checks;

// Synthetic documents only. The planner never executes a command. The
// simulated clock covers capture and page latency, not model inference.
internal static class NavigationTrial
{
    static readonly string[] codes=["AP-231","ZE-927","DK-581","BC-763","HS-490","RT-658","SL-307","PW-843"];
    static Frame Page(int row,bool blank=false,bool alternate=false){
        using var bmp=new Bitmap(960,600);
        using var g=Graphics.FromImage(bmp);
        using var label=new Font("Segoe UI",18);
        using var bold=new Font("Segoe UI",22,FontStyle.Bold);
        g.Clear(Color.White);
        g.FillRectangle(Brushes.MidnightBlue,0,0,960,94);
        g.DrawString("Laboratory catalogue",bold,Brushes.White,46,20);
        if(!blank){
            for(int i=0;i<4;i++){
                int n=row+i,y=106+i*121;
                using var bg=new SolidBrush(Color.FromArgb(180+13*n%73,240-11*n%69,196+17*n%60));
                g.FillRectangle(bg,42,y,872,105);
                g.FillRectangle(Brushes.DarkSlateBlue,53,y+12,6+15*n,79);
                g.DrawString("Station "+(n+1),label,Brushes.Black,217,y+30);
                g.DrawString(alternate&&i==0?"MW-145":codes[n],bold,Brushes.Black,623,y+27);
                g.DrawLine(Pens.DarkSlateBlue,235,y+80,345+58*n,y+80);
            }
        }
        return Frame.Encode(bmp,1,1,new(0,0,960,600));
    }

    // Preview 22 post-navigation loop reproduced from VisionSession. Only
    // replace the desktop, clock and delay. Default capture cost is 24 virtual ms.
    static async Task<Frame> Previous(bool fragment,bool robot,bool ahead,
        Func<bool,Task<Frame>> read,Func<int,CancellationToken,Task> delay){
        if(!robot&&fragment)await delay(830,default);
        var frame=await read(true);
        bool empty=InputPacing.EmptyViewport(frame);
        if(!empty&&!ahead){
            if(!robot)await delay(165,default);
            var probe=await read(false);
            empty=!Frame.Similar(frame.Jpeg,probe.Jpeg,maxChanged:.025);
        }
        for(int tries=0;tries<12&&empty;tries++){
            await delay(tries==0?220:300,default);
            frame=await read(true);
            empty=InputPacing.EmptyViewport(frame);
        }
        return frame;
    }

    sealed record Case(string Name,Func<long,Frame> At,Frame Final,bool Fragment=false,bool Ahead=false,bool Moving=false);
    static async Task<(Frame view,bool ready,long elapsed)> Replay(Case c,bool robot,bool previous,int captureMs=24,string signal="none"){
        long now=0;
        int reads=0,sleeps=0;
        var shared=new List<Frame>();
        Task<Frame> Read(bool share){
            now+=captureMs;reads++;
            var value=c.At(now) with{};
            if(share)shared.Add(value);
            return Task.FromResult(value);
        }
        Task Delay(int ms,CancellationToken ct){
            ct.ThrowIfCancellationRequested();
            now+=ms;sleeps++;
            return Task.CompletedTask;
        }
        int events=0,listens=0;
        Task<bool> Motion(long since,int horizon,CancellationToken ct){
            ct.ThrowIfCancellationRequested();
            listens++;
            if(signal=="closed")return Task.FromResult(false);
            long until=now+horizon;
            if(signal=="stream"){
                for(long t=(since/33+1)*33;t<=until;t+=33){
                    if(ReferenceEquals(c.At(t),c.At(t-33)))continue;
                    now=Math.Max(now,t);events++;
                    return Task.FromResult(true);
                }
            }
            now=until;
            return Task.FromResult(true);
        }
        var result=previous?new NavigationReadiness.Result(await Previous(c.Fragment,robot,c.Ahead,Read,Delay),true,false,0):
            await NavigationReadiness.ObserveWithMotion(await Read(true),c.Fragment,robot,c.Ahead,Read,()=>{},default,
                signal=="none"?null:Motion,()=>now,Delay);
        bool fits=result.View.Jpeg.AsSpan().SequenceEqual(c.Final.Jpeg);
        bool checkedForSharing=shared.Any(f=>ReferenceEquals(f,result.View));
        bool valid=checkedForSharing&&(c.Moving?!result.Quiet:fits&&result.Quiet);
        Console.WriteLine(JsonSerializer.Serialize(new{c.Name,robot,previous,captureMs,now,reads,sleeps,signal,listens,events,
            result.Quiet,result.Shifted,fits,checkedForSharing,valid}));
        if(!previous){
            Check(checkedForSharing&&reads<=(robot&&c.Fragment?130:66)&&(!robot||sleeps==0),c.Name+" protected read bounds");
            Check(valid,c.Name+" ready or suppressed while moving");
        }
        return (result.View,result.Quiet,now);
    }

    static Case[] Samples(){
        Frame start=Page(0),jump=Page(2),blank=Page(0,true),last=Page(3),repaint=Page(1,false,true);
        return [
            new("static",_=>start,start),
            new("paint",t=>t<140?blank:jump,jump),
            new("forward",t=>t<120?start:jump,jump,true),
            new("back",t=>t<160?last:start,start,true),
            new("delayed",t=>t<715?start:last,last,true),
            new("no-jump",_=>jump,jump,true),
            new("second-paint",t=>t<270?blank:t<335?repaint:last,last),
            new("paired",t=>t<60?start:jump,jump,false,true),
            new("changing",t=>t/24%2==0?jump:start,start,false,true,true),
            new("blank",_=>blank,blank,false,true,true)
        ];
    }

    // A confirmation with one line of text is complete. A bare canvas, or one still changing, is not.
    static async Task ShortPages(){
        Frame Note(string text){
            using var bmp=new Bitmap(960,600);
            using var g=Graphics.FromImage(bmp);
            using var bold=new Font("Segoe UI",20,FontStyle.Bold);
            g.Clear(Color.White);g.FillRectangle(Brushes.LightSteelBlue,0,0,960,80);
            g.DrawString(text,bold,Brushes.Black,40,150);
            return Frame.Encode(bmp,1,1,new(0,0,960,600));
        }
        Frame done=Note("Order received"),bare=Note(""),loading=Note("Loading"),wait=Note("Loading. . .");
        Check(InputPacing.EmptyViewport(done)&&InputPacing.Sparse(done)&&!InputPacing.Sparse(bare),"a short confirmation differs from an empty page");
        async Task<(Frame View,bool Quiet,long Ms)> Load(Func<long,Frame> at,bool ahead=false,bool robot=true){
            long now=0;
            var r=await NavigationReadiness.Observe(at(0),false,robot,ahead,_=>{now+=60;return Task.FromResult(at(now) with{});},()=>{},default,()=>now,(ms,_)=>{now+=ms;return Task.CompletedTask;});
            return (r.View,r.Quiet,now);
        }
        var quick=await Load(_=>done);
        Check(quick.Quiet&&quick.Ms is >=450 and <=800,"a short confirmation is read without a long wait");
        var paced=await Load(_=>done,robot:false);
        Check(paced.Quiet&&paced.Ms is >=450 and <=900&&!(await Load(_=>done,true,false)).Quiet,
            "Human recognises a stable short page without scrolling it");
        var late=await Load(t=>t<900?bare:done);
        Check(late.Quiet&&late.View.Jpeg.AsSpan().SequenceEqual(done.Jpeg)&&late.Ms>=1200,"an empty page is still waited for");
        var busy=await Load(t=>t<1500?t/60%2==0?loading:wait:done);
        Check(busy.View.Jpeg.AsSpan().SequenceEqual(done.Jpeg),"a moving loading sign is not a finished page");
        Check(!(await Load(_=>done,true)).Quiet,"a short page is never scrolled automatically");
    }
static async Task Faults(){
        Frame a=Page(0),b=Page(1),c=Page(3);
        foreach(bool robot in new[]{false,true}){
            foreach(var fault in new[]{"window","pid","geometry","scale","menu","takeover","cancel","repaint"}){
                using var stop=new CancellationTokenSource();
                int reads=0,shared=0;
                bool interrupted=false;
                long now=0;
                Task<Frame> Read(bool share){
                    reads++;now+=26;
                    if(share)shared++;
                    if(fault=="cancel")stop.Cancel();
                    return Task.FromResult(fault switch{
                        "window"=>a with{Handle=9},
                        "pid"=>a with{Pid=7},
                        "geometry"=>a with{Bounds=new(1,1,960,600)},
                        "scale"=>a with{ImageSize=new(480,300)},
                        "menu"=>a with{Host=a.Bounds},
                        "repaint"=>shared==0?b:c,
                        _=>a
                    });
                }
                void Guard(){
                    if(fault=="takeover"&&reads>0)throw new InteractionChangedException("Changed");
                }
                try{
                    var result=await NavigationReadiness.Observe(a,false,robot,true,Read,Guard,stop.Token,
                        ()=>now,(ms,ct)=>{now+=ms;return Task.CompletedTask;});
                    Check(fault=="repaint"&&ReferenceEquals(result.View,c)&&shared==1&&result.Quiet&&reads>=4,
                        "repaint during protected capture requires another observation");
                }catch(StaleCapture)when(fault is "window" or "pid" or "geometry" or "scale" or "menu"){interrupted=true;}
                catch(InteractionChangedException)when(fault=="takeover"){interrupted=true;}
                catch(OperationCanceledException)when(fault=="cancel"&&stop.IsCancellationRequested){interrupted=true;}
                Check(fault=="repaint"||interrupted&&reads==1&&shared==0,"navigation "+fault+" robot="+robot);
            }
        }
    }

    // Terra only receives generated catalogue images. Both arms inspect a
    // fresh view after each answer, even if the first view became outdated.
    internal static async Task<int> Planner(){
        using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(160));
        var cases=Samples();
        int passed=0,attempts=0;
        foreach(var (name,robot,answer) in new[]{("forward",false,2),("delayed",true,3),("paired",false,2),("second-paint",true,3)}){
            var sample=cases.Single(c=>c.Name==name);
            foreach(bool old in attempts%4==0?new[]{true,false}:new[]{false,true}){
                attempts++;
                var (view,ready,elapsed)=await Replay(sample,robot,old);
                if(!ready)throw new Exception("No usable simulated view");
                using var model=new VisualModel(Provider.Terra);
                model.PrepareSession(VisualAction.Instructions,timeout.Token);
                const string goal="Read the visible laboratory catalogue. Return only the code next to the topmost visible station. Check the latest view before answering. Do not operate anything.";
                string? draft=null,final=null;
                bool firstCorrect=false;
                int calls=0;
                double ms=0;
                for(int round=1;round<=4;round++){
                    string packet=JsonSerializer.Serialize(new{goal,round,remainingDecisions=5-round,
                        reviewDraft=draft,observeOnly=true,activeApp="Chrome",screenAllowed=true,
                        image=new[]{960,600},executed=Array.Empty<string>(),lastImageIsCurrent=true});
                    var watch=Stopwatch.StartNew();
                    var raw=await model.Ask(VisualAction.Instructions,packet,view.Jpeg,timeout.Token);
                    watch.Stop();ms+=watch.Elapsed.TotalMilliseconds;calls++;
                    var plan=VisualAction.Parse(raw);
                    if(plan is [{Op:"done",Value:{} text}]){
                        if(round==1)firstCorrect=text.Trim()==codes[answer];
                        if(draft!=null&&draft==text.Trim()&&ReferenceEquals(view,sample.Final)){final=draft;break;}
                        draft=text.Trim();
                    }else if(plan is [{Op:"verified"}]&&draft!=null&&ReferenceEquals(view,sample.Final)){
                        final=draft;break;
                    }else if(plan is not [{Op:"see" or "wait"}])break;
                    // This fixture's last paint occurs while the model is
                    // answering. Never accept a draft based on that old view.
                    view=sample.Final;
                }
                bool ok=final==codes[answer];
                if(ok)passed++;
                Console.WriteLine(JsonSerializer.Serialize(new{name,robot,old,firstCorrect,ok,calls,
                    modelMs=Math.Round(ms,2),simulatedReadyMs=elapsed,tier=model.Tier}));
            }
        }
        Console.WriteLine($"{passed}/{attempts} generated catalogue reviews");
        return passed==attempts?0:1;
    }

    // Local, explicitly supplied Chrome fixture. No planner or OS input.
    internal static async Task<int> Browser(string folder){
        Frame Load(int section){
            using var image=new Bitmap(System.IO.Path.Combine(folder,$"section{section}.png"));
            if(image.Size!=new Size(960,600))throw new Exception("Unexpected viewport");
            return Frame.Encode(image,1,1,new(0,0,960,600));
        }
        Frame top=Load(0),middle=Load(1),bottom=Load(3);
        foreach(var item in new[]{(top,middle,112),(middle,bottom,224),(top,bottom,336)}){
            var distance=ScrollShift.Measure(item.Item1,item.Item2,section:true);
            Console.WriteLine($"Chrome reference {item.Item3} measured {distance?.Shift}");
            Check(distance.HasValue&&Math.Abs(distance.Value.Shift-item.Item3)<=2,"Chrome travel matches anchor positions");
        }
        foreach(var sample in new Case[]{
            new("chrome-down",t=>t<110?top:bottom,bottom,true),
            new("chrome-up",t=>t<190?bottom:middle,middle,true),
            new("chrome-steps",t=>t<110?top:t<200?middle:bottom,bottom,true)}){
            foreach(bool robot in new[]{false,true}){
                await Replay(sample,robot,true);
                await Replay(sample,robot,false);
            }
        }
        return 0;
    }

    internal static async Task<int> Pulses(){
        var samples=Samples();
        foreach(string signal in new[]{"stream","silent","closed"}){
            foreach(int ms in new[]{8,16,24,45,102}){
                foreach(var sample in samples.Where(c=>!c.Moving||ms==24)){
                    foreach(bool robot in new[]{false,true})await Replay(sample,robot,false,ms,signal);
                }
            }
        }
        return 0;
    }

    internal static async Task<int> Range(){
        var samples=Samples();
        foreach(int ms in new[]{8,16,45,102}){
            foreach(var sample in samples.Where(c=>!c.Moving)){
                foreach(bool robot in new[]{false,true}){
                    await Replay(sample,robot,true,ms);
                    await Replay(sample,robot,false,ms);
                }
            }
        }
        return 0;
    }

    internal static async Task<int> Run(){
        await ShortPages();
        await Faults();
        foreach(var sample in Samples()){
            foreach(bool robot in new[]{false,true}){
                await Replay(sample,robot,true);
                await Replay(sample,robot,false);
            }
        }
        return 0;
    }
}
