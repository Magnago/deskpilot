using System.Drawing;
using System.Windows.Forms;
using DeskPilot;

// Deterministic checks for Humanized input: seeded random numbers, a simulated clock, no window.
internal static class FidelityChecks
{
    static void Check(bool ok,string title)=>Checks.Check(ok,title);
    internal static void Run()
    {
        Pointer();Endpoints();Scrolling();Shifts();Pacing();WordGroups();Travel();Reading();Settling();Layouts();
    }
    static double Far(Point a,Point b)=>Math.Sqrt(Math.Pow(a.X-b.X,2)+Math.Pow(a.Y-b.Y,2));
    // Plays a stroke against a timer. stall makes some samples arrive very late.
    static (List<(double Ms,Point At,int Index,bool Resting)> Trail,double Longest) Play(HumanInput.Path path,double tick,double stall=0)
    {
        List<(double,Point,int,bool)> trail=[];
        var at=path.Start;
        double elapsed=0,longest=0;
        for(int i=1;i<4000&&!path.Done;i++){
            elapsed+=stall>0&&i%7==0?stall:tick;
            var next=path.Next(elapsed);
            longest=Math.Max(longest,Far(at,next));
            at=next;trail.Add((elapsed,at,path.Index,path.Resting));
        }
        return (trail,longest);
    }
    static void WordGroups(){
        const string line="we have a map of the old town and a list of the places to visit";
        int[] Schedule(int seed,string text,string intent="Copy",bool exact=true,bool interrupted=false,bool recovered=false){
            var s=new SessionBehavior(seed,()=>0);
            s.Begin(intent+" the text",false);
            if(interrupted)s.Trouble(RecoveryCause.Interrupted);
            var h=s.Hands;
            h.TypeStart();
            return Enumerable.Range(1,text.Length-1).Select(i=>
                h.CharacterGap(text,i,recovered,null,null,exact)).ToArray();
        }
        // Without scan codes the pre-space motor adjustment is inactive, so
        // an unverified field provides the old word-by-word control.
        var seeds=Enumerable.Range(0,256).ToArray();
        var spaces=Enumerable.Range(0,line.Length-1).Where(i=>line[i]==' ').ToArray();
        var samples=seeds.Select(seed=>Schedule(seed,line)).ToArray();
        Check(samples.Zip(seeds).All(p=>p.First.SequenceEqual(Schedule(p.Second,line))),
            "fixed session and intent reproduce the same grouping");
        Check(samples.Zip(seeds).All(p=>{
            var control=Schedule(p.Second,line,exact:false);
            return p.First.Select((v,i)=>line[i]==' '||v==control[i]).All(ok=>ok);
        }),"planning only changes ordinary word starts, leaving other sampling intact");
        var starts=samples.SelectMany(row=>spaces.Select(i=>row[i])).ToArray();
        var draft=seeds.SelectMany(seed=>{
            var row=Schedule(seed,line,"Draft");
            return spaces.Select(i=>row[i]);
        }).ToArray();
        Check(starts.Min()>=60&&starts.Max()<=3200&&starts.Count(x=>x==60)<starts.Length/50,
            "fast connectors stay bounded without accumulating at the minimum");
        Check(samples.Count(row=>spaces.Any(i=>row[i]<165)&&spaces.Any(i=>row[i]>218))>180&&
            draft.Average()>1.2*starts.Average(),"both connected and planned word starts, with longer drafting");
        foreach(var intent in new[]{"Edit","Calculate","Read","Compare"})
            Check(seeds.All(i=>Schedule(i,line,intent).SequenceEqual(Schedule(i,line,intent,false))),
                "ordinary grouping excluded for "+intent);
        Check(seeds.All(i=>Schedule(i,line,interrupted:true).SequenceEqual(Schedule(i,line,exact:false,interrupted:true))&&
            Schedule(i,line,recovered:true).SequenceEqual(Schedule(i,line,exact:false,recovered:true))),
            "grouping excluded after interruption and during verified return");
        foreach(string text in new[]{"one, two. three! four? five","one  two","one\ttwo\nthree","room 200","1 example","x: y","a\u00a0b"})
            Check(seeds.All(i=>Schedule(i,text).SequenceEqual(Schedule(i,text,exact:false))),
                "preserve punctuation, controls and nonword boundaries in "+text.Replace('\t','/').Replace('\n','/'));
        var search=new SessionBehavior(731);
        search.Begin("Pesquise os horários do museu",false);
        var h=search.Hands;
        Check(h.QueryPhrase("horários do museu",true)&&!h.QueryPhrase(line,false)&&
            new[]{"9801","a  b","identificador","a b!","a 4"," a b","a b ","a\nb",new string('a',64)+" b"}
                .All(x=>!h.QueryPhrase(x,true)),"only fully observed plain search phrases share preparation");
        Check(InputPacing.ReleaseAfterEntry(h,120,true,true,null,line)==0&&
            InputPacing.ReleaseAfterEntry(h,120,false,true,null,line)==120&&
            InputPacing.ReleaseAfterEntry(h,120,true,false,null,line)==120,"lookup verification starts only on the final release");
        var motor=new Desktop(default,Pace.Humanized,h);
        using(var precision=motor.TypingTimer(line,true))
            Check(precision!=null&&motor.TypingTimer(line,false)==null&&
                motor.TypingTimer("room 12",true)==null&&motor.TypingTimer("one",true)==null&&
                new Desktop(default,Pace.Robot,h).TypingTimer(line,true)==null,
                "timer precision for an ordinary verified search phrase only");
        search.Trouble(RecoveryCause.Interrupted);
        Check(motor.TypingTimer(line,true)==null,"an interrupted query keeps normal timer resolution");
        Check(!h.QueryPhrase(line,true)&&InputPacing.ReleaseAfterEntry(h,120,true,true,null,line)==120&&
            seeds.All(i=>Schedule(i,line,"Search",interrupted:true).SequenceEqual(Schedule(i,line,"Search",false,true))&&
                Schedule(i,line,"Search",recovered:true).SequenceEqual(Schedule(i,line,"Search",false,false,true))),
            "no prepared lookup after trouble or on a resumed suffix");
        Check(seeds.All(i=>Schedule(i,line,"Search exactly").SequenceEqual(Schedule(i,line,"Search exactly",false)))&&
            seeds.Any(i=>!Schedule(i,line,"Search").SequenceEqual(Schedule(i,line,"Search",false))),
            "ordinary and precision lookups keep distinct timing");
        const string prefix="a few of the old things";
        const string changed="a few of the new things";
        Check(seeds.All(i=>Schedule(i,prefix).Take(12).SequenceEqual(Schedule(i,changed).Take(12))),
            "equal-length substitutions do not require a dictionary or retain a word");
    }
    static void Pointer()
    {
        var room=new Rectangle(880,560,120,80);
        Point from=new(80,90),to=new(930,600);
        HumanInput Hand(int seed,StrokeKind? force=null)=>new(seed){Force=force};
        foreach(var kind in new[]{StrokeKind.Direct,StrokeKind.Sweep,StrokeKind.Correction,StrokeKind.Overshoot}){
            bool exact=true,smooth=true,shaped=true,still=true;
            for(int seed=0;seed<150;seed++){
                var target=kind==StrokeKind.Direct?new Point(from.X+20+seed%60,from.Y+seed%40):to;
                foreach(double stall in new[]{0d,300,2500}){
                    var path=Hand(seed,kind).Pointer(from,target,room:room);
                    var (trail,longest)=Play(path,15.6,stall);
                    exact&=path.Kind==kind&&path.Start==from&&path.End==target&&path.Done&&trail[^1].At==target;
                    smooth&=longest<=70;
                    if(kind==StrokeKind.Overshoot){
                        double along=((path.Segments[0].End.X-from.X)*(double)(to.X-from.X)+(path.Segments[0].End.Y-from.Y)*(double)(to.Y-from.Y))/Far(from,to);
                        shaped&=along>Far(from,to)+2&&room.Contains(path.Segments[0].End)&&Far(path.Segments[0].End,to)<24;
                    }
                    if(kind==StrokeKind.Correction)shaped&=Far(path.Segments[0].End,to) is >=4 and <=34;
                    if(kind is StrokeKind.Overshoot or StrokeKind.Correction)
                        still&=path.Segments.Length==2&&trail.Where(x=>x.Resting&&x.Index==0).All(x=>x.At==path.Segments[0].End)&&trail.Any(x=>x.Index==1);
                    if(kind==StrokeKind.Direct)shaped&=path.Segments.Length==1&&Enumerable.Range(0,41).All(i=>Off(path.At(i/40d),from,target)<=4);
                }
            }
            Check(exact,$"{kind} strokes end exactly on target, also after timer stalls");
            Check(smooth,$"{kind} strokes never jump after a delayed sample");
            Check(shaped,$"{kind} strokes keep their shape");
            Check(still,$"{kind} strokes hold position between segments");
        }
        var kinds=Enumerable.Range(0,600).Select(s=>Hand(s).Pointer(from,to,room:room)).ToArray();
        int Count(StrokeKind k)=>kinds.Count(x=>x.Kind==k);
        Check(Count(StrokeKind.Sweep)>330&&Count(StrokeKind.Overshoot) is >30 and <140&&Count(StrokeKind.Correction) is >30 and <160,
            $"long approaches are mostly plain ({Count(StrokeKind.Sweep)} sweep, {Count(StrokeKind.Correction)} corrected, {Count(StrokeKind.Overshoot)} overshot)");
        Check(Enumerable.Range(0,300).All(s=>Hand(s).Pointer(from,new(130,120),room:room).Kind==StrokeKind.Direct),"short movements are always direct");
        Check(Enumerable.Range(0,600).All(s=>Hand(s,StrokeKind.Overshoot).Pointer(from,to).Kind!=StrokeKind.Overshoot),"no overshoot without a proven control");
        Check(Enumerable.Range(0,600).All(s=>Hand(s,StrokeKind.Overshoot).Pointer(from,to,room:new(920,590,14,14)) is var p&&(p.Kind!=StrokeKind.Overshoot||new Rectangle(920,590,14,14).Contains(p.Segments[0].End))),"overshoot never leaves a small control");
        Check(Enumerable.Range(0,600).All(s=>Hand(s).Pointer(from,to,true,room) is {Segments.Length:1,Kind:StrokeKind.Sweep}),"a drag never corrects or overshoots");
        // Compare shapes on the same journey: where the bow lies, and when the speed peaks.
        var sweeps=Enumerable.Range(0,300).Select(s=>Hand(s,StrokeKind.Sweep).Pointer(from,to)).ToArray();
        double[] bows=[..sweeps.Select(p=>Enumerable.Range(1,39).Select(i=>Side(p.At(i/40d),from,to)).MaxBy(Math.Abs))];
        double[] peaks=[..sweeps.Select(p=>Enumerable.Range(1,60).MaxBy(i=>Far(p.At((i-1)/60d),p.At(i/60d)))/60d)];
        int crossing=sweeps.Count(p=>{var side=Enumerable.Range(1,39).Select(i=>Side(p.At(i/40d),from,to)).ToArray();return side.Max()>2&&side.Min()<-2;});
        Check(bows.Count(b=>b>3)>60&&bows.Count(b=>b<-3)>60&&bows.Max(Math.Abs)<60,$"curvature varies in side and size (up to {bows.Max(Math.Abs):F0} px)");
        Check(crossing is >8 and <120,$"some approaches bend both ways ({crossing} of 300)");
        Check(peaks.Max()-peaks.Min()>.1&&peaks.All(p=>p is >.2 and <.6),$"acceleration varies between strokes (peak at {peaks.Min():P0}-{peaks.Max():P0})");
        Check(sweeps.All(p=>Far(p.At(0),p.At(.05))<20&&Far(p.At(.95),p.At(1))<20),"every approach starts and ends gently");
    }
    static double Side(Point p,Point a,Point b)=>((b.X-a.X)*(double)(p.Y-a.Y)-(b.Y-a.Y)*(double)(p.X-a.X))/Far(a,b);
    static double Off(Point p,Point a,Point b)=>Math.Abs(Side(p,a,b));
    static void Endpoints()
    {
        var control=new Rectangle(400,300,160,40);
        var room=HumanInput.Interior(control)!.Value;
        Check(control.Contains(room)&&room.Left-control.Left>=20&&room.Top-control.Top>=6,"safe interior leaves the border out");
        Check(HumanInput.Interior(new(0,0,10,40))==null&&HumanInput.Interior(new(0,0,900,40))==null&&HumanInput.Interior(new(0,0,90,400))==null&&HumanInput.Interior(Rectangle.Empty)==null,"implausible control sizes have no interior");
        var hand=new HumanInput(12);
        var reach=new Size(28,16);
        Point middle=new(480,320);
        var ends=Enumerable.Range(0,600).Select(_=>hand.Endpoint(middle,room,reach)).ToArray();
        Check(ends.All(p=>room.Contains(p)&&Math.Abs(p.X-middle.X)<=28&&Math.Abs(p.Y-middle.Y)<=16),"endpoints stay inside the control and the compared pixels");
        Check(ends.Distinct().Count()>60,"endpoints vary inside the control");
        Point rim=new(403,302);
        Check(Enumerable.Range(0,100).All(_=>hand.Endpoint(rim,room,reach)==rim),"a point aimed at the edge is never moved");
        var small=HumanInput.Interior(new(100,100,16,12))!.Value;
        Check(Enumerable.Range(0,200).All(_=>small.Contains(hand.Endpoint(new(108,106),small,reach))),"small controls keep their endpoint inside");
    }
    static void Scrolling()
    {
        var hand=new HumanInput(31);
        foreach(int amount in new[]{-1,-2,-3,-5,-8,-10,1,4,9}){
            var plans=Enumerable.Range(0,200).Select(_=>hand.Scroll(amount)).ToArray();
            Check(plans.All(p=>p.Sum(t=>t.Direction)==amount&&p.Length==Math.Abs(amount)),$"scroll {amount} always sends the requested ticks, never the other way");
            Check(plans.All(p=>p[0].Pause==0&&p.Skip(1).All(t=>t.Pause is >=42 and <=820)),$"scroll {amount} pauses are bounded");
        }
        var sixes=Enumerable.Range(0,300).Select(_=>hand.Scroll(-6)).ToArray();
        string Shape(WheelTick[] p)=>string.Concat(p.Select(t=>t.Starts?"|.":"."));
        Check(sixes.Select(Shape).Distinct().Count()>=6,$"burst lengths vary ({sixes.Select(Shape).Distinct().Count()} groupings of six ticks)");
        Check(sixes.All(p=>p.Skip(1).Where(t=>t.Starts).All(t=>t.Pause>=170)),"bursts are separated by a longer pause");
        var longs=Enumerable.Range(0,300).Select(_=>hand.Scroll(-10)).ToArray();
        Check(longs.All(p=>p.Count(t=>t.Pause>430)<=1)&&longs.Count(p=>p.Any(t=>t.Pause>430))>200,"long navigation has at most one longer glance");
        double[] means=[..longs.Select(p=>p.Skip(1).Where(t=>!t.Starts).Average(t=>t.Pause))];
        double within=longs.Average(p=>Spread([..p.Skip(1).Where(t=>!t.Starts).Select(t=>(double)t.Pause)]));
        Check(Spread(means)>6&&within<40,$"one scroll keeps its own finger speed (between {Spread(means):F0} ms, within {within:F0} ms)");
        var points=Enumerable.Range(0,200).Select(_=>hand.ReadingPoint(new(1000,800))).ToArray();
        Check(points.Distinct().Count()>100&&points.All(p=>p.X is >=300 and <=600&&p.Y is >=368 and <=576),"reading position varies within the middle of the page");
        int[] ticks=[..Enumerable.Range(0,200).Select(_=>hand.ReadingTicks(780,125))];
        Check(ticks.All(t=>t*125<780*.87)&&ticks.Distinct().Count()>1&&hand.ReadingTicks(780,0)==5&&hand.ReadingTicks(4000,100)==7,"a reading step varies and leaves overlap");
    }
    static double Spread(double[] x)=>x.Length==0?0:Math.Sqrt(x.Average(v=>Math.Pow(v-x.Average(),2)));
    // Lines of unequal words below a fixed toolbar and beside a fixed panel.
    static Frame Page(int offset,bool repeating=false,int height=760)
    {
        using var picture=new Bitmap(1000,height);
        using(var g=Graphics.FromImage(picture)){
            g.Clear(Color.White);
            var random=new Random(5);
            for(int line=0;line<200;line++){
                int y=90+line*24-offset;
                if(repeating)random=new Random(5);
                for(int x=240;x<900;){
                    int width=random.Next(12,70);
                    if(y>60&&y<height)g.FillRectangle(Brushes.Black,x,y,width,11);
                    x+=width+random.Next(8,22);
                }
            }
            g.FillRectangle(Brushes.SteelBlue,0,0,1000,80);
            g.FillRectangle(Brushes.Gray,0,80,200,height-80);
        }
        return Frame.Encode(picture,1,1,new(0,0,1000,height));
    }
    static void Shifts()
    {
        var start=Page(0);
        foreach(int shift in new[]{40,333,560,640})
            Check(ScrollShift.Measure(start,Page(shift)) is {} m&&Math.Abs(m.Shift-shift)<=1,$"measured page movement of {shift} px");
        Check(ScrollShift.Measure(start,Page(0),section:true)==null&&
            ScrollShift.Measure(Page(0,true),Page(120,true),section:true)==null&&
            ScrollShift.Measure(start,Page(2400),section:true)==null,"section travel excludes unchanged, repeated and unrelated rows");
        Check(ScrollShift.Measure(start,Page(0))==null,"an unmoved page needs no correction");
        Check(ScrollShift.Measure(start,Page(2400))==null,"no shared lines gives no answer");
        Check(ScrollShift.Measure(Page(0,true),Page(120,true))==null,"repeated lines are ambiguous and give no answer");
        Check(ScrollShift.Measure(Page(0,true),Page(120,true),130) is null or {Shift:120}&&ScrollShift.Measure(start,Page(2400),600)==null,"an expected distance never invents a match");
        Check(ScrollShift.Measure(start,Page(333),600) is {Shift:>=332 and <=334},"a clear picture outranks the expected distance");
        Check(ScrollShift.Measure(start,Page(40,height:700))==null,"different views are never compared");
        Check(ScrollShift.Back(new(500,680),5)==0,"enough overlap needs no correction");
        Check(ScrollShift.Back(new(650,680),5)==1&&ScrollShift.Back(new(670,680),13)==2,"skipped lines are taken back in one or two ticks");
        Check(ScrollShift.Back(new(0,680),5)==0&&ScrollShift.Back(new(660,680),1)==0,"no correction without a real step");
        Check(ScrollShift.Measure(start,Page(640)) is {} far&&ScrollShift.Back(far,5)==1,"a measured skip leads to one small correction");
    }
    static void Pacing()
    {
        long time=1000;
        HumanInput Hand(int seed)=>new(seed,()=>time);
        double Mean(Func<HumanInput,int> sample)=>Enumerable.Range(0,400).Average(s=>{time+=60000;return (double)sample(Hand(s));});
        double first=Mean(h=>h.BeforeClick()),next=Mean(h=>{h.BeforeClick();time+=700;return h.BeforeClick();});
        Check(next<first*.8,$"related presses need less orientation ({first:F0} then {next:F0} ms)");
        double begin=Mean(h=>h.TypeStart()),aimed=Mean(h=>{h.BeforeClick();time+=400;return h.TypeStart();}),more=Mean(h=>{h.TypeStart();time+=2000;return h.TypeStart();});
        Check(more<aimed&&aimed<begin*.8,$"entry continues sooner than it starts ({begin:F0}, {aimed:F0} after a click, {more:F0} continued)");
        double late=Mean(h=>{h.TypeStart();time+=60000;return h.TypeStart();});
        Check(late>begin*.85,"a long gap ends the continued entry");
        var view=Page(0);
        // All 1,200 samples use exactly the same static image. Only the
        // hand state varies. Keep a full decode for each path as a cross-check.
        double density=HumanInput.Content(view);
        int Read(HumanInput h,Action<HumanInput> prepare,bool decode){
            prepare(h);
            return decode?h.ReadingMilliseconds(view):h.ReadingTimeForContent(density);
        }
        double AverageRead(Action<HumanInput> prepare){
            int direct=Read(Hand(7),prepare,true);
            Check(direct==Read(Hand(7),prepare,false),"fixed-image and direct reading estimates agree");
            return Mean(h=>Read(h,prepare,false));
        }
        double page=AverageRead(h=>h.Page()),scroll=AverageRead(h=>h.BeforeScroll()),glance=AverageRead(h=>h.BeforeClick());
        Check(glance<scroll&&scroll<page,$"a new page is read, a scrolled one skimmed, an effect only checked ({page:F0}, {scroll:F0}, {glance:F0} ms)");
        // Tempo carries over from one action to the next, and stays bounded.
        List<(double A,double B)> pairs=[];
        bool bounded=true;
        for(int s=0;s<60;s++){
            var h=Hand(s);
            for(int i=0;i<30;i++){double was=h.Tempo;time+=1500;h.BeforeClick();pairs.Add((was,h.Tempo));bounded&=Math.Abs(h.Tempo)<=.28;}
        }
        Check(Correlation(pairs)>.6&&bounded,$"tempo is coherent between actions (r={Correlation(pairs):F2})");
        string words=string.Concat(Enumerable.Repeat("natural typing of plain words ",40));
        List<(double,double)> keys=[];
        for(int s=0;s<20;s++){
            var h=Hand(s);
            double before=0;
            for(int i=1;i<words.Length;i++){
                if(!char.IsLetter(words[i])||!char.IsLetter(words[i-1])){before=0;continue;}
                double gap=Math.Log(h.CharacterGap(words,i));
                if(before>0)keys.Add((before,gap));
                before=gap;
            }
        }
        Check(Correlation(keys)>.3,$"typing speed drifts instead of jumping (r={Correlation(keys):F2})");
        const string line="we will meet at the north gate at noon";
        int[] Sequence(int seed,bool address){
            var h=Hand(seed);
            return [..Enumerable.Range(1,line.Length-1).Select(i=>
                address?h.AddressCharacterGap(line,i):h.CharacterGap(line,i))];
        }
        foreach(bool address in new[]{false,true}){
            var lines=Enumerable.Range(0,200).Select(s=>Sequence(s,address)).ToArray();
            Check(lines.All(gaps=>gaps.Distinct().Count()>10)&&lines[0].SequenceEqual(Sequence(0,address))&&
                lines.Skip(1).All(gaps=>!gaps.SequenceEqual(lines[0])),
                $"variable and reproducible intervals across 200 sessions, address={address}");
        }
        double[] planned=[..Enumerable.Range(0,400).Select(seed=>Sequence(seed,false).Average())];
        double center=planned.Order().ElementAt(planned.Length/2);
        Check(center is >=88 and <=118&&planned.Max()-planned.Min()>30,
            $"fluent sample retains session variation at {center:F1} ms median planned gap before input delivery");
        double GapFor(string goal,string input,int at,bool recover=false)=>
            Enumerable.Range(0,320).Average(seed=>{
                var session=new SessionBehavior(seed);
                session.Begin(goal,false);
                if(recover)session.Trouble(RecoveryCause.Interrupted);
                return session.Hands.CharacterGap(input,at);
            });
        var interior=GapFor("Copy this","library",3);
        var startWord=GapFor("Copy this","a library",2);
        var startClause=GapFor("Copy this","yes, library",5);
        Check(interior<startWord*.8&&startWord<startClause*.8,
            $"copy timing distinguishes word interior, word start and clause ({interior:F0}, {startWord:F0}, {startClause:F0} ms)");
        Check(GapFor("Draft this","a library",2)>startWord&&GapFor("Copy this","a to",2)<startWord,
            "more preparation when composing and less for short connectors");
        Check(GapFor("Copy this","library",3,true)>interior&&GapFor("Edit this","library",3)>interior,
            "fluent bursts do not speed up recovery or exact edits");
        var fast=Hand(3);
        Check(Enumerable.Range(1,words.Length-1).All(i=>fast.CharacterGap(words,i) is >=45 and <=820)&&
            Enumerable.Range(1,60).All(i=>fast.AddressCharacterGap("https://example.org/a-long/path_with/many.parts/inside/of-it/x",i) is >=40 and <=560),"typing pauses are bounded");
        var pause=Hand(9);
        VisualAction click=new("click",X:1,Y:1),type=new("type","a"),wheel=new("scroll",X:1,Y:1,Amount:-3);
        Check(Enumerable.Range(0,300).All(_=>pause.AfterAction(wheel) is >=320 and <=700&&pause.AfterAction(click) is >=120 and <=320&&pause.AfterAction(click,type) is >=120 and <=420),"screen settling time is kept and not inflated");
        var a=Hand(77);var b=Hand(77);
        Check(Enumerable.Range(0,50).All(_=>a.BeforeClick()==b.BeforeClick()&&a.TypeStart()==b.TypeStart()),"seeded pacing is reproducible");
        for(int s=0;s<20;s++){
            var h=Hand(s);
            for(int i=0;i<40;i++)bounded&=h.ButtonHold() is >=48 and <=142&&h.KeyHold() is >=38 and <=128&&h.ModifierLead() is >=22 and <=70&&h.ModifierLag() is >=8 and <=26;
        }
        Check(bounded,"holds stay within their limits at every tempo");
    }
    // Time follows from distance and control size alone, so it can be stated exactly.
    static void Travel()
    {
        Point from=new(0,0);
        double Ms(int distance,Rectangle? room=null)=>new HumanInput(4){Force=StrokeKind.Sweep}.Pointer(from,new(distance,0),room:room).Milliseconds;
        Rectangle Box(int distance,int size)=>new(distance-size/2,-size/2,size,size);
        int[] far=[60,120,240,480,900,1800,3000];
        Check(far.Zip(far.Skip(1)).All(x=>Ms(x.First)<Ms(x.Second)&&(x.Second>900||Ms(x.First)/x.First>Ms(x.Second)/x.Second)),"longer moves take longer in total and less per pixel, up to the speed limit");
        Check(Ms(900) is >600 and <720&&Ms(1800) is <1250,$"long moves are quick ({Ms(900):F0} ms for 900 px, {Ms(1800):F0} ms for 1800 px)");
        Check(Ms(600,Box(600,10))>Ms(600,Box(600,24))&&Ms(600,Box(600,24))>Ms(600,Box(600,60))&&Ms(600,Box(600,60))==Ms(600)&&Ms(600,Box(600,6))-Ms(600)<=110,"small controls get a little more time, up to a limit");
        Check(Enumerable.Range(0,50).Select(s=>new HumanInput(s){Force=StrokeKind.Sweep}.Pointer(from,new(400,0)).Milliseconds).Distinct().Count()==1,"the same journey always takes the same time");
        foreach(var distance in new[]{80,400,900,1800,3000}){
            bool controlled=true;
            for(int seed=0;seed<200;seed++){
                var session=new SessionBehavior(seed);
                var path=session.Hands.Pointer(from,new(distance,0));
                var (_,longest)=Play(path,15.6,300);
                controlled&=longest<=36&&path.Done&&path.End==new Point(distance,0);
            }
            Check(controlled,$"session stops on target with bounded steps under stalls at {distance} px");
        }
        Check(Math.Abs(HumanInput.Travel(109)-HumanInput.Travel(111))<3,"no sudden change between short and long moves");
    }
    static void Reading()
    {
        using var empty=new Bitmap(1000,760);
        using(var g=Graphics.FromImage(empty))g.Clear(Color.White);
        using var some=new Bitmap(empty);
        using(var g=Graphics.FromImage(some))using(var font=new Font("Segoe UI",12))
            for(int line=0;line<5;line++)g.DrawString("A short note with only a few lines of text on it.",font,Brushes.Black,60,120+line*24);
        Frame Of(Bitmap b)=>Frame.Encode(b,1,1,new(0,0,1000,760));
        int Ms(Frame f){var h=new HumanInput(2);h.Page();return h.ReadingMilliseconds(f);}
        int none=Ms(Of(empty)),few=Ms(Of(some)),full=Ms(Page(0));
        Check(none<=320&&few>none&&full>few*2&&full<=2600,$"the pause follows the amount on screen ({none}, {few}, {full} ms)");
        Check(Ms(Page(0))==full,"the same page always gives the same pause");
    }
    static void Settling()
    {
        Check(!VideoFeed.Still([],1000,5000,250),"a page that never changed is not taken as ready");
        Check(!VideoFeed.Still([900],1000,5000,250),"movement from before the input does not count");
        Check(!VideoFeed.Still([1100,1300],1000,1500,250)&&VideoFeed.Still([1100,1300],1000,1550,250),"a page is ready once it changed and then stayed still");
    }
    static double Correlation(List<(double A,double B)> x)
    {
        double a=x.Average(v=>v.A),b=x.Average(v=>v.B);
        return x.Sum(v=>(v.A-a)*(v.B-b))/Math.Sqrt(x.Sum(v=>Math.Pow(v.A-a,2))*x.Sum(v=>Math.Pow(v.B-b,2)));
    }
    static void Layouts()
    {
        var installed=InputLanguage.InstalledInputLanguages.Cast<InputLanguage>().ToArray();
        string everything=string.Concat(Enumerable.Range(32,0x2100).Select(i=>(char)i).Where(c=>!char.IsSurrogate(c)));
        foreach(var language in installed){
            nint layout=language.Handle;
            if(KeyLayout.Composes(layout)){
                Check(everything.All(c=>KeyLayout.Find(c,layout,false)==null),"input methods always receive Unicode "+language.Culture.Name);
                continue;
            }
            string name=language.LayoutName;
            var keys=everything.Select(c=>KeyLayout.Find(c,layout,false)).ToArray();
            Check(keys.All(k=>k==null||k.Scan!=0&&k.Key is not (0 or 27 or (>=0x60 and <=0x6f))&&k.Held.All(h=>h is KeyLayout.Shift or KeyLayout.AltGr)),$"{keys.Count(k=>k!=null)} characters have a safe key on {name}");
            // One key press must never stand for two characters.
            Check(everything.Zip(keys).Where(x=>x.Second!=null).GroupBy(x=>(x.Second!.Key,string.Join("+",x.Second.Held))).All(g=>g.Count()==1),"every key press stands for one character on "+name);
            Check("abcxyzABCXYZ0123456789 ".All(c=>KeyLayout.Find(c,layout,false)!=null&&KeyLayout.Find(c,layout,true)!=null)||language.Culture.TextInfo.IsRightToLeft||language.Culture.Name.StartsWith("ru"),"letters and digits use real keys on "+name);
            Check("abcxyzABCXYZ".All(c=>KeyLayout.Find(c,layout,false) is not {} off||KeyLayout.Find(c,layout,true) is not {} on||off.Key==on.Key&&off.Held.Contains(KeyLayout.Shift)!=on.Held.Contains(KeyLayout.Shift)),"Caps Lock is compensated on "+name);
            Check("\n\t\u001b\u200b\ud83d\ude00中→".All(c=>KeyLayout.Find(c,layout,false)==null),"controls, surrogates and foreign text use Unicode on "+name);
        }
        nint Layout(int id)=>installed.FirstOrDefault(l=>((long)l.Handle>>16&0xffff)==id)?.Handle??0;
        if(Layout(0x0409) is not 0 and var us){
            Check(KeyLayout.Find('a',us,false) is {Key:65,Scan:0x1e,Held.Length:0}&&KeyLayout.Find('A',us,false) is {Key:65,Scan:0x1e,Held:[KeyLayout.Shift]},"US letter keys");
            Check(KeyLayout.Find('@',us,false) is {Key:50,Scan:3,Held:[KeyLayout.Shift]}&&KeyLayout.Find('?',us,false) is {Key:0xBF,Held:[KeyLayout.Shift]},"US shifted symbols");
            Check(KeyLayout.Find('@',us,true) is {Held:[KeyLayout.Shift]},"Caps Lock does not change US symbols");
            Check("áçñ€".All(c=>KeyLayout.Find(c,us,false)==null),"accents fall back to Unicode on US");
        }else Console.WriteLine("SKIP  US layout is not installed");
        if(Layout(0x0416) is not 0 and var br||(br=installed.FirstOrDefault(l=>l.LayoutName.Contains("ABNT2"))?.Handle??0)!=0){
            Check(KeyLayout.Find('ç',br,false) is {Held.Length:0}&&KeyLayout.Find('Ç',br,false) is {Held:[KeyLayout.Shift]},"ABNT2 has its own cedilla key");
            Check("~´^`¨".All(c=>KeyLayout.Find(c,br,false)==null)&&"ãéêà".All(c=>KeyLayout.Find(c,br,false)==null),"dead keys and composed accents use Unicode on ABNT2");
            Check(KeyLayout.Find('²',br,false) is {Held:[KeyLayout.AltGr]},"AltGr characters use AltGr on ABNT2");
        }else Console.WriteLine("SKIP  ABNT2 layout is not installed");
        Check(KeyLayout.Composes(0x04110411)&&KeyLayout.Composes(0x08040804)&&KeyLayout.Composes(0x04120412)&&KeyLayout.Composes(0),"composing or unknown layouts use Unicode");
    }
}
