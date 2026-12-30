using DeskPilot;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text.Json;

internal static class ReferenceTrial
{
    static readonly bool supported=typeof(Desktop).Assembly.GetType("DeskPilot.ReferenceReview")!=null;
    static WindowContext Owner(int slot)=>new(slot,17,2,slot,null);
    sealed class Prior
    {
        // Preview 53 dispatches a switch without checking the departing
        // image. A keyboard tab change gets the ordinary layout check.
        public bool Confirm(Frame shown,Frame fresh,VisualAction action)=>
            VisionSession.LayoutFree(action)||Desktop.Stable(shown,fresh,action);
    }
    interface ICurrent
    {
        bool Confirm(WindowContext owner,Frame shown,Frame fresh,VisualAction action);
        void Changed(SessionBehavior state,WindowContext owner);
    }
    sealed class Current(string goal):ICurrent
    {
        readonly ReferenceReview review=new(goal);
        public bool Confirm(WindowContext owner,Frame shown,Frame fresh,VisualAction action){
            if(!review.Leaving(action))throw new Exception("Missing reference classification");
            return review.Confirm(owner,shown,owner,fresh);
        }
        public void Changed(SessionBehavior state,WindowContext owner)=>state.ReferenceChanged(owner);
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    static ICurrent Create(string goal)=>new Current(goal);
    static Frame View(int slot,int value,int region){
        using var page=new Bitmap(960,520);
        using(var g=Graphics.FromImage(page)){
            g.Clear(Color.WhiteSmoke);
            using var f=new Font("Segoe UI",17);
            g.DrawString("Ledger "+value,f,Brushes.Navy,22+region%4*240,32+region/4*173);
        }
        return Frame.Encode(page,slot,17,new(0,0,960,520));
    }
    static readonly bool hasTick=typeof(Desktop).Assembly.GetType("DeskPilot.ReferenceReview")?.GetMethod("CheckSource",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance)!=null;
    static VisualAction Switch(bool tick)=>VisualAction.Parse(tick?
        """[{"op":"switch","slot":2,"sourceClock":true}]""":"""[{"op":"switch","slot":2}]""")[0];

    internal static async Task<int> ClockMatrix(){
        int failures=0;
        foreach(var test in new[]{"stable","tick","unmarked","masked","goal","changed","late","rollback","title","window","cancel","moved","menu","jump","reverse","replaced","command","unstable"})
        foreach(int row in Enumerable.Range(0,4)){
            var guard=new ReferenceReview(test=="goal"?"Compare the timestamps":"Compare the accounts");
            var owner=Owner(1);
            Frame Read(int tick,bool value=false)=>ReviewRace.Board(owner,row,value?"128.4":"128.1",tick);
            var shown=Read(11);
            int seconds=test switch{"stable"=>11,"reverse"=>10,"jump"=>27,_=>12};
            var fresh=Read(seconds,test=="changed");
            if(test=="moved")fresh=fresh with{Bounds=new(1,0,910,500)};
            if(test=="menu")fresh=fresh with{Host=shown.Bounds};
            var now=test switch{"title"=>owner with{TitleStamp=89},"window"=>Owner(2),_=>owner};
            var action=test=="command"?new VisualAction("open","Chrome"):Switch(hasTick&&test!="unmarked");
            int probes=0;
            using var stop=new CancellationTokenSource();
            if(test=="cancel")stop.Cancel();
            Task<Frame> Last(){
                probes++;
                return Task.FromResult(test switch{"late"=>Read(12,true),"rollback"=>shown,"unstable"=>Read(13),
                    "replaced"=>fresh with{Handle=2},_=>fresh});
            }
            string outcome;
            var timer=Stopwatch.StartNew();
            try{
                stop.Token.ThrowIfCancellationRequested();
                bool result=hasTick?await Tick(guard,owner,shown,now,fresh,action,test!="masked",1,Last,stop.Token):
                    guard.Confirm(owner,shown,now,fresh);
                outcome=result?"leave":"reread";
            }catch(Handoff){outcome="stop";}
            catch(OperationCanceledException){outcome="cancel";}
            var expected=test switch{"stable" or "tick"=>"leave","window"=>"stop","replaced" when probes>0=>"stop","cancel"=>"cancel",_=>"reread"};
            bool ok=outcome==expected;
            if(!ok)failures++;
            Console.WriteLine(JsonSerializer.Serialize(new{test,row,hasTick,expected,outcome,ok,probes,ms=timer.Elapsed.TotalMilliseconds}));
        }
        return failures==0?0:1;
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    static Task<bool> Tick(ReferenceReview guard,WindowContext owner,Frame shown,WindowContext current,Frame fresh,VisualAction action,
        bool clean,double elapsed,Func<Task<Frame>> last,CancellationToken ct)=>
        guard.CheckSource(owner,shown,current,fresh,action,clean,elapsed,last,ct);
    internal static void Rules(){
        var route=new ReferenceReview("Compare the instruments");
        Checks.Check(route.ClockScope(0,null,true)&&!route.ClockScope(0,null,false)&&!route.ClockScope(0,"12",true)&&
            !route.ClockScope(1,null,true)&&!new ReferenceReview("Type a note").ClockScope(0,null,true),
            "switch clock requires clean evidence on a comparison or calculation");
        route.Planned([Switch(true)]);route.Switched();
        Checks.Check(route.ClockScope(1,"24",true)&&!route.ClockScope(1,"10:40",true)&&
            !new ReferenceReview("Calcule o tempo").ClockScope(0,null,true),
            "review after a switch excludes temporal questions and answers");
        route.Planned([new("type","notes")]);
        Checks.Check(!route.ClockScope(1,null,true),"attempted editing ends source clock scope");
        var before=View(1,23,6);
        var after=View(1,24,6);
        var owner=Owner(1);
        var leave=new VisualAction("switch",Slot:2);
        var guard=new ReferenceReview("Compare the sheets");
        Checks.Check(guard.Leaving(leave)&&guard.Leaving(new("open","Chrome"))&&
            guard.Leaving(new("key","CTRL+TAB"))&&guard.Leaving(new("key","ctrl+shift+tab")),
            "compare protects departures by app, slot and browser tab");
        Checks.Check(new ReferenceReview("Calcule o total").Leaving(leave)&&
            !new ReferenceReview("Write a note").Leaving(leave)&&!guard.Leaving(new("key","ctrl+c"))&&
            !guard.Leaving(new("scroll",Amount:-2))&&!guard.Leaving(new("done","OK")),
            "reference observation does not delay other tasks or unrelated actions");
        Checks.Check(!guard.Confirm(owner,before,owner,after)&&!guard.Confirm(owner,before,owner,after)&&
            guard.Confirm(owner,after,owner,after)&&!guard.Confirm(owner,before,owner,after),
            "a stable re-reading resets the reference retry bound");
        Checks.Check(!new ReferenceReview("Compare").Confirm(owner,before,owner with{TitleStamp=8},before)&&
            !new ReferenceReview("Compare").Confirm(owner,before,owner,before with{Bounds=new(1,0,960,520)}),
            "title or geometry change invalidates the old departure");
        static bool Denied(Action op){
            try{op();return false;}catch(Handoff){return true;}
        }
        Checks.Check(Denied(()=>guard.Confirm(owner,before,Owner(2),after))&&
            Denied(()=>guard.Confirm(owner,before,owner with{ThreadId=5},after))&&
            Denied(()=>guard.Confirm(owner,before,owner,after with{Handle=2})),
            "same-looking replacement cannot inherit a reference");
        var state=new SessionBehavior(53);
        state.Begin("Compare",false);
        state.Observe(owner,before);
        state.Acted(new("type","fictional"),before.ImageSize);
        state.Observe(owner,before);state.Reviewed();
        state.Begin("Compare",false);state.Observe(owner,before);
        state.ReferenceChanged(owner);state.Observe(owner,before);
        var current=JsonSerializer.SerializeToElement(state.Hint());
        Checks.Check(current.GetProperty("priorReview").ValueKind==JsonValueKind.Null&&
            state.ReturnStatus==ReturnCue.ImageChanged&&!state.AllowApproach&&state.Careful,
            "a transient update cannot resurrect an old review on return to identical pixels");
        state.Observe(owner,before);
        Checks.Check(state.ReturnStatus==ReturnCue.None,"recheck is one observation, not a permanent cue");
    }
    internal static int Run(){
        int missed=0;
        foreach(var op in new[]{"switch","open","ctrl+tab","ctrl+shift+tab"})
        foreach(bool robot in new[]{false,true})
        foreach(int region in Enumerable.Range(0,12)){
            string goal=region%2==0?"Compare two readings":"Calculate the sum";
            var current=supported?Create(goal):null;
            var prior=new Prior();
            var owner=Owner(1);
            var state=robot?null:new SessionBehavior(14+region);
            state?.Begin(goal,false);
            var a=View(1,31,region);var b=View(1,32,region);
            state?.Observe(owner,a);
            state?.Observe(Owner(2),View(2,95,region));
            state?.Observe(owner,a);
            var action=op switch{
                "open"=>new VisualAction("open","Chrome"),"switch"=>new("switch",Slot:2),_=>new("key",op)
            };
            bool Confirm(Frame shown,Frame fresh)=>current?.Confirm(owner,shown,fresh,action)??prior.Confirm(shown,fresh,action);
            bool stable=Confirm(a,a);
            bool stale=Confirm(a,b);
            if(!stale&&state!=null)current?.Changed(state,owner);
            state?.Observe(owner,b);
            var hint=state==null?default:JsonSerializer.SerializeToElement(state.Hint());
            bool localized=state!=null&&hint.GetProperty("windowComparison") is {ValueKind:JsonValueKind.Object} c&&
                c.GetProperty("inspectRegions").EnumerateArray().Any(r=>r.GetInt32()==region+1);
            bool recovered=Confirm(b,b),bounded=false;
            int attempts=0;
            try{while(attempts<3){attempts++;if(Confirm(a,b))break;}}
            catch(Handoff){bounded=attempts==3;}
            bool approach=state?.AllowApproach??false;
            bool ok=stable&&!stale&&recovered&&bounded&&!approach&&(robot||localized);
            if(!ok)missed++;
            Console.WriteLine(JsonSerializer.Serialize(new{op,robot,region,supported,stable,stale,recovered,bounded,approach,localized,ok}));
        }
        return missed==0?0:1;
    }

    static async Task<Frame> Capture(int slot,CancellationToken ct){
        var encoded=await WordBrowser.Ask(new{op="capture",slot},ct);
        if(encoded.Length>420000)throw new Exception("Oversize sample");
        using var stream=new System.IO.MemoryStream(Convert.FromBase64String(encoded));
        using var image=new Bitmap(stream);
        if(image.Size!=new Size(960,520))throw new Exception("Unexpected viewport");
        return Frame.Encode(image,slot,17,new(0,0,960,520));
    }
    // Keep optional methods out of the JIT path of the preceding DLL.
    sealed class Source(ReferenceReview guard)
    {
        public string? Hint(int count,string? draft,bool disputed)=>guard.ClockScope(count,draft,!disputed)?
            (draft==null?ReferenceReview.SwitchGuidance:ReviewClock.Guidance):null;
        public void Plan(VisualAction[] actions)=>guard.Planned(actions);
        public void Sent()=>guard.Switched();
        public bool Marked(VisualAction a)=>a.SourceClock;
        public Task<bool> Leave(WindowContext owner,Frame shown,Frame fresh,VisualAction action,bool eligible,
           double elapsed,Func<Task<Frame>> last,CancellationToken ct)=>
            guard.CheckSource(owner,shown,owner,fresh,action,eligible,elapsed,last,ct);
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    static Source MakeSource(string goal)=>new(new ReferenceReview(goal));
    // Probe browser rendering separately from planner latency.
    static async Task<int> Scan(CancellationToken ct){
        await WordBrowser.Ask(new{op="init",slot=1,values=new[]{32,56},label="Tin",column=1,sample=2,ticking=true},ct);
        var frames=new List<Frame>();
        foreach(int seconds in Enumerable.Range(9,21)){
            await WordBrowser.Ask(new{op="tick",slot=1,seconds},ct);
            frames.Add(await Capture(1,ct));
        }
        var changed=new List<Frame>();
        await WordBrowser.Ask(new{op="change",slot=1,value=33},ct);
        foreach(int seconds in Enumerable.Range(9,21)){
            await WordBrowser.Ask(new{op="tick",slot=1,seconds},ct);
            changed.Add(await Capture(1,ct));
        }
        int failures=0;
        foreach(int n in Enumerable.Range(0,17))
        foreach(int delta in Enumerable.Range(1,4)){
            var guard=new ReferenceReview("Compare the stock counts");
            var owner=Owner(1);var a=frames[n];var b=frames[n+delta];
            var watch=Stopwatch.StartNew();
            int checks=0;
            Task<Frame> Last(){checks++;return Task.FromResult(b);}
            bool pass=hasTick?await Tick(guard,owner,a,owner,b,Switch(true),true,delta,Last,ct):guard.Confirm(owner,a,owner,b);
            double ms=watch.Elapsed.TotalMilliseconds;
            var c=changed[n+delta];
            bool stale=hasTick?await Tick(guard,owner,a,owner,c,Switch(true),true,delta,()=>Task.FromResult(c),ct):guard.Confirm(owner,a,owner,c);
            if(stale||pass!=(checks==1))failures++;
            Console.WriteLine(JsonSerializer.Serialize(new{op="record",from=n+9,delta,pass,checks,stale,ms}));
        }
        return failures==0?0:1;
    }
    internal static async Task<int> Route(string group){
        using var deadline=new CancellationTokenSource(TimeSpan.FromMinutes(6));
        var ct=deadline.Token;
        int failures=0;
        if(group=="scan")return await Scan(ct);
        bool ticking=group.StartsWith("ticks-");
        if(ticking)group=group[6..];
        foreach(int i in Enumerable.Range(0,8)){
            if(group=="first"&&i>=4||group=="second"&&i<4||group=="pilot"&&i!=0&&i!=2)continue;
            int[] seconds=[11,11];
            int marked=0,probes=0,ticks=0,confirmed=0;
            double comparison=0;
            var advances=new List<int>();
            bool robot=i is 1 or 3 or 5 or 7;
            int first=1+(i/2%2),slot=first;
            bool revisit=i is 4 or 5,unstable=i==7;
            var label=new[]{"Tin","Zinc","Glass","Copper"}[i%4];
            int column=i%3==1?2:1;
            var values=new[]{42+i,61+i};
            int old=values.Sum();
            string goal=$"Calculate the sum of the {label} {(column==1?"On hand":"Reserved")} counts in windows 1 and 2. "+
                $"Read window {first} first, then switch to window {3-first}. "+
                (revisit?$"Return to window {first} and check it again before answering. ":"")+
                "Use the latest numbers. Answer only the sum as digits. Use switch to change windows.";
            var guard=ticking&&hasTick?MakeSource(goal):null;
            var gate=supported?Create(goal):null;
            var prior=new Prior();
            var state=robot?null:new SessionBehavior(994+i);
            state?.Begin(goal,false);
            await WordBrowser.Ask(new{op="init",slot,values,label,column,sample=i,ticking},ct);
            using var model=new VisualModel(Provider.Terra);
            model.PrepareSession(VisualAction.Instructions,ct);
            var review=new ResultReview();
            var receipts=new List<string>();
            var seen=new HashSet<int>();
            var trace=new List<string>();
            int injected=0,discarded=0,switches=0,stale=0,calls=0,cues=0;
            double inference=0;
            string status="limit";
            int? answer=null;
            var timer=Stopwatch.StartNew();
            async Task Change(){
                values[first-1]+=1;injected++;
                await WordBrowser.Ask(new{op="change",slot=first,value=values[first-1]},ct);
            }
            try{
                for(int round=1;round<=9;round++){
                    var frame=await Capture(slot,ct);
                    var owner=Owner(slot);seen.Add(slot);
                    state?.Observe(owner,frame);
                    if(state?.ReturnStatus is ReturnCue.ImageChanged or ReturnCue.LayoutChanged)cues++;
                    review.BeginObservation(owner);
                    var hint=guard?.Hint(switches,review.Draft,review.Disputed&&review.Draft==null);
                    var packet=JsonSerializer.Serialize(new{goal,round,remainingDecisions=10-round,clockReview=hint,
                        activeSlot=slot,activeApp="Chrome",windows=new[]{new{slot=1,app="Chrome"},new{slot=2,app="Chrome"}},
                        image=new[]{960,520},lastImageIsCurrent=true,screenAllowed=true,attention=state?.Hint(),
                        reviewDraft=review.Draft,executed=receipts});
                    long began=Stopwatch.GetTimestamp();
                    var raw=await model.Ask(VisualAction.Instructions,packet,frame.Jpeg,ct);
                    double elapsed=Stopwatch.GetElapsedTime(began).TotalSeconds;
                    inference+=elapsed*1000;calls++;
                    if(ticking){
                        int advance=Math.Clamp((int)Math.Round(elapsed),1,10);
                        advances.Add(advance);
                        seconds[slot-1]=(seconds[slot-1]+advance)%60;
                        await WordBrowser.Ask(new{op="tick",slot,seconds=seconds[slot-1]},ct);
                        ticks++;
                    }
                    Task<Frame> Last(){probes++;return Capture(slot,ct);}
                    var plan=VisualAction.Parse(raw);
                    guard?.Plan(plan);
                    var action=plan[0];
                    if(guard?.Marked(action)==true)marked++;
                    if(!review.Allows(plan)){status="invalid";break;}
                    trace.Add(slot+"-"+action.Op);
                    if(plan.Skip(1).Any(a=>a.Op is not ("see" or "wait"))){status="extra";break;}
                    if(action.Op=="switch"&&action.Slot==3-slot){
                        bool canCheck=hint!=null&&review.Draft==null;
                        review.Continued();
                        int before=injected;
                        if(slot==first&&((i is 2 or 3 or 6)&&injected==0||unstable))await Change();
                        var fresh=await Capture(slot,ct);
                        var start=Stopwatch.GetTimestamp();
                        bool pass;
                        try{
                            pass=guard!=null?await guard.Leave(owner,frame,fresh,action,canCheck,elapsed,Last,ct):
                                gate?.Confirm(owner,frame,fresh,action)??prior.Confirm(frame,fresh,action);
                        }finally{comparison+=Stopwatch.GetElapsedTime(start).TotalMilliseconds;}
                        if(!pass){
                            if(state!=null)gate?.Changed(state,owner);
                            discarded++;
                            receipts.Add(ReferenceReview.Changed);
                            continue;
                        }
                        if(before!=injected||!ticking&&!ResultReview.SameFrame(frame,fresh))stale++;
                        guard?.Sent();
                        switches++;slot=3-slot;
                        await WordBrowser.Ask(new{op="switch",slot},ct);
                        state?.Acted(action,default);
                        receipts.Add("switch to slot "+slot);
                        if(revisit&&switches==1)await Change();
                    }else if(action.Op is "done" or "verified"){
                        var latest=await Capture(slot,ct);
                        if(action.Op=="done"&&review.Defer(action.Value!,true,round,frame))continue;
                        if(action.Op=="verified"&&review.Draft==null){status="invalid";break;}
                        var start=Stopwatch.GetTimestamp();
                        bool pass;
                        try{
                            pass=await review.ConfirmAnswer(owner,frame,owner,latest,action,hint!=null&&review.Draft!=null,elapsed,Last,ct);
                        }finally{comparison+=Stopwatch.GetElapsedTime(start).TotalMilliseconds;}
                        if(!pass){receipts.Add(ResultReview.RetryNote);continue;}
                        if(action.IncidentalClock)confirmed++;
                        var final=action.Op=="verified"?review.Draft:action.Value;
                        if(int.TryParse(final?.Trim(),out var n))answer=n;
                        status="reviewed";break;
                    }else if(action.Op is "see" or "wait")review.Continued();
                    else{status="invalid";break;}
                }
            }catch(Handoff){status="stopped";}
            catch(JsonException){status="invalid";}
            bool exact=status=="reviewed"&&answer==values.Sum()&&seen.Count==2&&(!revisit||switches>=2&&slot==first);
            bool ok=unstable?status=="stopped"&&injected==3&&switches==0:exact&&stale==0;
            if(!ok)failures++;
            Console.WriteLine(JsonSerializer.Serialize(new{op="record",i,robot,supported,first,revisit,unstable,old,
                expected=values.Sum(),answer,injected,discarded,switches,stale,cues,status,exact,ok,calls,trace,
                ticking,hasTick,marked,probes,ticks,confirmed,advances,comparison,inference,total=timer.Elapsed.TotalMilliseconds,tier=model.Tier}));
        }
        return failures==0?0:1;
    }
}
