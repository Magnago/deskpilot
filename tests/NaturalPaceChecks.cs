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
    // Shows the pauses Human would take on a saved picture when clicking at these heights.
    internal static async Task Explain(string picture,string wish,int[] heights){
        using var b=new Bitmap(picture);
        var reader=new ScreenReading(SessionBehavior.Classify(wish),wish,.5,1);
        var at=Stopwatch.StartNew();
        reader.View(await reader.Measure(Frame.Encode(b,1,1,new(0,0,b.Width,b.Height)),false,default));
        Console.WriteLine($"{reader.How} / {reader.Unread:F0} unread words / found in {at.ElapsedMilliseconds} ms");
        VisualAction[] plan=[..heights.Select(y=>new VisualAction("click",X:60,Y:y))];
        for(int i=0;i<plan.Length;i++)Console.WriteLine($"y {heights[i]} / {reader.Before(plan,i).Note}");
        Console.WriteLine($"{reader.Unread:F0} words left");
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
        Check(wpm is >190 and <210,$"average rate is a plausible reading speed, {wpm:F0} words per minute");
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
        Check(See(wheel[..^1]+""",{"op":"see"}]""").GlideShare==See(wheel).GlideShare&&See("""[{"op":"click","x":9,"y":9},"""+wheel[1..])==default,
            "a planned look after the scroll does not stop the slow scroll");
        string wordy="I will keep reading.\n"+wheel[..^2]+""","readAhead":true}]""";
        Check(See(wordy)==default&&See(new TaskPolicy(Pace.Humanized).NormalizeReply(wordy,Provider.Subscription,false,out _)).GlideShare==See(wheel).GlideShare,
            "a sentence before the commands does not stop the slow scroll either");
        string essay="""[{"op":"type","value":"The report shows that water moves faster in warm soil and that sensors near roots are reliable"}]""";
        Check(See(essay).ThinkMs is >4000 and <12000&&See(essay,AttentionTask.Transcribe)==default&&See(essay,model:60000).ThinkMs==0,
            "original wording takes thought, counting model time once");
        Check(See("""[{"op":"type","value":"42"}]""")==default,"short values need no composition");

        // Ordinary pages: each question is read, and decided, before its own answer.
        static ScreenReading.Run[] Lines(params (string Text,int Top)[] rows)=>[..rows.SelectMany((r,n)=>{
            var w=r.Text.Split(' ');
            return Enumerable.Range(0,Math.Max(1,w.Length-2)).Select(i=>new ScreenReading.Run(
                (ulong)(uint)string.Join(' ',w.Skip(i).Take(3)).GetHashCode(),n,w.Length,r.Top,r.Top+20,r.Text.Contains('?')?1:0));})];
        (string,int)[] Quiz(int shift=0)=>[..Enumerable.Range(0,4).SelectMany(q=>new[]{
            ($"Number {q} which of these four statements about greenhouse {q} watering is supported by the notes above?",100+q*200-shift),
            ($"Water alpha{q} early in the morning",135+q*200-shift),($"Water bravo{q} only after sunset",170+q*200-shift),
            ($"Water charlie{q} twice each week",205+q*200-shift),($"None of delta{q}",240+q*200-shift)})];
        const string ask="Answer the questions on this page";
        foreach(var (wish,how) in new[]{(ask,ScreenReading.Manner.Full),("Responda as perguntas e envie",ScreenReading.Manner.Full),
            ("Complete the survey and submit it",ScreenReading.Manner.Full),("Read this report and summarize it",ScreenReading.Manner.Full),
            ("Find the price of sample X",ScreenReading.Manner.Scan),("Open the calculator",ScreenReading.Manner.Scan),
            ("Fill in the form: name Ana, city Porto",ScreenReading.Manner.Form),("Calculate the total shown",ScreenReading.Manner.Form)})
            Check(ScreenReading.Classify(SessionBehavior.Classify(wish),wish)==how,"reading manner follows the request: "+wish);
        VisualAction[] marks=[..Enumerable.Range(0,4).Select(q=>new VisualAction("click",X:60,Y:180+q*200))];
        double each=0,pace=0;int fastest=int.MaxValue;
        for(int n=0;n<200;n++){
            var quiz=new ScreenReading(AttentionTask.Orient,ask,.5,n);
            quiz.View(Lines(Quiz()));
            double all=quiz.Unread;
            for(int q=0;q<4;q++){
                var step=quiz.Before(marks,q);
                Check(step.Words is >=32 and <=40&&step.ThinkMs>0,"every answer waits for its own question and all its choices");
                fastest=Math.Min(fastest,step.Total);each+=step.Total;
            }
            Check(quiz.Unread==0&&quiz.Words==(int)all,"all of the page was read once");
            pace+=quiz.Words/(quiz.ReadingMs/60000);
            quiz.View(Lines(Quiz()));
            Check(quiz.Before([new("click",X:60,Y:900)],0).Total==0,"a button under text already read needs no second reading");
            quiz.View(Lines(Quiz(150)));
            Check(quiz.Unread==0,"scrolling does not make read text new");
        }
        Check(each/800 is >30000 and <38000&&fastest>15000&&pace/200 is >180 and <205,
            $"a question of 37 words takes {each/800000:F0} s on average, at least {fastest/1000d:F0} s, read at {pace/200:F0} words per minute");
        var supplied=new ScreenReading(AttentionTask.Transcribe,"Fill in the form: name Ana",.5,3);
        supplied.View(Lines(("Name",100),("City",200)));
        Check(supplied.Before([new("click",X:60,Y:130),new("type","Ana")],0) is {ThinkMs:0,ReadMs:<600},"a supplied value needs no decision");
        (string,int)[] dense=[..Enumerable.Range(0,40).Select(i=>($"Result{i} about greenhouse{i} notes with sensor{i} details and more{i} text here{i}",100+i*25))];
        var mixed=new ScreenReading(AttentionTask.Study,"Read the text and answer the 4 questions",.5,3);
        mixed.View(Lines(Quiz()));
        bool before=mixed.Answering;
        for(int q=0;q<4;q++)mixed.Before(marks,q);
        mixed.View(Lines(Quiz()));
        bool after=mixed.Answering&&mixed.Before([new("click",X:60,Y:900)],0).Total==0;
        mixed.View(Lines(dense));
        var story=new ScreenReading(AttentionTask.Study,"Read this article",.5,3);
        story.View(Lines(Quiz()));
        Check(before&&after&&!mixed.Answering&&!story.Answering,"unanswered questions are taken one by one, an article that asks something is still read as a text");
        var jump=new ScreenReading(AttentionTask.Orient,ask,.5,3);
        jump.View(Lines(Quiz()));
        var third=jump.Before([marks[2]],0);var skipped=jump.Before([marks[0]],0);var again=jump.Before([marks[0]],0);
        Check(third is {ReadMs:>20000,ThinkMs:>5000}&&skipped is {Words:0,ThinkMs:>5000}&&again.ThinkMs==0,
            "a question read earlier still gets its own decision, and only one");
        // Questions are answered from the top of the page down.
        ScreenReading Fresh(string wish=ask){var r=new ScreenReading(AttentionTask.Orient,wish,.5,3);r.View(Lines(Quiz()));return r;}
        VisualAction down=new("scroll",X:60,Y:150,Amount:-5),bottom=new("key","ctrl+end"),finish=new("click",X:60,Y:1100);
        Check(Fresh().OutOfOrder([bottom])!=null&&Fresh().OutOfOrder([down])!=null&&Fresh().OutOfOrder([marks[1]])!=null&&
            Fresh().OutOfOrder([marks[1],marks[0]])!=null,"a jump past an unanswered question is sent back");
        Check(Fresh().OutOfOrder([..marks,finish])==null&&Fresh().OutOfOrder([..marks,down])==null&&Fresh().OutOfOrder([marks[0],marks[1]])==null&&
            Fresh("Answer only question 3").OutOfOrder([marks[2]])==null&&Fresh("Find the opening hours").OutOfOrder([bottom])==null,
            "page order, a requested order and other tasks are left alone");
        var ordered=Fresh();
        bool once=ordered.OutOfOrder([marks[1]])!=null&&ordered.OutOfOrder([marks[1]])==null;
        var lower=Fresh();
        lower.Before(marks,0);
        lower.View(Lines([..Quiz(400).Where(l=>l.Item2>80)]));
        bool missed=lower.OutOfOrder([new("click",X:60,Y:180)])!=null;
        var through=Fresh();
        for(int q=0;q<4;q++)through.Before(marks,q);
        Check(once&&missed&&through.OutOfOrder([down])==null&&through.OutOfOrder([finish])==null,
            "the reminder comes once for each question, and counts questions above the view");
        // The page decides between a long text and questions when the request does not say.
        ScreenReading Seen(string wish,(string,int)[] rows){var r=new ScreenReading(SessionBehavior.Classify(wish),wish,.5,3);r.View(Lines(rows));return r;}
        foreach(var wish in new[]{"Complete this activity","Faça esta atividade","Read this page and finish the test"}){
            Check(Seen(wish,Quiz()) is {Answering:true,LongText:false}&&Seen(wish,Quiz()).Before(marks,0).ThinkMs>5000,"questions are recognized on the page: "+wish);
            Check(Seen(wish,dense) is {Answering:false,LongText:true},"the text above the questions is read first: "+wish);
        }
        foreach(var wish in new[]{"Explain this page to me","Leia esta página e me diga o que achou","Read the article and answer the questions","What does this article say?"})
            Check(Seen(wish,dense).LongText&&!Seen(wish,Quiz()).LongText,"a long text is recognized on the page: "+wish);
        Check(!Seen("Explain this page to me",[("Opening hours",100),("Monday to Friday",130)]).LongText&&
            !Seen("Find the price of sample X",dense).LongText&&!Seen("Fill in this form: name Ana",Quiz()).Answering&&
            !Seen("Click Review",dense).LongText&&!Seen("Open the calculator",Quiz()).Answering,
            "short pages, lookups, forms and other tasks keep their own pace");
        var own=new ScreenReading(AttentionTask.Orient,ask,.5,3);
        own.View(Lines(("Why did the crew leave early?",100)));
        Check(own.Before([new("click",X:60,Y:150),new("type","The crew left because the storm had damaged the lower bridge")],0).ThinkMs>4000,"an own answer is worded first");
        var search=new ScreenReading(AttentionTask.Orient,ask,.5,3);
        search.View(Lines(dense),results:true);
        int looked=search.Before([new("scroll",X:60,Y:150,Amount:-5)],0).Total;
        Check(looked is >8000 and <=12000&&ScreenReading.Results("greenhouse - Google Search")&&!ScreenReading.Results("Research report"),"search results are looked over, not read");
        search.View(null);
        Check(search.Misses==1&&search.Before([new("scroll",X:60,Y:150,Amount:-5)],0)==default,"without a text reading only the glance remains");

        var page=Page(60);
        var screen=new ScreenReading(AttentionTask.Orient,ask,.5,3);
        var runs=await screen.Measure(page,false,default);
        screen.View(runs);
        Check(screen.Unread is >54 and <66,$"words on a real picture are counted, {screen.Unread:F0} of 60");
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
