using DeskPilot;
using static Checks;
using Line=DeskPilot.TaskCadence.Phrase;

static class TaskCadenceChecks{
    internal static void Run(){
        long now=0;
        var state=new SessionBehavior(92,()=>now);
        state.Begin("Read and summarize the page",false,1800);
        var target=state.Target!;
        Check(target!=null&&state.RoutineScale==1,"target starts at customary pace");
        int Duration(params Line[] lines)=>target!.Duration(lines,312,.5,false);
        Check(Duration(new(1,10),new(2,10),new(3,10))==7563,"prose uses estimated reading rate");
        Check(Duration(new(1,10),new(2,10),new(3,10))==312,"same page only a glance");
        Check(Duration(new(2,10),new(3,10),new(4,10),new(5,10))==5042,"count newly exposed lines once");
        Check(Duration(new(1,10),new(2,10))==312&&target!.NewWords==50,"returning to an earlier paragraph");
        Check(Duration(new(6,10),new(6,10))==5042&&Duration(new(6,10),new(6,10))==312,"repeated lines preserve multiplicity");
        Check(Duration(new(7,2),new(8,4))==312&&target!.Duration(null,312,.5,false)==312&&target.Fallbacks==1,
            "short labels and missing recognizer fall back to existing glance");
        now=1800000;
        Check(Math.Abs(state.RoutineScale-.93)<.00001&&Duration(new Line(9,20))==4000,"target cannot eliminate reading");
        state.Trouble(RecoveryCause.Layout);
        Check(state.RoutineScale==1,"no catch-up under uncertainty");
        state.Begin("Type exactly the required value",false,30);
        now+=34000;
        Check(state.RoutineScale==1,"exact work keeps motor timing");
        state.Begin("Read the paper",false);
        Check(state.Target==null&&state.RoutineScale==1,"natural pace forgets target and reading history");
        state.Begin("Compare the two reports",false,300);
        var comparison=state.Target!;
        int comparisonMs=comparison.Duration([new(23,40)],250,.5,false);
        Check(comparisonMs==12303&&comparison.Duration([new(23,40)],250,.5,false)==250,
            "comparison cost applies once for new evidence");
        Check(comparison.Plan([new(24,35)],250,.5,true).Milliseconds==12000,
            "cautious comparison stays within reading limits");
        state.Begin("Compare the two reports",true,300);
        Check(state.Target!.Duration([new(23,40)],250,.5,false)==comparisonMs,
            "resume rechecks comparison evidence without losing intent");
        state.Begin("Read a notice",false,300);
        Check(state.Target!.Duration([new(23,40)],250,.5,false)==10084,
            "ordinary prose keeps its own rate after a comparison");
        Check(state.Target.Forecast(true)==null&&comparison.Forecast(false)==null,"no forecast for study or counted wheel inputs");
        var view=new Frame(1,17,new(0,0,640,320),new(640,320),[]);
        const string wheel="""[{"op":"scroll","amount":-5,"x":76,"y":100}]""";
        const string pair="""[{"op":"scroll","amount":-5,"x":76,"y":100,"readAhead":true}]""";
        var tight=new TaskCadence(15,()=>now,AttentionTask.Compare);
        int Reserve(string raw,double ms=1600,bool allow=false){
            var next=tight.Forecast(true)!;
            next.Report(raw,view,allow,ms);
            return next.Decision.GetAwaiter().GetResult().Reserve;
        }
        Check(Reserve(wheel)==5300&&Reserve(wheel,0)==4000&&Reserve(wheel,9000)==6500,
            "the review estimate bounds provider latency");
        Check(Reserve(pair)==0&&Reserve(pair,1600,true)==5300,"paired scroll requires the current offer");
        Check(Reserve(wheel.Replace("76","640"))==0&&Reserve(wheel.Replace("-5","0"))==0,
            "out of bounds and empty gestures cannot shorten a read");
        Check(Reserve(wheel[..^1])==0&&Reserve(wheel[..^1]+","+wheel[1..])==0&&Reserve(wheel,double.NaN)==0&&
            Reserve("""[{"op":"done","value":"scroll"}]""")==0,"incomplete, mixed and non-wheel replies keep the ordinary read");
        const string click="""[{"op":"click","x":300,"y":200}]""";
        TaskCadence.NextView.Cue Press(string raw,Point? cursor,double ms=2000){
            var next=tight.Forecast(true)!;
            next.Report(raw,view,false,ms,cursor);
            return next.Decision.Result;
        }
        var far=Press(click,new(0,0));
        Check(far.Click&&!far.Continuing&&far.Reserve>Press(click,new(300,200)).Reserve&&
            Press(click,new(300,200)).Reserve==4650,"reserve a distance-dependent journey and two decisions, without adding a page");
        Check(Press(click,new(300,200),0).Reserve==3650&&Press(click,new(300,200),50000).Reserve==6650,
            "bounded click forecast under very fast or stalled planning");
        foreach(var invalid in new[]{click.Replace("300","640"),click.Replace("200","-1"),click.Replace("click","doubleClick"),
            click.Replace("click","rightClick"),click.Replace("200","200,\"readAhead\":true"),click[..^1]+","+click[1..],
            click[..^2],"""[{"op":"done","value":"click"}]"""})
            Check(Press(invalid,Point.Empty)==default,"invalid, compound or navigation clicks get no reserve");
        Check(Press(click,null)==default&&Press(click,Point.Empty,double.NaN)==default,"no click forecast without valid timing and cursor");
        var selection=tight.Plan([new(143,40)],500,.5,false,15000);
        Check(tight.Budget(selection,15000,far.Reserve,500,false,false,true)==15000-far.Reserve&&
            tight.Budget(selection,30000,far.Reserve,500,false,false,true)==selection.Nominal&&
            tight.Budget(selection,8000,far.Reserve,500,false,false,true)==8000&&tight.NewWords==0,
            "selection reserves review once without predicting more text, delaying a short task or crediting words");
        foreach(var intent in new[]{AttentionTask.Study,AttentionTask.Compare}){
            foreach(bool careful in new[]{false,true}){
                var timer=new TaskCadence(30,()=>now,intent);
                int prior=0;
                for(int ms=0;ms<=30000;ms+=100){
                    var e=timer.Plan([new(201,50)],500,.5,careful,ms);
                    if(e.Milliseconds<prior||e.Milliseconds>e.Nominal||e.Milliseconds<(careful?13636:10000))
                        throw new InvalidOperationException("Less time must never slow a passage down");
                    prior=e.Milliseconds;
                }
                Check(prior>0,"monotonic timing across slack, tight and expired targets");
            }
        }
        var one=tight.Plan([new(32,34)],900,.5,false);
        Check(tight.Budget(one,15000,5300,900,false)==6800&&tight.Budget(one,15000,0,900,false)==one.Milliseconds,
            "a second passage shares the budget without exceeding 300 words per minute");
        Check(tight.Budget(tight.Plan([new(32,34)],900,.5,true),15000,6500,900,true)==9273,
            "careful comparison keeps its lower speed limit");
        Check(tight.Budget(one,30000,5300,900,false)==one.Nominal&&tight.ReadViews==0,
            "roomy target preserves normal effort and planning does not credit a view");
        Check(tight.Budget(tight.Plan(null,520,.5,false),15000,6500,520,false)==520,
            "unavailable text retains its scan");
        int last=0;
        for(int ms=0;ms<=60000;ms+=250){
            var e=tight.Plan([new(32,34)],900,.5,false,ms);
            int cost=tight.Budget(e,ms,5300,900,false);
            if(cost<last||cost<6800||cost>e.Nominal)throw new InvalidOperationException("Nonmonotonic first scroll");
            last=cost;
        }
        Check(last==one.Nominal,"increasing the target never speeds up a forecasted passage");
        tight.Duration([new(32,34)],900,.5,false);
        var second=tight.Plan([new(33,35)],900,.5,false);
        Check(tight.Budget(second,14000,5300,900,false)==8700,"follow-up reserves the review without halving the budget again");
        Check(tight.Budget(tight.Plan([new(32,34)],340,.5,false),500,5300,340,false)==340,"return to a reviewed frame keeps the glance");
        Check(tight.Plan([new(35,55)],900,.5,false,12500).Milliseconds==11200,
            "recognition time is included once from the start of the view");
        bool Continuing(string raw,int previous){
            var cue=tight.Forecast(true,previous)!;
            cue.Report(raw,view,false,1600);
            return cue.Decision.Result.Continuing;
        }
        Check(Continuing(wheel,-1)&&!Continuing(wheel,1)&&!Continuing(wheel,0)&&
            !Continuing(wheel.Replace("-5","-1"),-1),"only sustained scrolling suggests additional material");
        Check(tight.Budget(second,14000,5300,900,false,true)==7000,"continued progress reserves another passage");
        Check(tight.Budget(second,60000,5300,900,false,true)==second.Nominal,"no hurry when future passages fit");
        Check(TaskCadence.ComparisonSize("Compare all three bike rentals for five riders")==3&&
            TaskCadence.ComparisonSize("Compare as três opções para oito pessoas")==3&&
            TaskCadence.ComparisonSize("Compare the FOUR membership plans")==4&&
            TaskCadence.ComparisonSize("Leia todos os 5 relatórios")==5&&
            TaskCadence.ComparisonSize("Compare seis propostas")==6,"explicit comparison size in either language");
        foreach(var request in new[]{"Compare both options for five people","Compare 4 hours of work",
            "Compare the two offers. Click three buttons","Compare 30 plans","Compare five dollars per option",
            "Compare three times","Compare four people at six venues","Compare six-month plans","Read 3.5 reports"})
            Check(TaskCadence.ComparisonSize(request)==0,"unrelated numbers do not change reading time");
        TaskCadence Start(string request,bool resume=false){
            state.Begin(request,resume,30);
            return state.Target!;
        }
        static int First(TaskCadence t,int ms=30000,bool careful=false){
            var e=t.Plan([new(51,30)],780,.5,careful,ms);
            return t.Budget(e,ms,6500,780,careful);
        }
        var standard=Start("Compare the options.");
        var three=Start("Compare as três opções");
        var four=Start("Compare these 4 plans");
        int Refresh(TaskCadence t,int direction=0,string raw="""[{"op":"see"}]"""){
            var next=t.Forecast(true,direction)!;
            next.Report(raw,view,false,2100);
            return next.Decision.Result.Reserve;
        }
        Check(Refresh(four)==8400&&Refresh(standard)==0&&Refresh(three,1)==0,
            "budget the extra decision only on an explicit initial comparison refresh");
        Check(Refresh(three,0,"""[{"op":"done","value":"see"}]""")==0&&
            Refresh(four,0,"""[{"op":"see"},{"op":"scroll"}]""")==0,
            "quoted and mixed refreshes do not forecast more views");
        Check(First(standard)>First(three)&&First(three)==6028&&First(four)==6000,
            "a short deadline shares time with additional options without skipping text");
        Check(First(four,30000,true)==8182&&First(four,600000)==First(standard,600000),
            "careful reading and unconstrained comparison preserve their rate");
        Check(First(Start("Compare these 4 plans",true))==First(standard)&&
            First(Start("Compare 3 plans and scroll exactly 4 ticks"))==First(standard),
            "no item forecast on resume or counted wheel delivery");
        Check(First(four)==6000&&four.ReadViews==0&&four.NewWords==0,
            "budgeting alone never counts a passage as read");
        four.Duration([new(52,30)],780,.5,false);
        Check(Refresh(four)==0,"later refreshes do not predict additional options");
        var another=four.Plan([new(53,30)],780,.5,false,30000);
        Check(four.Budget(another,30000,6500,780,false,true)==First(three)&&
            four.Budget(another,30000,6500,780,false)==another.Nominal,
            "completed views spend one share only on sustained movement");
        Check(four.Budget(another,30000,0,780,false,true)==another.Milliseconds,
            "no reserve without a valid forecast");
        for(int size=3;size<=6;size++){
            var measured=Start($"Compare {size} offers");
            int previous=0;
            for(int ms=0;ms<=120000;ms+=125){
                int cost=First(measured,ms);
                if(cost<previous||cost<6000||cost>another.Nominal)
                    throw new InvalidOperationException("Invalid multi-item forecast");
                previous=cost;
            }
            Check(previous==another.Nominal,"roomy comparisons keep customary pace");
        }
        var brief=new TaskCadence(15,()=>now);
        Check(brief.Duration([new(20,55)],300,.5,false)==13700,"reserve time for rechecking a short reading task");
        Check(brief.Duration([new(21,15)],300,.5,false)<4000,"never fill a long gap for short content");
        now+=20000;
        Check(brief.Duration([new(22,50)],300,.5,true)>13000,"careful reading stays bounded after target");
        static Line[] Windows(int start,int length)=>Enumerable.Range(start,length-4)
            .Select(i=>new Line((ulong)i,5,i==start?0:4)).ToArray();
        var scroll=new TaskCadence(60,()=>now);
        var first=Windows(10,40);
        Check(scroll.Plan(first,220,.5,false).Words==40&&scroll.NewWords==0,"uncompleted reading does not mark a view read");
        scroll.Duration(first,220,.5,false);
        Check(scroll.Plan(Windows(23,42),220,.5,false).Words==15,"credit shared phrases but count new suffix exactly");
        Check(scroll.Plan(Windows(12,33),220,.5,false).Words==0,"partial revisit on a smaller page");
        Check(scroll.Plan([..first,..first],220,.5,false).Words==40,"second copy is new even if every phrase repeats");
        var revised=first.ToArray();
        for(int i=10;i<30;i++)revised[i]=revised[i] with{Id=(ulong)(700+i)};
        Check(scroll.Plan(revised,220,.5,false).Words==16,"count only the changed middle of a passage");
        Check(scroll.Plan([new(99,5,4)],220,.5,false).Milliseconds==220,"malformed overlap cannot invent a read");
        scroll.Forget();
        Check(scroll.Plan(first,220,.5,false).Words==40,"release phrase history at task end");
        long virtualTime=0;
        var simulation=new TaskCadence(1800,()=>virtualTime);
        for(int i=1;i<=30;i++){
            var lines=Enumerable.Range(0,17).Select(j=>new Line((ulong)(i*100+j),14)).ToArray();
            virtualTime+=Math.Max(1600,simulation.Duration(lines,1200,.5,false));
        }
        Check(simulation.NewWords==7140&&virtualTime is >=1798000 and <=1800000,
            "thirty minutes of modeled reading on a virtual clock");
        Check(Start("Read this 6,800-word report and summarize it").SourceWords==6800&&
            Start("Leia o relatório de 6.800 palavras e resuma").SourceWords==6800&&
            Start("Please read the entire 90-word article").SourceWords==90&&
            Start("Leia este texto de 120 palavras").SourceWords==120,"explicit English and Portuguese source lengths");
        foreach(var request in new[]{"Summarize the page in a 500-word essay","Read this 8-word report","Read this 1.200-word paper",
            "Leia o texto de 1,200 palavras","Read the first 600 words","Read 6800-word reports","Read this 6800-word paper but skip the last section",
            "Leia este texto de 80 palavras apenas até a metade","Read this 30000-word essay","Read this 150-word article and compare the options"})
            Check(Start(request).SourceWords==0,"ignore unrelated or ambiguous lengths");
        Check(Start("Read this 100-word report",true).SourceWords==0,"resume does not assume the entire source remains");
        var paced=Start("Read this 100-word report");
        var portion=new Line[]{new(2001,50)};
        Check(paced.Duration(portion,400,.5,false)==14000&&paced.Duration(portion,400,.5,false)==400&&paced.NewWords==50,
            "one share per new passage, no credit for a repeated view");
        now+=17000;
        Check(paced.Plan([new(2002,50)],400,.5,false).Milliseconds==11000,"a real transition spends the budget");
        now+=7000;
        Check(paced.Plan([new(2002,50)],400,.5,false).Milliseconds==10000&&
            paced.Plan([new(2002,50)],400,.5,true).Milliseconds==13636,"bound catch up for routine and cautious reading");
        var loose=Start("Read this 40-word article");
        Check(loose.Duration([new(2003,40)],300,.5,false)==12308,"short text cannot absorb unlimited time");
        var unavailable=Start("Read this 100-word article");
        unavailable.Duration(null,300,.5,false);
        Check(unavailable.Duration(portion,300,.5,false)==12605,"missing recognition drops the length forecast");
        Check(Start("Read this 40-word article").Duration(portion,300,.5,false)==12605,"fall back when new text exceeds the stated length");
        int ForecastCost(double delay,bool first){
            var n=tight.Forecast(true,0,first)!;
            n.Report(click,view,false,delay,new(300,200));
            return n.Decision.Result.Reserve;
        }
        Check(ForecastCost(3000,true)==5650&&ForecastCost(3000,false)==6650&&ForecastCost(4500,true)==6650&&
            ForecastCost(1800,true)==ForecastCost(1800,false),"startup cost is discounted only on the first ordinary Terra decision");
        foreach(int count in new[]{6000,6800,7800}){
            long simulated=0;
            var work=new TaskCadence(1800,()=>simulated,AttentionTask.Study,$"Read the {count}-word report");
            for(int i=0;i<40;i++){
                int per=count/40;
                var page=Enumerable.Range(0,5).Select(j=>new Line((ulong)(i*10+j),per/5)).ToArray();
                int delay=work.Duration(page,720,.5,false);
                if(delay<per*200||delay>Math.Ceiling(per*60000d/195))throw new InvalidOperationException("Reading rate out of range");
                simulated+=Math.Max(delay,i==15?57000:2100);
                if(i<39)simulated+=720+i%4*120;
            }
            simulated+=2000;
            Check(Math.Abs(simulated-1800000)<1000&&work.NewWords==count&&work.ReadViews==40,
                "pace a half-hour full read across 40 views with transitions and a model stall");
        }
        using var cancel=new CancellationTokenSource();
        cancel.Cancel();
        bool stopped=false;
        try{brief.Measure(null!,cancel.Token).GetAwaiter().GetResult();}
        catch(OperationCanceledException){stopped=true;}
        Check(stopped,"cancellation prevents local recognition");
    }
}
