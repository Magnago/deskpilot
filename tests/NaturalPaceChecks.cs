using DeskPilot;
using System.Diagnostics;
using static Checks;
using Line=DeskPilot.TaskCadence.Phrase;

static class NaturalPaceChecks
{
    static Frame Page(int words){
        using var b=new Bitmap(1100,700);
        using var g=Graphics.FromImage(b);
        g.Clear(Color.White);
        using var f=new Font("Segoe UI",20,FontStyle.Regular,GraphicsUnit.Pixel);
        string[] list="water moves through greenhouse beds while sensors near the roots give clear readings after warm afternoons".Split(' ');
        for(int i=0,y=120;i<words;i+=10,y+=30)
            g.DrawString(string.Join(' ',Enumerable.Range(i,Math.Min(10,words-i)).Select(n=>list[(n*7+n/15)%list.Length])),f,Brushes.Black,60,y);
        return Frame.Encode(b,1,1,new(0,0,b.Width,b.Height));
    }
    internal static async Task Run(){
        long now=0;
        var s=new SessionBehavior(41,()=>now);
        s.Begin("Read the report",false);
        Check(s.Target==null,"natural reading is opt in");
        s.Begin("Type this sentence",false,natural:true);
        Check(s.Target==null,"typing gets no reading pace");
        s.Begin("Complete the review using the guidelines",false,natural:true);
        Check(s.Target==null&&s.InspectScroll,"interactive review checks scroll progress without timing every visible pane");
        foreach(var goal in new[]{"Read the final totals and add them","Calculate the amount on this page",
            "Read only the heading in this report","Leia o valor final","Find a report and read only the date"}){
            s.Begin(goal,false,natural:true);
            Check(s.Target==null,"targeted lookup has no whole-screen timer");
        }
        foreach(var goal in new[]{"Please read the entire document","Leia todo o relatório","Summarize this article",
            "Read the 1200-word report and type a summary","Read both passages and compare the results"}){
            s.Begin(goal,false,natural:true);
            Check(s.Target is {Natural:true},"explicit document reading keeps its own pace");
        }
        Check(new TaskForecast("Read the total. Ignore the optional appendix.").Reading==null,
            "excluded material does not trigger a second OCR-driven decision");
        s.Begin("Open the calculator",false,natural:true);
        Check(s.Target==null,"plain navigation gets no reading pace");
        s.Begin("Read the report",false,natural:true);
        var t=s.Target!;
        now=5000000;
        Check(s.RoutineScale==1,"natural pace never hurries the hands");
        double total=0;const int views=300;
        for(int i=0;i<views;i++)total+=t.Plan([new((ulong)i+1,80),new((ulong)i+9000,80)],400,.5,false).Milliseconds;
        double wpm=views*160/(total/60000);
        Check(wpm is >228 and <248,$"average rate is a plausible reading speed, {wpm:F0} words per minute");
        Check(t.Plan([new(1,80)],400,.5,false).Milliseconds>15000,"no upper hurry from a missing target");
        t.Duration([new(1,80)],400,.5,false);
        Check(t.Plan([new(1,80)],400,.5,false).Milliseconds==400,"text already read only gets a glance");
        s.Begin("Read the report",true,natural:true);
        Check(ReferenceEquals(s.Target,t),"resume keeps what was read");
        s.Begin("Read another report",false,natural:true);
        Check(!ReferenceEquals(s.Target,t),"a new request starts fresh");

        var owner=new WindowContext(5,6,7,8,null);
        ReadingExtent.Position At(double percent,int direction)=>new(owner,new(0,0,1000,800),
            new("p",new(0,0,1000,800),percent){ViewSize=20},direction);
        var c1=TaskCadence.AtNaturalPace(()=>0,AttentionTask.Study,"");
        c1.Duration([new(1,80),new(2,80),new(3,40)],400,.5,false,At(0,0));
        // Half a screen further. Only the last of three equal parts is new wording.
        Line[] later=[new(2,80),new(3,40),new(1,40),new(4,40)];
        Check(c1.Plan(later,400,.5,false,position:At(12.5,-1)).Words==100&&c1.Plan(later,400,.5,false).Words<100,
            "measured travel counts repeated wording in new content");
        const string wheel="""[{"op":"scroll","amount":-5,"x":76,"y":100}]""";
        TaskCadence.Outlook See(string raw,AttentionTask task=AttentionTask.Study,double model=0)=>t.Foresee(raw,"Copy: one two",task,model,7);
        Check(See(wheel).GlideShare is >.6 and <.7&&See(wheel.Replace("-5","5"))==default&&See(wheel[..^1])==default,
            "only a downward scroll spreads the reading");
        string essay="""[{"op":"type","value":"The report shows that water moves faster in warm soil and that sensors near roots are reliable"}]""";
        Check(See(essay).ThinkMs is >4000 and <12000&&See(essay,AttentionTask.Transcribe)==default&&See(essay,model:60000).ThinkMs==0,
            "original wording takes thought, counting model time once");
        Check(See("""[{"op":"type","value":"42"}]""")==default,"short values need no composition");

        var page=Page(60);
        t=TaskCadence.AtNaturalPace(()=>0,AttentionTask.Study,"");
        var clock=Stopwatch.StartNew();
        double said=0;
        await t.ReadNaturally(page,300,.5,false,default,Task.FromResult(new TaskCadence.Outlook(.7,0)),null,(_,x)=>said=x);
        double still=clock.Elapsed.TotalSeconds;
        Check(t.NewWords is >50 and <70&&said is >11 and <20&&Math.Abs(still+t.Owed/1000-said)<.4&&t.Owed/1000>said*.6,
            $"part of the passage is left for the scroll, {still:F1} of {said:F1} s");
        double owed=t.Owed,waited=0;int net=0,calls=0;
        var glide=t.Glide(-8)!;
        await Desktop.DeliverWheel(s.Hands,-8,null,1,()=>Task.FromResult<Desktop.Pane?>(null),n=>{net+=n;calls++;},
            ms=>{waited+=ms;return Task.CompletedTask;},default,glide:glide);
        Check(net==-8&&calls>=8&&waited>owed*.6&&Math.Abs(glide.SpentMs+t.Owed-owed)<2&&t.Owed>0,
            "small steps deliver the exact amount and the remainder stays owed");
        for(int i=0;i<200;i++){
            var c=TaskCadence.AtNaturalPace(()=>0,AttentionTask.Study,"");
            using var life=new CancellationTokenSource();
            try{await c.ReadNaturally(page,300,.5,false,life.Token,Task.FromCanceled<TaskCadence.Outlook>(new(true)));}
            catch(OperationCanceledException){Check(c.NewWords==0&&c.Owed==0,"a failed decision leaves the passage unread");break;}
        }

        var stuck=new TaskCompletionSource();
        Check(!await VideoFeed.Finished(stuck.Task,TimeSpan.FromMilliseconds(40)),"a capture that never ends does not hold up the task");
        Check(await VideoFeed.Finished(Task.CompletedTask,TimeSpan.FromSeconds(2))&&await VideoFeed.Finished(Task.FromCanceled(new(true)),null),
            "an ordinary capture still closes completely");
        var unlimited=VideoFeed.Finished(stuck.Task,null);
        await Task.Delay(60);Check(!unlimited.IsCompleted,"without a limit the earlier wait is unchanged");
        stuck.SetResult();Check(await unlimited,"and it ends with the capture");

        double at=0;
        var f=new TaskForecast("Read the 6800-word report and summarize it",()=>at,Provider.TerraFast);
        Check(f.InitialSeconds is >1680 and <2160,$"a 6800-word report is forecast at {f.InitialSeconds/60:F0} minutes");
        var w=new TaskForecast("Read the 6800-word report and type a summary of about 40 words",()=>at,Provider.TerraFast);
        Check(w.InitialSeconds-f.InitialSeconds is >50 and <85,"composing the requested summary is part of the forecast");
        var g=new TaskForecast("Read the full report",()=>at,Provider.TerraFast);
        Check(g.Caption=="Estimating…"&&g.Summary.Contains("initial unknown"),"unknown reading scope has no misleading startup countdown");
        Check(f.Caption.EndsWith(" left"),"declared length has a first estimate");
        var work=new TaskForecast("Read both reports",()=>at,Provider.TerraFast);
        work.Viewed(52,53,null);
        Check(work.Caption.EndsWith(" known"),"a single view is only known work");
        var note=TaskCadence.ReadingNote(new(13000,52,null),53);
        Check(note.Contains("52 new words")&&note.Contains("13")&&note.Contains("40")&&note.Contains("carried over"),"show deferred time separately");
        Check(!TaskCadence.ReadingNote(new(13000,52,null),13).Contains("carried over"),"no fictitious carry");
        double first=g.Remaining;
        g.BeginPlan();g.Viewed(300,75,3000);
        Check(g.Caption.EndsWith(" left"),"measured document enables a remaining estimate");
        Check(first<60&&g.Remaining is >720 and <1000,"finding a long document raises the estimate");
        at=80;g.Plan([new("scroll",X:1,Y:1,Amount:-5)],2,40);
        Check(g.Remaining is >680 and <960,"reading time is not mistaken for model delay");
        g.Plan([new("done","x")],2);
        Check(g.Remaining==0,"finishing early clears unread work");
    }
}
