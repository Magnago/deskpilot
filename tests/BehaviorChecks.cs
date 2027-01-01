using System.Text.Json;
using DeskPilot;

internal static class BehaviorChecks
{
    internal static int Simulate(){
        const int count=1000;
        var paths=Enumerable.Range(0,count).Select(seed=>new SessionBehavior(seed).Hands.Pointer(
            new Point(0,0),new Point(400,0),room:new Rectangle(350,-25,100,50))).ToArray();
        foreach(var group in paths.GroupBy(p=>p.Kind)){
            var ms=group.Select(p=>p.Milliseconds).Order().ToArray();
            Console.WriteLine($"{group.Key}: {ms.Length} paths, {ms.Distinct().Count()} planned durations, median {ms[ms.Length/2]:F1} ms, range {ms.First():F1}-{ms.Last():F1} ms");
        }
        using var page=new Bitmap(1000,760);
        using(var g=Graphics.FromImage(page)){
            g.Clear(Color.White);
            using var font=new Font("Consolas",14);
            for(int i=0;i<30;i++)g.DrawString("The student moved the cursor to the button and saved the file",font,Brushes.Black,60,106+i*21);
        }
        var view=Frame.Encode(page,1,1,new Rectangle(0,0,1000,760));
        var owner=new WindowContext(1,1,1,1,null);
        foreach(var goal in new[]{"Find the button","Read the document","Compare the paragraphs","Copy the sample"}){
            var state=new SessionBehavior(17);
            int Visit(){
                state.Observe(owner,view);
                state.Hands.Page();
                return state.Hands.ReadingMilliseconds(view);
            }
            state.Begin(goal,false);
            int first=Visit();
            for(int i=0;i<3;i++){state.Begin(goal,false);Visit();}
            state.Begin(goal,false);
            int familiar=Visit();
            state.Trouble(RecoveryCause.Interrupted);
            Console.WriteLine($"{state.Intent}: first {first} ms, familiar {familiar} ms, after interruption {Visit()} ms");
        }
        Console.WriteLine("Synthetic plans only. The pause overlaps actual model time.");
        return 0;
    }

    internal static void Run(){
        long now=1;
        SessionBehavior State()=>new(11,()=>now);
        var state=State();
        var owner=new WindowContext(1,1,1,1,null);
        Frame FrameOf(Color color){
            using var picture=new Bitmap(360,240);
            using(var g=Graphics.FromImage(picture))g.Clear(color);
            return Frame.Encode(picture,1,1,new(0,0,360,240));
        }
        var blank=FrameOf(Color.White);var other=FrameOf(Color.Blue);
        var hand=state.Hands;
        state.Begin("Find the price of sample X",false);
        state.Observe(owner,blank);
        int find=state.Attention(2000,.8);
        state.Hands.TypeStart();var tempo=hand.Tempo;
        state.Begin("Read the entire passage PRIVATE-SAMPLE",false);
        state.Observe(owner,blank);
        Checks.Check(ReferenceEquals(hand,state.Hands)&&state.Requests==2&&hand.Tempo==tempo&&state.Visits==2,"one conversation retains its rhythm and layout familiarity");
        Checks.Check(state.Intent==AttentionTask.Study&&state.Attention(2000,.8)>find,"studying and locating on identical screens have different budgets");
        // A lookup has no reading timer. It still has to look like somebody searching the page.
        foreach(string goal in new[]{"Find the price of sample X","Click Review","Type compare both offers"}){
            var live=State();live.Begin(goal,false,natural:true);live.Observe(owner,blank);
            live.Hands.Page();
            int survey=live.Hands.ReadingTimeForContent(1);
            live.Hands.Page();
            int sparse=live.Hands.ReadingTimeForContent(.1);
            live.Hands.BeforeClick();
            live.Acted(new("click",X:20,Y:10),blank.ImageSize);live.Observe(owner,blank);
            int glance=live.Hands.ReadingTimeForContent(.5);
            Checks.Check(live.Target==null&&survey is >=3200 and <=9000&&sparse is >=900 and <=3200&&sparse<survey*.5&&glance>=900&&glance<survey*.5,
                $"a full page takes seconds to look over without a reading request ({survey}, {sparse} sparse, {glance} after a click, ms)");
        }
        double Gap(VisualAction first,VisualAction next)=>Enumerable.Range(0,200).Average(i=>{
            var live=new SessionBehavior(i);live.Begin("Fill the form",false);return live.Hands.AfterAction(first,next);});
        Checks.Check(Gap(new("click"),new("click"))>420&&Gap(new("type"),new("click"))>520&&Gap(new("click"),new("type"))>340,
            "a live session takes a moment between controls");
        Checks.Check(SessionBehavior.Classify("Compare costs")==AttentionTask.Compare&&SessionBehavior.Classify("Digite aqui")==AttentionTask.Transcribe&&SessionBehavior.Classify("Write a memo")==AttentionTask.Compose,"task intent distinguishes comparison, copying and composing");
        int learned=state.Attention(2000,.8);
        state.Acted(new("click",X:200,Y:30),blank.ImageSize);
        state.Observe(owner,other);
        state.Observe(owner,blank);
        string hint=JsonSerializer.Serialize(state.Hint());
        Checks.Check(hint.Contains("click in region 3")&&!hint.Contains("PRIVATE-SAMPLE")&&!hint.Contains("sample X"),"only coarse prior feedback, no goal text in the hint");
        Checks.Check(state.Attention(2000,.8)<learned,"a familiar layout needs less orientation");
        state.Observe(owner with{TitleStamp=2},blank);
        Checks.Check(state.Visits==1,"a new page title isolates familiarity");
        for(int i=0;i<3;i++){
            state.Acted(new("click",X:20,Y:10),blank.ImageSize);
            state.Observe(owner,blank);
        }
        Checks.Check(state.Rethink&&state.Careful&&state.Cause==RecoveryCause.NoEffect,"repeated unchanged clicks trigger a strategy change");
        state.Acted(new("scroll",X:20,Y:10,Amount:-3),blank.ImageSize);
        state.Observe(owner,other);
        Checks.Check(!state.Rethink&&state.Cause==RecoveryCause.None,"observed progress ends a recovery streak");
        state.Trouble(RecoveryCause.Control);
        state.Begin("",true);
        Checks.Check(state.Intent==AttentionTask.Study&&state.Rethink&&state.Requests==2&&state.Load>=4,"resuming keeps the goal and requests evidence of partial work");
        var busy=state.MotionScale;
        now+=61000;
        state.Begin("Find a fact",false);
        Checks.Check(state.Load==0&&hand.Rhythm==Rhythm.None&&state.MotionScale<busy,"rest relaxes workload and entry rhythm");
        for(int i=0;i<32;i++)state.Observe(owner with{Pid=(uint)i+5},blank);
        Checks.Check(state.Stored==24&&State().Stored==0,"bounded scene cache isolated by session");
        now+=610000;
        state.Begin("Find a fact",false);
        Checks.Check(state.Stored==0,"idle memory expires");
        double[] timings=[..Enumerable.Range(0,600).Select(i=>new SessionBehavior(i).Hands.Pointer(new(0,0),new(400,0))).Where(p=>p.Kind==StrokeKind.Sweep).Select(p=>p.Milliseconds)];
        Checks.Check(timings.Distinct().Count()>100&&timings.All(t=>t is >=380 and <=720),
            "routine 400 px session sweeps vary in an everyday range");
        // Shown to an audience: no stroke may look drawn with a ruler or a compass.
        var landing=new Point(620,260);
        var reaches=Enumerable.Range(0,400).Select(i=>new SessionBehavior(i*7919).Hands.Pointer(Point.Empty,landing)).ToArray();
        double length=Math.Sqrt(620*620+260*260d);
        double Off(Point p)=>Math.Abs(620d*p.Y-260d*p.X)/length;
        double[] bows=[..reaches.Select(p=>Enumerable.Range(1,99).Max(i=>Off(p.At(i/100d)))/length)];
        Checks.Check(reaches.All(p=>p.Start==Point.Empty&&p.End==landing&&p.At(1)==landing),"an unsteady hand still lands exactly on the planned point");
        int missed=reaches.Count(p=>p.Kind is StrokeKind.Correction or StrokeKind.Overshoot);
        Checks.Check(missed is >240 and <360&&reaches.Any(p=>p.Kind==StrokeKind.Overshoot)&&reaches.Any(p=>p.Kind==StrokeKind.Sweep),
            $"most long reaches miss the control first and come back ({missed} of 400)");
        // The first version strayed 4% on a real recording and still looked straight.
        Checks.Check(bows.Order().ElementAt(200)>.10&&bows.Count(b=>b<.05)<60&&bows.Max()<.45,
            $"paths visibly leave the straight line, by {bows.Order().ElementAt(200):P0} of the distance in the middle case");
        Checks.Check(reaches.Select(p=>p.At(.5)).Distinct().Count()>300,"the same journey is never drawn twice");
        var display=new Rectangle(0,0,1920,1200);
        Checks.Check(Enumerable.Range(0,300).All(i=>{
            var s=new SessionBehavior(i*7919);s.Hands.Area=display;
            var p=s.Hands.Pointer(new(30,1190),new(1900,1180));
            return p.End==new Point(1900,1180)&&Enumerable.Range(0,81).All(k=>display.Contains(p.At(k/80d)));
        }),"wide arcs stay on the display");
        // Overall speed per word, not only key by key, has to rise and fall.
        const string prose="we will all meet in the small hall after lunch and then walk to the old station together before the rain starts";
        double[] spread=[..Enumerable.Range(0,120).Select(i=>{
            var s=new SessionBehavior(i*7919);s.Begin("Copy this",false);s.Hands.TypeStart();
            List<double> words=[];double sum=0;int n=0;
            for(int k=1;k<prose.Length;k++){
                sum+=s.Hands.CharacterGap(prose,k);n++;
                if(prose[k]==' '){words.Add(sum/n);sum=0;n=0;}
            }
            return words.Max()/words.Min();
        })];
        Checks.Check(spread.Order().ElementAt(60)>2.2,$"the fastest word is typed {spread.Order().ElementAt(60):F1} times as fast as the slowest");
        var ordinary=new SessionBehavior(37).Hands;
        var grip=ordinary.Pointer(Point.Empty,new(400,0),dragging:true);
        Checks.Check(grip.Milliseconds>=530,"a drag retains its measured grip and travel time");
        var originalBounds=new Rectangle(50,60,700,500);
        Checks.Check(Desktop.TracksGrip(originalBounds,new(50,60,630,455),new(745,556),new(675,511),20)&&
            !Desktop.TracksGrip(originalBounds,new(55,60,630,455),new(745,556),new(675,511),20)&&
            !Desktop.TracksGrip(originalBounds,new(50,60,630,455),new(300,240),new(230,195),20)&&
            !Desktop.TracksGrip(originalBounds,new(50,60,630,455),new(745,556),new(650,511),20),
            "resizing accepts only the original grip and matching edge displacement");
        Checks.Check(Desktop.FollowsPrefix("one two",3," two")&&!Desktop.FollowsPrefix("one two",3,"two")&&
            !Desktop.FollowsPrefix("one two",4,"one two")&&!Desktop.FollowsPrefix("one two",7,"")&&
            !Desktop.FollowsPrefix("one two",-1,"")&&!Desktop.FollowsPrefix("\ud83d\ude80",1,"\ude80"),
            "resuming requires the complete remaining suffix including leading space and intact characters");
        Checks.Check(Desktop.CompareEntry("one two",4,"one ")==Desktop.Continuation.ExactPrefix&&
            Desktop.CompareEntry("one two",3,"one ")==Desktop.Continuation.Additional&&
            Desktop.CompareEntry("one two",4,"one")==Desktop.Continuation.Shorter&&
            Desktop.CompareEntry("one two",4,"")==Desktop.Continuation.Cleared&&
            Desktop.CompareEntry("one two",4,"uno ")==Desktop.Continuation.Different&&
            Desktop.CompareEntry("one two",7,"one two")==Desktop.Continuation.Complete&&
            Desktop.CompareEntry("one two",0,"")==Desktop.Continuation.Different&&
            Desktop.CompareEntry("\ud83d\ude80",1,"\ud83d")==Desktop.Continuation.Different,
            "resume advice requires exact complete UTF-16 units and the same prefix length");
        Checks.Check(Desktop.EntryRecovery(true,4,17,true).Contains("space")&&Desktop.EntryRecovery(true,4,17,true).Contains("started empty")&&
            !Desktop.EntryRecovery(false,4,17,false).Contains("select"),"recovery distinguishes trailing spaces and preserves existing fields");
        var fast=KeyCoordination.Gap(140,30,38,state);
        var slow=KeyCoordination.Gap(140,30,16,state);
        Checks.Check(fast<slow&&KeyCoordination.Gap(140,99,38,state)==140,"letter positions influence coordination, unknown scan codes keep baseline");
        var a=new KeyStroke(65,30,false,[]);
        var l=new KeyStroke(76,38,false,[]);
        var copy=new SessionBehavior(91);
        copy.Begin("Copy the note",false);
        Checks.Check(KeyCoordination.CanOverlap(a,l,55,40,copy)&&!KeyCoordination.CanOverlap(a,l,54,40,copy)&&
            !KeyCoordination.CanOverlap(a,l,131,104,copy)&&!KeyCoordination.CanOverlap(a,l,123,51,copy)&&
            !KeyCoordination.CanOverlap(a,a,60,45,copy)&&!KeyCoordination.CanOverlap(a with{Held=[16]},l,60,45,copy),
            "short overlapping intervals retain safe physical key and hold limits");
        var d=new KeyStroke(68,32,false,[]);
        List<KeyCoordination.Contact>? Plan(string text,KeyStroke next,bool exact=true,int gap=80,int hold=65)=>
            KeyCoordination.Plan(copy.Hands,text,0,a,next,gap,hold,i=>TypingDistribution.Letter(text[i]),exact);
        Checks.Check(Plan("ad",d)?.Count==2&&Plan("ad",d,false)==null&&
            Plan("ad",d with{Held=[16]})==null&&Plan("ad",d with{Extended=true})==null&&
            Plan("aq",TypingDistribution.Letter('q')!)==null&&Plan("aa",a)==null&&
            Plan("ad",d,gap:106,hold:98)==null&&Plan("ad",d,hold:54)==null,
            "same-hand contacts need a short reach, distinct fingers and exact field verification");
        Checks.Check(Plan("alalal",l,false)?.Count==2&&Plan("al ala",l)?.Count==2&&
            Plan("alA",l)?.Count==2&&Plan("all",l)?.Count==2&&Plan("al!",l)?.Count==2,
            "uncertain fields retain a pair and word, case, repeat or punctuation boundaries end a sequence");
        bool safe=true;
        int longest=0;
        for(int seed=0;seed<256;seed++){
            var session=new SessionBehavior(seed);
            session.Begin("Copy this phrase",false);
            session.Hands.TypeStart();
            const string line="alalalalalal";
            var planned=KeyCoordination.Plan(session.Hands,line,0,a,l,68,52,i=>TypingDistribution.Letter(line[i]),true)!;
            longest=Math.Max(longest,planned.Count);
            safe&=planned.Count is >=2 and <=KeyCoordination.MaxRun&&planned[0].Overlap==0&&
                planned.Skip(1).All(k=>k.Overlap>0&&k.Overlap<=k.Hold/2&&k.Hold+12<=k.Gap);
        }
        Checks.Check(safe&&longest==KeyCoordination.MaxRun,"bounded rolling sequences leave time for prior release at every seed");
        int Space(string text,bool exact,bool recovered=false){
            var session=new SessionBehavior(63);
            session.Begin("Copy the line",false);
            session.Hands.TypeStart();
            return session.Hands.CharacterGap(text,1,recovered,a,null,exact);
        }
        Checks.Check(Space("a b",true)<Space("a b",false)&&Space("a b",true)>=KeyCoordination.MinimumGap&&
            Space("a b",true,true)==Space("a b",false)&&new[]{"a ","a  b","a B","a. ","a 3","a	b"}
                .All(text=>Space(text,true)==Space(text,false)),
            "only an ordinary space between fluent lowercase letters joins the word tempo");
        var profile=Enumerable.Range(15,95).Select(g=>KeyCoordination.Gap(g,30,38,copy)).ToArray();
        Checks.Check(profile.All(g=>g>=55)&&profile.SequenceEqual(profile.Order())&&
            profile.Take(45).Distinct().Count()>=6&&KeyCoordination.Gap(120,30,38,copy)==108,
            "fast transitions taper smoothly without lowering the floor or changing wider intervals");
        Checks.Check(copy.Hands.ReleaseDelay(177,true,true)==0&&copy.Hands.ReleaseDelay(177,true,false)==177&&
            copy.Hands.ReleaseDelay(177,false,true)==177&&new HumanInput(1).ReleaseDelay(177,true,true)==177,
            "only the final release in a fully readable empty field may join its verification");
        var typingDesktop=new Desktop(default,Pace.Humanized,copy.Hands);
        Checks.Check(typingDesktop.TypingTimer(1)==null&&new Desktop(default,Pace.Robot).TypingTimer(5)==null,
            "no timer request in Robot mode or for an isolated press");
        Checks.Check(KeyCoordination.Gap(96,30,18,copy)>KeyCoordination.Gap(96,30,32,copy)&&
            KeyCoordination.Gap(96,30,32,copy)>KeyCoordination.Gap(96,30,38,copy),
            "same-hand row changes stay distinct from home-row and alternating reaches");
        var editing=new SessionBehavior(11);
        editing.Begin("Replace only the last name",false);
        Checks.Check(editing.Hands.ReleaseDelay(177,true,true)==177&&KeyCoordination.Gap(40,30,38,editing)==55,
            "exact edits preserve their prior timing");
        copy.Trouble(RecoveryCause.Interrupted);
        Checks.Check(typingDesktop.TypingTimer(10)==null,"interrupted sessions keep normal readiness timing");
        Checks.Check(copy.Hands.ReleaseDelay(177,true,true)==177&&KeyCoordination.Gap(40,30,38,copy)==55,
            "interruption retains cautious final timing");
        Checks.Check(!KeyCoordination.CanOverlap(a,l,60,45,copy)&&Plan("ad",d)==null&&
            Plan("alal",l)==null,"no rolling sequence during recovery");
        VisualAction click=new("click",X:17,Y:8),end=new("key","end"),suffix=new("type"," note");
        Checks.Check(Desktop.FormSequence([click,suffix,click])&&
            !Desktop.FormSequence([click,new("type",""),click])&&
            !Desktop.FormSequence([click,new("type","a\nb"),click])&&
            !Desktop.FormSequence([click,new("type",new string('x',65)),click])&&
            !Desktop.FormSequence([click,suffix,click with{ReadAhead=true}])&&
            !Desktop.FormSequence([click,end,suffix])&&!Desktop.FormSequence([click,suffix,click,end]),
            "checked form batch contains just two clicks around a short single-line entry");
        bool Accept(params VisualAction[] plan)=>Desktop.ExactReturnPlan(plan,"copy note",4);
        Checks.Check(Accept(click,end,suffix)&&!Accept(click,end,new("type","note"))&&
            !Accept(click,end,new("type","copy note"))&&!Accept(click,end,new("type"," now"))&&
            !Accept(click,end,suffix,click)&&!Accept(click,new("key","enter"),suffix)&&
            !Accept(new("doubleClick",X:17,Y:8),end,suffix)&&!Accept(suffix)&&!Accept(),
            "conditional entry requires one refocus, End and only the precise missing suffix");
        var returning=new SessionBehavior(149);
        returning.Begin("Copy the note",false);
        returning.Trouble(RecoveryCause.Control);
        Checks.Check(returning.CanResumeRhythm&&returning.Careful&&!returning.AllowApproach&&
            !KeyCoordination.CanOverlap(a,l,89,70,returning)&&KeyCoordination.CanOverlap(a,l,89,70,returning,true)&&
            !KeyCoordination.CanOverlap(a,a,89,70,returning,true)&&
            !KeyCoordination.CanOverlap(a with{Held=[16]},l,89,70,returning,true),
            "local verified progress permits alternating letters only, planner stays cautious");
        returning.Trouble(RecoveryCause.Control);
        Checks.Check(!returning.CanResumeRhythm&&!KeyCoordination.CanOverlap(a,l,89,70,returning,true),
            "repeated trouble prevents accelerated recovery");
        foreach(var reason in new[]{RecoveryCause.Layout,RecoveryCause.Interrupted,RecoveryCause.Connection}){
            var lost=new SessionBehavior(149);
            lost.Begin("Copy the note",false);
            lost.Trouble(reason);
            Checks.Check(!lost.CanResumeRhythm&&!KeyCoordination.CanOverlap(a,l,89,70,lost,true),
                "no rhythm credit for "+reason);
        }
        int carefulTotal=0,flowTotal=0;
        for(int seed=1;seed<=128;seed++){
            var slowHand=new SessionBehavior(seed);
            var quickHand=new SessionBehavior(seed);
            foreach(var session in new[]{slowHand,quickHand}){
                session.Begin("Transcribe the text",false);
                session.Trouble(RecoveryCause.Control);
            }
            carefulTotal+=slowHand.Hands.CharacterGap("pilot",3);
            flowTotal+=quickHand.Hands.CharacterGap("pilot",3,true);
        }
        Checks.Check(flowTotal<carefulTotal*.85,"confirmed suffix restores letter runs across session styles");
        Checks.Check(KeyCoordination.Alternate(a,l)&&!KeyCoordination.Alternate(a,a)&&
            !KeyCoordination.Alternate(a with{Held=[16]},l)&&!KeyCoordination.Alternate(a,l with{Extended=true}),"alternation identifies only plain keys on opposite hands");
    }
}
