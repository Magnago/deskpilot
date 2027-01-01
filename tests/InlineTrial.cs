using System.Diagnostics;
using System.Text.Json;
using System.Windows.Automation;
using DeskPilot;
using Range=DeskPilot.Desktop.WordRange;
using Status=DeskPilot.Desktop.EntryStatus;

internal static class InlineTrial
{
    static Desktop.Field Editor(string id,bool rich=false)=>
        new Desktop.Field(true,false,true,false,1,new(0,0,640,42),id,false,PlainEdit:!rich){WritableDocument=rich};

    internal static void Rules(){
        var bounds=new System.Drawing.Rectangle(0,0,200,80);
        var changes=new System.Drawing.Rectangle(10,10,24,40);
        var caret=new System.Drawing.Rectangle(19,15,2,24);
        Checks.Check(ResultReview.CaretShape(changes,caret,bounds),"bounded caret can request another view");
        Checks.Check(!ResultReview.CaretShape(changes,caret with{Width=10},bounds)&&
            !ResultReview.CaretShape(changes,caret,bounds with{X=100})&&
            !ResultReview.CaretShape(changes with{Width=85},caret,bounds),"reject text and changes outside the field");
        const string marker="\ufffc";
        Checks.Check(Desktop.EmptyBrowserMarker("",marker,"","Chrome"),"empty Chromium object marker");
        foreach(var (actual,projection,selection,framework) in new[]{
            (" ",marker,"","Chrome"),("x",marker,"","Chrome"),("",marker+"x","","Chrome"),
            ("",marker,marker,"Chrome"),("",marker,"","Win32"),("",marker+marker,"","Chrome")})
            Checks.Check(!Desktop.EmptyBrowserMarker(actual,projection,selection,framework),"reject ambiguous marker");
        Checks.Check(Desktop.EmptyBrowserHint("","Search","","Chrome","Search","")&&Desktop.EmptyBrowserHint("","Find","","Chrome","Box","Find"),"declared hint in an empty field");
        Checks.Check(Desktop.EmptyBrowserHint("","F","","Chrome","Find",null),"clipped hint in an empty field");
        foreach(var (actual,projection,selection,framework) in new[]{
            ("x","Search","","Chrome"),(" ","Search","","Chrome"),("","Search x","","Chrome"),("","","","Chrome"),
            ("","Search","Search","Chrome"),("","Search","","Win32")})
            Checks.Check(!Desktop.EmptyBrowserHint(actual,projection,selection,framework,"Search",""),"reject content that is not the declared hint");
        var gate=new EntryScope.ReceiptGuard();
        Checks.Check(gate.BeforeAnswer(false,false)!=null,"prompt for an omitted type only before dispatch");
        foreach(var pair in new[]{(gate,false),(new EntryScope.ReceiptGuard(),true)}){
            bool withheld=false;
            try{pair.Item1.BeforeAnswer(false,pair.Item2);}catch(Handoff){withheld=true;}
            Checks.Check(withheld,"no premature confirmation or repeated suggestion after an attempt");
        }
        Checks.Check(gate.BeforeAnswer(true,true)==null,"completed typing still requires ordinary screen review");
        var field=Editor("field");
        const string value="ring";
        Desktop.InlineInsertion Guard()=>Desktop.InlineInsertion.Plan(field,value,false,false)!;
        var sample=new Range("lab ",""," | intact");
        var owner=new WindowContext(1,1,1,1,null);
        var other=owner with{Window=2};
        using var bmp=new Bitmap(640,400);
        var frame=Frame.Encode(bmp,1,1,new(0,0,640,400));
        SessionBehavior Return(bool interrupted){
            var state=new SessionBehavior(475);
            state.Begin("Edit the label",false);
            state.Observe(owner,frame);
            if(interrupted)state.InterruptedWrite(owner);
            else state.Acted(new("key","backspace"),frame.ImageSize);
            state.Begin("Read another window",false);
            state.Observe(other,frame with{Handle=2});
            state.Begin("Type a supplied line after checking the field",false);
            state.Observe(owner,frame);
            state.Observe(owner,frame);
            return state;
        }
        var back=Return(false);
        var blocked=Return(true);
        var space=new KeyStroke(32,57,false,[]);
        const string words="in the valley";
        Desktop.InlineInsertion AtSpace(string phrase,int at){
            var item=Desktop.InlineInsertion.Plan(field,phrase,false,false)!;
            item.Check("field",sample,null,0);
            item.Check("field",sample with{Left=sample.Left+phrase[..at]},phrase,at);
            return item;
        }
        var sentence=AtSpace(words,2);
        Check(back.Hands.InsertionTiming(sentence,words,2,space,null) is {Gap:>=60,Hold:>0}&&
            back.Careful&&!back.AllowApproach,"single space after verified word preserves attention");
        Check(blocked.Hands.InsertionTiming(sentence,words,2,space,null)==null&&
            back.Hands.InsertionTiming(sentence,words,2,space,null,true)==null&&
            back.Hands.InsertionTiming(sentence,words,2,space with{Held=[16]},null)==null&&
            back.Hands.InsertionTiming(sentence,words,2,space with{Scan=1},null)==null,
            "no boundary timing for unresolved activity, overlapping, modified or unknown key");
        Check(back.Hands.InsertionTiming(sentence,words,6,space,null)==null&&
            back.Hands.InsertionTiming(sentence,"in the lane",2,space,null)==null,
            "word preparation requires the same command and confirmed offset");
        sentence.Check("other",sample,words,2);
        Check(back.Hands.InsertionTiming(sentence,words,2,space,null)==null,"lost prefix stops preparation");
        foreach(string phrase in new[]{"in  case","in Case","in case.","in #3","in case ","in ","in 42"})
            Check(back.Hands.InsertionTiming(AtSpace(phrase,2),phrase,2,space,null)==null,"plain joined words only");
        Check(back.Hands.InsertionTiming(AtSpace("a dog",1),"a dog",1,space,null)==null,"no early preparation");
        const string run="toal";
        var exact=Desktop.InlineInsertion.Plan(field,run,false,false)!;
        var a=new KeyStroke(65,30,false,Array.Empty<ushort>());
        var l=new KeyStroke(76,38,false,Array.Empty<ushort>());
        SessionBehavior BusyReturn(bool missing=false,string task="Type supplied text"){
            var s=new SessionBehavior(102,()=>0L);
            for(int j=0;j<8;j++){
                s.Begin("Edit this item",false);
                s.Observe(owner,frame);
                s.Acted(new("type",new string('a',82)),frame.ImageSize);
                if(missing&&j==7)s.InterruptedWrite(owner);
                s.Begin("Read a table",false);
                s.Observe(other,frame with{Handle=2});
            }
            s.Begin(task,false);s.Observe(owner,frame);
            return s;
        }
        const string line="map the pal";
        var busy=BusyReturn();
        var lineSpace=AtSpace(line,3);
        Check(busy.Load==6&&busy.Hands.InsertionTiming(lineSpace,line,3,space,null)==null,
            "no busy grouping while reorienting");
        busy.Observe(owner,frame);
        Check(busy.Careful&&!busy.AllowApproach&&!busy.CanCoordinateInsertion&&
            busy.Hands.InsertionTiming(lineSpace,line,3,space,null) is {Gap:>=60,Hold:>0},
            "stable busy return retains word grouping without relaxing input policy");
        var busyPart=AtSpace(line,9);
        Check(busy.Hands.InsertionTiming(busyPart,line,9,a,l)!=null&&
            busy.Hands.InsertionTiming(busyPart,line,9,a,l,true)==null&&
            KeyCoordination.PlanForField(busy.Hands,line,9,a,l,88,75,_=>null,false,false,busyPart)==null,
            "busy return can time letters but maximum workload prevents overlap");
        Check(busy.Hands.InsertionTiming(AtSpace(words,2),words,2,space,null)==null&&
            busy.Hands.InsertionTiming(AtSpace(line+"!",3),line+"!",3,space,null)==null&&
            busy.Hands.InsertionTiming(lineSpace,"map the box",3,space,null)==null,
            "busy cadence needs a longer confirmed prefix and the original plain command");
        foreach(var cautious in new[]{BusyReturn(true),BusyReturn(false,"Type exactly the supplied text"),
            BusyReturn(false,"Write a report"),BusyReturn(false,"Read the new table")}){
            cautious.Observe(owner,frame);
            Check(cautious.Hands.InsertionTiming(lineSpace,line,3,space,null)==null&&
                cautious.Hands.InsertionTiming(busyPart,line,9,a,l)==null,"uncertain, precise or unrelated busy task");
        }
        busy.InterruptedWrite(owner);
        Check(!busy.CanTimeBusyReturn&&busy.Hands.InsertionTiming(lineSpace,line,3,space,null)==null,
            "uncertain delivery stops busy timing");
        bool Pair(SessionBehavior state,KeyStroke second,int at=2,int gap=89)=>
            KeyCoordination.PlanForField(state.Hands,run,at,a,second,gap,70,_=>null,false,false,exact)?.Count==2;
        exact.Check("field",sample,null,0);
        Check(!Pair(back,l)&&back.Hands.InsertionTiming(exact,run,2,a,l)==null,
            "no cadence or overlap from initial observation");
        bool blockedEarly=false;
        try{exact.Finish(owner,1);}catch(Handoff){blockedEarly=true;}
        Check(blockedEarly,"no proof for unfinished insertion");
        exact.Check("field",sample with{Left="lab t"},run,1);
        Check(!Pair(back,l,1),"one character is insufficient");
        Check(exact.Check("field",sample with{Left="lab to"},run,2)==Status.Present&&
            back.Careful&&!back.AllowApproach&&Pair(back,l)&&back.Careful&&!back.AllowApproach,
            "verified pair can overlap without clearing cautious planner state");
        Check(!Pair(blocked,l)&&blocked.Hands.InsertionTiming(exact,run,2,a,l)==null,
            "no cadence or overlap on unconfirmed activity in an earlier request");
        Check(back.Hands.InsertionTiming(exact,run,2,a,l,true)==null&&
            back.Hands.InsertionTiming(exact,"toalx",2,a,l)==null&&
            back.Hands.InsertionTiming(exact,run,1,a,l)==null,"command, offset and continuation boundaries");
        Check(back.Hands.InsertionTiming(exact,run,2,a,l with{Held=[16]})==null&&
            back.Hands.InsertionTiming(exact,run,2,a with{Extended=true},l)==null&&
            back.Hands.InsertionTiming(exact,run,2,a,null)==null&&
            back.Hands.InsertionTiming(exact,run,2,a with{Scan=7},l)==null,"no modifier or unmapped cadence");
        var gaps=new List<int>();
        for(int j=0;j<96;j++){
            var timing=back.Hands.InsertionTiming(exact,run,2,a,l);
            if(timing is not {} contact||contact.Gap<KeyCoordination.MinimumGap||contact.Gap>1900||
                contact.Hold<1||contact.Hold>contact.Gap-12)throw new Exception("invalid timing");
            gaps.Add(contact.Gap);
        }
        Check(gaps.Distinct().Count()>24&&back.Careful&&!back.AllowApproach,
            "varied verified intervals do not change attention or pointer eligibility");
        foreach(var token in new[]{"toAld","toa d","toa1d","toa,d","toa-d","toaLd"}){
            var guarded=Desktop.InlineInsertion.Plan(field,token,false,false)!;
            guarded.Check("field",sample,null,0);
            guarded.Check("field",sample with{Left="lab to"},token,2);
            Check(back.Hands.InsertionTiming(guarded,token,2,a,l)==null,"ordinary letter pairs only");
        }
        Check(!Pair(back,a)&&!Pair(back,l with{Held=[16]})&&!Pair(back,l,gap:131)&&
            !Pair(back,l with{Scan=31})&&!Pair(back,l,3),"no overlap on same hand, modifier, slow gap or stale index");
        Check(exact.Check("field",sample with{Left="lab to"},"turn",2)==Status.Lost&&!Pair(back,l),
            "different command invalidates prior timing evidence");
        exact.Check("field",sample with{Left="lab to"},run,2);
        back.Trouble(RecoveryCause.Layout);
        Check(!Pair(back,l)&&back.Hands.InsertionTiming(exact,run,2,a,l)==null,
            "layout change keeps contacts separate and suspends fluent intervals");
        exact.Check("field",sample,run,2);
        Check(!Pair(Return(false),l),"pending prefix invalidates earlier confirmed count");
        var guard=Guard();
        void Check(bool ok,string name)=>Checks.Check(ok,"insertion "+name);
        var waiting=new EntryScope.ReceiptGuard();
        Check(waiting.Feedback(true,false,false)==null,"no fabricated rejection");
        waiting.Rejected(1,false);
        Check(waiting.Feedback(true,false,false)!=null&&waiting.Feedback(false,false,false)==null&&
            waiting.Feedback(true,true,false)==null&&waiting.Feedback(true,false,true)==null,
            "rejection evidence requires same destination and no dispatch");
        waiting.BeforeAnswer(false,false,2);
        var evidence=JsonSerializer.SerializeToElement(waiting.Feedback(true,false,false));
        Check(evidence.GetProperty("rejectedPlanAt").GetInt32()==1&&
            evidence.GetProperty("withheldReplyAt").GetInt32()==2&&
            evidence.GetProperty("keysSent").GetInt32()==0&&
            evidence.GetProperty("originalFieldAndCaretUnchanged").GetBoolean(),"distinct rounds and no delivery");
        var late=new EntryScope.ReceiptGuard();
        late.Rejected(1,true);
        Check(late.Feedback(true,false,false)==null,"never classify an attempt as rejected");
        var origin=Desktop.FocusCheckpoint.Bind(owner,1,field,sample)!;
        bool Allows(WindowContext target,int focus,Desktop.Field f,Range? reading){
            try{origin.Require(target,focus,f,reading);return true;}catch(Handoff){return false;}
        }
        Check(Allows(owner,1,field,sample)&&!Allows(other,1,field,sample)&&
            !Allows(owner,2,field,sample),"bind initial window and keyboard focus");
        foreach(var changed in new[]{field with{RuntimeId="replacement"},field with{Identity=42},
            field with{Area=new(1,0,640,42)},field with{Sensitive=true},field with{Address=true}})
            Check(!Allows(owner,1,changed,sample),"reject different field before dispatch");
        foreach(var changed in new Range?[]{null,sample with{Left="lab",Right="  | intact"},
            sample with{Left="lab",Selected=" "},sample with{Right=" | edited"},sample with{ValueTail="\r"}})
            Check(!Allows(owner,1,field,changed),"stop for stale preflight");
        Check(Desktop.FocusCheckpoint.Bind(owner,1,field,new("","",""))!=null&&
            Desktop.FocusCheckpoint.Bind(owner,1,field,sample with{Selected="abc"})==null&&
            Desktop.FocusCheckpoint.Bind(owner,1,field with{Address=true},sample)==null&&
            Desktop.FocusCheckpoint.Bind(owner,0,field,sample)==null,"collapsed and writable fields only");
        const string goal="Type exactly \"ring\" in the focused field. Do not submit. Reply only done.";
        var req=EntryScope.Parse(goal)!;
        Check(InputRules.Scope(goal,true)==(false,false)&&req.FocusedOnly,"literal eligible for guided review");
        Check(gate.Pending(req,false,false)!=null&&gate.Pending(req,true,false)==null&&
            gate.Pending(req,false,true)==null&&gate.Pending(req with{FocusedOnly=false},false,false)==null,
            "guidance requires safe pre-dispatch state");
        EntryScope.ReceiptGuard Retry(string answer="done",string key="home",string literal="ring"){
            var retry=new EntryScope.ReceiptGuard();
            retry.RejectedPlan(1,false,[new("key",key),new("type",literal)],req);
            retry.BeforeReply(false,false,2,new("done",answer),req);
            return retry;
        }
        bool Stopped(Action call){
            try{call();return false;}catch(Handoff){return true;}
        }
        var once=Retry(" Done. ");
        Check(!once.TakeReview(3,true,false,false),"keep the conversation for the first correction");
        Check(once.BeforeReply(false,false,3,new("done","done"),req)!=null&&
            once.TakeReview(4,true,false,false)&&!once.TakeReview(4,true,false,false),
            "one separate decision only after repeated receipts");
        Check(Stopped(()=>once.BeforeReply(false,false,4,new("done","done"),req)),
            "no third reminder after the last chance");
        var corrected=Retry();
        Check(!corrected.TakeReview(3,true,false,false)&&
            corrected.BeforeReply(true,true,4,new("verified"),req)==null&&
            !corrected.TakeReview(4,true,true,false),"corrected in context without a new decision");
        foreach(var condition in new[]{(3,false,false,false),(3,true,true,false),(3,true,false,true),(4,true,false,false)}){
            var denied=Retry();
            Check(!denied.TakeReview(condition.Item1,condition.Item2,condition.Item3,condition.Item4)&&
                Stopped(()=>denied.BeforeReply(false,false,3,new("done","done"),req)),
                "no exception to the retry limit without a fresh, unrestricted unchanged view");
            var lateReview=Retry();
            lateReview.TakeReview(3,true,false,false);
            lateReview.BeforeReply(false,false,3,new("done","done"),req);
            Check(Stopped(()=>lateReview.TakeReview(condition.Item1+1,condition.Item2,condition.Item3,condition.Item4)),
                "recheck unchanged state before the separate decision");
        }
        foreach(var denied in new[]{Retry("Cannot enter"),Retry("done","delete"),Retry("done","end","other")}){
            denied.TakeReview(3,true,false,false);
            Check(Stopped(()=>denied.BeforeReply(false,false,3,new("done","done"),req)),
                "no separate decision after an explanation, unrelated plan or wrong text");
        }
        foreach(var reply in new[]{new VisualAction("done","Cannot type"),new("done","ready"),new("verified")}){
            var denied=Retry();
            denied.TakeReview(3,true,false,false);
            Check(Stopped(()=>denied.BeforeReply(false,false,3,reply,req)),
                "a second nonmatching response cannot enter the extra review");
        }
        var attemptedRetry=Retry();
        attemptedRetry.TakeReview(3,true,false,false);
        Check(Stopped(()=>attemptedRetry.BeforeReply(false,true,3,new("done","done"),req)),
            "no review after an attempted delivery");
        var completed=Guard();
        completed.Check("field",sample,null,0);
        completed.Check("field",sample with{Left="lab ring"},value,4);
        var result=completed.Finish(owner,1);
        Desktop.InlineInsertion.Receipt? Ticket(bool deny=false)=>Desktop.InlineInsertion.Receipt.Bind(
            req,[new("type",value)],result,owner,frame,deny);
        using(var paint=Graphics.FromImage(bmp))paint.Clear(Color.White);
        var after=Frame.Encode(bmp,1,1,new(0,0,640,400));
        var ticket=Ticket()!;
        Check(ticket.Review(result,owner,after,[after.Jpeg],false)=="done"&&
            ticket.Review(result,owner,after,[after.Jpeg],false)==null,"only one view may carry a reply");
        Check(Ticket(true)==null&&Ticket()!.Review(result,owner,after,[after.Jpeg],true)==null,
            "masked or disputed view");
        foreach(var plan in new VisualAction[][]{[new("key","home"),new("type",value)],[new("type","Ring")],[]})
            Check(Desktop.InlineInsertion.Receipt.Bind(req,plan,result,owner,frame,false)==null,"exact single action only");
        Check(Ticket()!.Review(completed.Finish(owner,1),owner,after,[after.Jpeg],false)==null&&
            Ticket()!.Review(result,other,after,[after.Jpeg],false)==null,"different proof or window");
        Check(Ticket()!.Review(result,owner,after,[frame.Jpeg,after.Jpeg],false)==null&&
            Ticket()!.Review(result,owner,frame,[frame.Jpeg],false)==null&&
            Ticket()!.Review(result,owner,after,[frame.Jpeg],false)==null,"paired, unchanged or stale view");
        Check(Ticket()!.Review(result,owner,after with{Bounds=new(1,0,640,400)},[after.Jpeg],false)==null,
            "changed field coordinates");
        Check(Desktop.InlineInsertion.Receipt.Bind(req with{FocusedOnly=false},[new("type",value)],result,owner,frame,false)==null&&
            Desktop.InlineInsertion.Receipt.Bind(req,[new("type",value)],null,owner,frame,false)==null,
            "no inferred acknowledgement");
        foreach(var invalid in new[]{field with{Sensitive=true},field with{RuntimeId="window:11"},field with{Link=true},
            field with{Button=true},field with{Address=true},field with{PlainEdit=false},field with{Edit=false}})
            Check(Desktop.InlineInsertion.Plan(invalid,value,false,false)==null,"scope");
        foreach(var v in new[]{"","two\nrows","tab\tvalue",new string('a',Desktop.WordDocumentLimit)})
            Check(Desktop.InlineInsertion.Plan(field,v,false,false)==null,"exclude control sequence or unbounded input");
        Check(Desktop.InlineInsertion.Plan(field,value,false,true)==null,"restricted");
        foreach(var outside in new Range?[]{null,new("","",""),new("a","b","c"),new(new string('a',Desktop.WordDocumentLimit),"","")})
            Check(Guard().Check("field",outside,null,0)==null,"keep existing provider route");
        Check(guard.Check("field",sample,null,0)==Status.Present&&guard.Bound,"bind nonempty caret");
        Check(guard.Check("field",sample,value,0)==Status.Present,"recheck before first key");
        Check(guard.Check("field",sample with{Left="lab",Right="  | intact"},value,0)==Status.Mismatch,"caret moved before first key");
        Check(guard.Check("field",sample,value,1)==Status.Pending,"one delayed event");
        Check(guard.Check("other",sample,value,1)==Status.Lost&&guard.Check("field",null,value,1)==Status.Lost,"lost control");
        Check(guard.Check("field",sample,null,0)==Status.Lost&&guard.Check("field",sample,value,5)==Status.Lost,"no baseline reset");
        for(int i=1;i<=value.Length;i++){
            var current=sample with{Left=sample.Left+value[..i]};
            Check(guard.Check("field",current,value,i)==Status.Present,"exact prefix");
            if(i==value.Length){
                var proof=guard.Finish(owner,1);
                Check(proof.Matches(current)&&!proof.Matches(current with{Right=" altered"})&&
                    !proof.Matches(current with{Left=current.Left[..^1],Right=current.Left[^1]+current.Right}),
                    "recheck after verification or before another action");
            }
            Check(guard.Check("field",current with{Left=current.Left[..^1]},value,i)==Status.Pending,"delayed prefix");
            foreach(var bad in new[]{current with{Left=current.Left+"x"},current with{Right=" | changed"},
                current with{Left="Lab "+value[..i]},current with{ValueTail="\r"},current with{Selected="q"},
                current with{Left=current.Left[..^1],Right=current.Left[^1]+current.Right}})
                Check(guard.Check("field",bad,value,i)==Status.Mismatch,"changed content, caret or selection");
        }
    }

    // Call from the unparented Windows control driver's message loop.
    internal static async Task Run(TextBoxBase box,bool rich,Action<string> put){
        var h=box.Handle;
        if(box.Parent!=null||box.InvokeRequired||box.TopLevelControl!=null)throw new Exception("Unowned editor");
        async Task<T> Read<T>(Func<AutomationElement,T> read)=>
            await Task.Run(()=>read(AutomationElement.FromHandle(h))).WaitAsync(TimeSpan.FromSeconds(2));
        string id=await Read(n=>string.Join(".",n.GetRuntimeId()));
        var field=Editor(id,rich);
        // Disturb a real Windows control between the two reads, before
        // dispatch. Changes to the selection alone can leave all pixels intact.
        var localOwner=new WindowContext(h,1,1,1,null);
        foreach(string start in new[]{"empty","nonempty"})
        foreach(string cause in new[]{"stable","insert","replace","readonly","caret","select"}){
            if(start=="empty"&&cause is "replace" or "caret" or "select")continue;
            box.ReadOnly=false;
            box.Text=start=="empty"?"":"Lab  omega";
            box.Select(start=="empty"?0:4,0);
            long begin=Stopwatch.GetTimestamp();
            var saved=Desktop.FocusCheckpoint.Bind(localOwner,h,field,await Read(n=>Desktop.ReadRange(n,true,false)));
            if(saved==null)throw new Exception("No initial text projection");
            switch(cause){
                case "insert":box.Text+="!";break;
                case "replace":box.Text="Lab  alpha";box.Select(4,0);break;
                case "readonly":box.ReadOnly=true;break;
                case "caret":box.Select(3,0);break;
                case "select":box.Select(4,1);break;
            }
            string expected=box.Text;
            bool unchanged=true;
            try{saved.Require(localOwner,h,field,await Read(n=>Desktop.ReadRange(n,true,false)));}
            catch(Handoff){unchanged=false;}
            bool valid=unchanged==(cause=="stable")&&expected==box.Text;
            if(!valid)throw new Exception("Incorrect preflight "+cause);
            Console.WriteLine(JsonSerializer.Serialize(new{rich,start,cause,unchanged,valid,elapsed=Stopwatch.GetElapsedTime(begin).TotalMilliseconds}));
        }
        string[] faults=["ordinary","caret","prefix","suffix","selection","lost","late-caret","late-suffix","locked","review-text","review-caret"];
        int failures=0;
        foreach(var at in new[]{"start","middle","end"})
        foreach(var fault in faults){
            string left=at=="start"?"":"Ação 51  ";
            string right=at=="end"?"":"  | keep 83";
            const string text="lima";
            box.ReadOnly=false;
            box.Text=left+right;
            box.Select(left.Length,0);
            var check=Desktop.InlineInsertion.Plan(field,text,rich,false)!;
            var ms=new List<double>();
            async Task<Status?> Inspect(int sent,bool first=false){
                long begin=Stopwatch.GetTimestamp();
                try{
                    return await Read(n=>check.Inspect(n,first?null:text,sent));
                }catch(Reobserve){return Status.Lost;}
                finally{ms.Add(Stopwatch.GetElapsedTime(begin).TotalMilliseconds);}
            }
            bool bound=await Inspect(0,true)==Status.Present&&check.Bound;
            int sent=0;
            bool confirmed=false;
            string? external=null;
            bool review=fault.StartsWith("review-",StringComparison.Ordinal);
            int change=review||fault.StartsWith("late-",StringComparison.Ordinal)?text.Length:2;
            Status? status=null;
            if(bound)for(int i=0;i<=text.Length;i++){
                if(!review&&i==change&&fault!="ordinary"){
                    int caret=left.Length+i;
                    if(fault.EndsWith("caret",StringComparison.Ordinal))box.Select(caret-1,0);
                    else if(fault=="selection")box.Select(caret-1,1);
                    else if(fault=="locked")box.ReadOnly=true;
                    else if(fault=="lost")box.Clear();
                    else if(fault=="prefix"){box.Text="Z"+box.Text;box.Select(caret+1,0);}
                    else{box.Text+="!";box.Select(caret,0);}
                    external=box.Text;
                }
                status=await Inspect(i);
                if(status!=Status.Present)break;
                if(i==text.Length){
                    var proof=check.Finish(new(h,1,1,1,null),h);
                    if(review){
                        int caret=box.SelectionStart;
                        if(fault=="review-caret")box.Select(caret-1,0);
                        else{box.Text+="!";box.Select(caret,0);}
                        external=box.Text;
                    }
                    confirmed=proof.Matches(await Read(Desktop.ReadWord));
                    break;
                }
                put(text[i].ToString());sent++;
            }
            bool intact=box.Text==(external??left+text+right);
            bool ok=bound&&intact&&sent==(fault=="ordinary"?text.Length:change)&&
                confirmed==(fault=="ordinary")&&(!confirmed||box.SelectionLength==0&&box.SelectionStart==left.Length+sent);
            if(!ok)failures++;
            Console.WriteLine(JsonSerializer.Serialize(new{rich,at,fault,bound,sent,confirmed,intact,status=status?.ToString(),ok,ms}));
        }
        if(failures>0)throw new Exception("Failed inline checks "+failures);
    }
}
