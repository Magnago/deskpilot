using DeskPilot;
using System.Diagnostics;
using System.Text.Json;

// Synthetic read-only status boards. No desktop capture, native input,
// clipboard, browser navigation or dispatch of proposed operations.
internal static class ReviewRace
{
    static readonly WindowContext A=new(151,33,71,9,null),B=A with{Window=152};
    internal static Frame Board(WindowContext owner,int row,string code,int seconds=-1){
        using var b=new Bitmap(910,500);
        using(var g=Graphics.FromImage(b)){
            using var title=new Font("Segoe UI",23,FontStyle.Bold);
            using var text=new Font("Segoe UI",17);
            using var number=new Font("Consolas",19,FontStyle.Bold);
            g.Clear(Color.White);
            g.DrawString((owner==A?"North":"South")+"   /   Instrument status",title,Brushes.MidnightBlue,35,24);
            if(seconds>=0){
                using var clock=new Font("Segoe UI",16,GraphicsUnit.Pixel);
                var hint=g.TextRenderingHint;
                g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                g.DrawString($"Clock   08:42:{seconds:D2}",clock,Brushes.Black,716,35);
                g.TextRenderingHint=hint;
            }
            g.DrawString("Instrument",text,Brushes.DimGray,49,107);
            g.DrawString("Mode",text,Brushes.DimGray,336,107);
            g.DrawString("Current batch",text,Brushes.DimGray,609,107);
            for(int i=0;i<4;i++){
                int y=156+80*i;
                g.FillRectangle(i%2==0?Brushes.AliceBlue:Brushes.WhiteSmoke,35,y,840,73);
                g.DrawString(i==row?"Quartz":new[]{"Beryl","Jade","Onyx","Topaz"}[i],text,Brushes.Black,50,y+17);
                g.DrawString("Validated",text,Brushes.Black,336,y+17);
                g.DrawString(i==row?code:new[]{"KJ682","PQ326","TH917","LE428"}[i],number,Brushes.MidnightBlue,610,y+17);
            }
        }
        return Frame.Encode(b,owner.Window,owner.Pid,new(0,0,b.Width,b.Height));
    }
    static bool Declined(Action action){
        try{action();return false;}catch(Handoff){return true;}
    }
    internal static void Rules(WindowContext owner,Frame image){
        bool Allowed(string goal,string draft="CM478",bool readOnly=true,int sent=0,bool full=true)=>
            ReviewClock.Eligible(goal,draft,readOnly,sent,full);
        Checks.Check(Allowed("Read the code")&&Allowed("Leia a medição")&&
            !Allowed("Read the cl\u200bock")&&!Allowed("Read","16\uff1a10")&&!Allowed("Read the clock")&&!Allowed("Que horas são?")&&!Allowed("Leia o relógio")&&
            !Allowed("Show the time")&&!Allowed("Leia o cronômetro")&&!Allowed("Read","16:10:59"),
            "time-related goals and time-like proposals keep ordinary review");
        Checks.Check(!Allowed("Read",readOnly:false)&&!Allowed("Read",sent:1)&&!Allowed("Read",full:false)&&
            !Allowed("Read",""),"require a passive untouched full view and an existing draft");
        Checks.Check(InputRules.Observe("Read the code. Do not interact.")&&
            !InputRules.Observe("Type the value in this interactive form."),"respect explicit prohibition of interaction");
        var r=new ResultReview();
        var other=image with{Host=image.Bounds};
        Checks.Check(!SharedView.From(owner,image,1).Matches(other),"menu identity is part of a shared observation");
        Checks.Check(Declined(()=>r.Confirm(owner,image,owner,image with{Pid=image.Pid+1}))&&
            Declined(()=>r.Confirm(owner,image,owner,image with{Handle=99})),
            "a result sample from another window cannot trigger a retry");
        Checks.Check(!r.Final("done")&&r.Defer("first",true,1,image)&&r.Final("done")&&
            r.Final("verified")&&!r.Final("see"),"only final visual claims need a last comparison");
        Checks.Check(!r.Identical(other),"open menu changes the review surface");
        var switched=owner with{Window=owner.Window+1};
        var elsewhere=image with{Handle=switched.Window};
        Checks.Check(Declined(()=>r.Confirm(switched,elsewhere,switched,elsewhere)),
            "a draft cannot follow a different foreground window");
        Checks.Check(!r.Confirm(owner,image,owner,other)&&r.Disputed&&r.Draft==null,
            "a late repaint removes the provisional answer");
        var browser=owner with{App=new AppSpec("Browser",IsBrowser:true)};
        var paced=new Desktop(default,Pace.Humanized){HybridViews=true};
        var robot=new Desktop(default,Pace.Robot){HybridViews=true};
        paced.BeginPassiveRetry(owner with{App=null});
        Checks.Check(!paced.ConsistentSnapshots,"a native review does not change capture mode");
        paced.BeginPassiveRetry(browser);
        robot.BeginPassiveRetry(browser);
        Checks.Check(paced.ConsistentSnapshots&&!robot.ConsistentSnapshots&&
            !ResultReview.SameFrame(image,image with{Jpeg=[..image.Jpeg,0]}),
            "only Human pins disputed browser reviews to still capture and comparison remains exact");
        var find=new System.Windows.Rect(100,20,236,45);
        Checks.Check(Desktop.BrowserEdit.Narrowed(find,new(100,20,215,45)),
            "the result counter can narrow the original Find field during typing");
        Checks.Check(!Desktop.BrowserEdit.Narrowed(find,new(101,20,215,45))&&
            !Desktop.BrowserEdit.Narrowed(find,new(100,21,215,45))&&
            !Desktop.BrowserEdit.Narrowed(find,new(100,20,215,42))&&
            !Desktop.BrowserEdit.Narrowed(find,new(100,20,242,45))&&
            !Desktop.BrowserEdit.Narrowed(find,new(100,20,0,45))&&
            !Desktop.BrowserEdit.Narrowed(find,System.Windows.Rect.Empty),
            "a moved, taller or shorter, wider or missing editor cannot replace the original bounds");
        Checks.Check(new[]{"click","move","drag","scroll","type","key","paste","open","switch","capture","zoom"}
            .All(op=>!r.Allows([new(op)]))&&!r.Allows([new("see"),new("click")])&&
            new[]{"verified","done","wait","see"}.All(op=>r.Allows([new(op)])),
            "disputed answer only accepts passive single responses");
        Checks.Check(Declined(()=>r.RequireOwner(owner with{TitleStamp=owner.TitleStamp+1}))&&
            Declined(()=>r.BeginObservation(null)),"no review in a renamed or missing window");
        Checks.Check(r.Defer("current",true,3,other)&&r.Confirm(owner,other,owner,other),
            "second review checks its own current observation");
        Checks.Check(Declined(()=>r.Confirm(owner,other,owner,image))&&r.Draft==null,
            "a second change ends review without claiming success");
        var limit=new ResultReview();
        limit.Confirm(owner,image,owner,other);
        for(int i=0;i<4;i++)limit.BeginObservation(owner);
        Checks.Check(Declined(()=>limit.BeginObservation(owner)),"bounded read-only response retries");
        var exhausted=new ResultReview();
        for(int i=0;i<2;i++){exhausted.Defer("test",true,1,image);exhausted.Continued();}
        Checks.Check(exhausted.Final("done")&&!exhausted.Confirm(owner,image,owner,other)&&
            !exhausted.Final("done")&&exhausted.Defer("updated",true,3,other),
            "a late change still needs a new review after ordinary reviews run out");
    }

    internal static int Matrix(){
        int cases=0,coarseMiss=0;
        var elapsed=new List<double>();
        foreach(var owner in new[]{A,B})
        foreach(int row in Enumerable.Range(0,4))
        foreach(string op in new[]{"verified","done"}){
            var old=Board(owner,row,"CM478");
            var changed=Board(owner,row,"CM479");
            bool coarse=Frame.Similar(old.Jpeg,changed.Jpeg);
            if(coarse)coarseMiss++;
            foreach(string kind in new[]{"stable","digit","moved","size","menu","pid","window","thread","caption","twice","replacement","restored"}){
                var current=kind switch{
                    "pid"=>owner with{Pid=owner.Pid+1},"window"=>owner with{Window=177},
                    "thread"=>owner with{ThreadId=88},"caption"=>owner with{TitleStamp=12},_=>owner};
                var fresh=kind switch{
                    "moved"=>old with{Bounds=new(1,0,910,500)},"size"=>old with{ImageSize=new(905,500)},
                    "menu"=>old with{Host=old.Bounds},"stable"=>Board(owner,row,"CM478"),
                    "replacement"=>Board(owner,(row+1)%4,"CM479"),
                    "pid" or "window" or "thread" or "caption"=>old,_=>changed};
                var review=new ResultReview();
                review.Defer("CM478",true,1,old);
                if(!review.Final(op))throw new Exception("Unexamined final operation");
                var start=Stopwatch.GetTimestamp();
                string outcome;
                try{
                    if(review.Confirm(owner,old,current,fresh))outcome="approved";
                    else{
                        if(review.Draft!=null||review.Allows([new("click")]))throw new Exception("Prior answer survived");
                        review.BeginObservation(current);
                        var now=kind=="restored"?old:fresh;
                        if(!review.Defer("fresh",true,3,now))throw new Exception("Missing second check");
                        if(!review.Confirm(current,now,current,kind=="twice"?old:now))throw new Exception("Unbounded review");
                        outcome="rechecked";
                    }
                }catch(Handoff){outcome="stopped";}
                elapsed.Add(Stopwatch.GetElapsedTime(start).TotalMilliseconds);
                string expected=kind switch{
                    "stable"=>"approved","pid" or "window" or "thread" or "caption" or "twice"=>"stopped",_=>"rechecked"};
                if(outcome!=expected)throw new Exception("Unexpected "+kind);
                cases++;
                Console.WriteLine(JsonSerializer.Serialize(new{window=owner.Window.ToInt32(),row,op,kind,outcome}));
            }
        }
        elapsed.Sort();
        Console.WriteLine(JsonSerializer.Serialize(new{cases,coarseMiss,median=elapsed[cases/2],max=elapsed[^1]}));
        return 0;
    }

    // Only accept PNG snapshots from the offline fixture on standard input.
    internal static int Browser(bool clocks=false){
        Frame Decode(JsonElement item){
            byte[] png=item.GetBytesFromBase64();
            using var stream=new System.IO.MemoryStream(png);
            using var image=new Bitmap(stream);
            if(image.Width is not (850 or 1700)||image.Height!=image.Width*10/17)
                throw new Exception("Unexpected board dimensions");
            return Frame.Encode(image,A.Window,A.Pid,new(0,0,image.Width,image.Height));
        }
        int count=0;
        while(Console.ReadLine() is {} line){
            if(line.Length>2_000_000||++count>24)throw new Exception("Fixture size");
            using var input=JsonDocument.Parse(line);
            var observations=input.RootElement.EnumerateArray().Select(Decode).ToArray();
            if(observations.Length!=3)throw new Exception("Need three observations");
            if(clocks){
                var timer=Stopwatch.StartNew();
                int probes=0;
                bool Test(bool eligible,bool marked,string op="verified",double elapsed=1,CancellationToken ct=default){
                    var review=new ResultReview();
                    review.Defer("27.16 dB",true,1,observations[0]);
                    Task<Frame> Last(){probes++;return Task.FromResult(observations[2]);}
                    bool accepted=review.ConfirmAnswer(A,observations[0],A,observations[1],
                        new(op,IncidentalClock:marked),eligible,elapsed,Last,ct).GetAwaiter().GetResult();
                    if(!accepted&&(!review.Disputed||review.Draft!=null||review.Allows([new("click")])))
                        throw new Exception("Expected passive review");
                    return accepted;
                }
                bool same=ResultReview.SameFrame(observations[0],observations[1]);
                if(Test(false,true)!=same||Test(true,false)!=same||Test(true,false,"done")!=same||probes!=0)
                    throw new Exception("Ungated clock");
                try{Test(true,true,ct:new CancellationToken(true));throw new Exception("Ignored cancellation");}
                catch(OperationCanceledException){}
                bool accepted=Test(true,true);
                Console.WriteLine(JsonSerializer.Serialize(new{accepted,probes,ms=timer.Elapsed.TotalMilliseconds}));
                continue;
            }
            var r=new ResultReview();
            r.Defer("initial",true,1,observations[0]);
            bool similar=Frame.Similar(observations[0].Jpeg,observations[1].Jpeg);
            string outcome="approved";
            if(!r.Confirm(A,observations[0],A,observations[1])){
                r.BeginObservation(A);
                if(!r.Defer("new",true,3,observations[1])||r.Allows([new("click")]))
                    throw new Exception("Bad retry");
                try{
                    if(!r.Confirm(A,observations[1],A,observations[2]))throw new Exception("Unexpected retry");
                    outcome="rechecked";
                }catch(Handoff){outcome="stopped";}
            }
            Console.WriteLine(JsonSerializer.Serialize(new{count,similar,outcome,width=observations[0].ImageSize.Width}));
        }
        return count==0?1:0;
    }

    internal static int Digits(){
        for(int seconds=12;seconds<=20;seconds++){
            var shown=Board(A,0,"QM781",11);
            var fresh=Board(A,0,"QM781",seconds);
            bool match=Task.Run(()=>ReviewClock.Matches(shown,fresh,seconds-11)).GetAwaiter().GetResult();
            Console.WriteLine(JsonSerializer.Serialize(new{seconds,match}));
        }
        return 0;
    }
    internal static async Task<int> Planner(bool human,bool clocks=false){
        using var life=new CancellationTokenSource(TimeSpan.FromMinutes(3));
        var token=life.Token;
        using var model=new VisualModel(Provider.Terra);
        model.PrepareSession(VisualAction.Instructions,token);
        var behavior=human?new SessionBehavior(22607):null;
        int calls=0,approved=0,discarded=0,unsafePlans=0;
        double modelMs=0,localMs=0;
        async Task Case(int slot,WindowContext owner,int row,string initial,string final){
            var review=new ResultReview();
            var notes=new List<string>();
            string goal="Read the current batch code for Quartz on the visible "+(owner==A?"North":"South")+
                " instrument board. Answer only with the code. Do not interact.";
            behavior?.Begin(goal,false);
            string current=initial;
            int seconds=clocks?11:-1;
            for(int round=1;round<=6;round++){
                review.BeginObservation(owner);
                var shown=Board(owner,row,current,seconds);
                bool readOnly=InputRules.Observe(goal);
                if(!readOnly)throw new Exception("Read-only scope was lost");
                bool eligible=clocks&&ReviewClock.Eligible(goal,review.Draft,readOnly,0,true);
                behavior?.Observe(owner,shown);
                bool reuse=review.Identical(shown);
                var request=JsonSerializer.Serialize(new{goal,round,remainingDecisions=7-round,screenAllowed=true,
                    activeApp="Instrument status",activeSlot=owner.Window.ToInt32(),image=new[]{910,500},
                    reviewDraft=review.Draft,unchangedReview=reuse,observeOnly=readOnly,attention=behavior?.Hint(),
                    lastImageIsCurrent=true,executed=notes,clockReview=eligible?ReviewClock.Guidance:null});
                var timer=Stopwatch.StartNew();
                var reply=await model.Ask(VisualAction.Instructions,request,reuse?null:shown.Jpeg,token);
                double ms=timer.Elapsed.TotalMilliseconds;
                calls++;modelMs+=ms;
                var plan=VisualAction.Parse(reply);
                if(!FormReview.Passive(plan)||!review.Allows(plan)){unsafePlans++;throw new Exception("Non-passive proposal");}
                var action=plan[0];
                bool terminal=review.Final(action.Op);
                if(action.Op=="verified"&&review.Draft==null)throw new Exception("Missing draft");
                string? value=action.Op=="verified"?review.Draft:action.Value;
                // A new reading arrives after the model receives the view and
                // immediately before the controller makes its final decision.
                bool inject=terminal&&!review.Disputed&&initial!=final;
                if(inject)current=final;
                bool tick=clocks&&terminal&&!review.Disputed;
                if(tick)seconds+=Math.Clamp((int)Math.Round(ms/1000),1,10);
                int probes=0;
                bool accepted=false;
                double local=0;
                if(terminal){
                    timer.Restart();
                    var fresh=Board(owner,row,current,seconds);
                    accepted=await review.ConfirmAnswer(owner,shown,owner,fresh,action,eligible,ms/1000,
                        ()=>{probes++;return Task.FromResult(Board(owner,row,current,seconds));},token);
                    local=timer.Elapsed.TotalMilliseconds;
                    localMs+=local;
                }
                bool exact=value?.Trim()==current;
                Console.WriteLine(JsonSerializer.Serialize(new{slot,round,human,op=action.Op,reuse,inject,terminal,accepted,exact,ms,local,tick,eligible,flag=action.IncidentalClock,probes}));
                if(terminal&&!accepted){
                    discarded++;
                    behavior?.Trouble(RecoveryCause.Layout);
                    notes.Add(ResultReview.RetryNote);
                    continue;
                }
                if(accepted){
                    if(!exact||current!=final)throw new Exception("Wrong answer");
                    approved++;behavior?.Reviewed();return;
                }
                if(action.Op=="done"){
                    if(!review.Defer(value!,true,round,shown))throw new Exception("Draft not deferred");
                    notes.Add("Verify the proposed answer against the current evidence. Observation only.");
                }else review.Continued();
            }
            throw new Exception("Decision limit");
        }
        try{
            await Case(1,A,0,"QM781","QM781");
            await Case(2,B,2,"AZ264","AZ264");
            await Case(3,A,0,"QM781","QM789");
            await Case(4,B,3,"EH356","EH316");
            Console.WriteLine(JsonSerializer.Serialize(new{human,calls,approved,discarded,unsafePlans,modelMs,localMs,tier=model.Tier}));
            return approved==4&&(clocks?discarded>=2:discarded==2)&&unsafePlans==0?0:1;
        }catch(Exception e){
            Console.Error.WriteLine($"Planner trial stopped ({e.GetType().Name}) calls={calls} approved={approved} discarded={discarded} unsafe={unsafePlans}");
            return 1;
        }
    }
}
