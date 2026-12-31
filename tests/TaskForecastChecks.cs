using DeskPilot;
using System.Net.Http;
using System.Text.Json;

internal static class TaskForecastChecks
{
    sealed class Stub:HttpMessageHandler
    {
        internal int Calls;
        internal string Body="";
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken stop){
            Calls++;
            Body=await request.Content!.ReadAsStringAsync(stop);
            var data=new{type="message",stop_reason="end_turn",content=new[]{new{type="text",text="""[{"op":"done","value":"Four"}]"""}},
                usage=new{input_tokens=1,output_tokens=1}};
            return new(System.Net.HttpStatusCode.OK){Content=new StringContent(JsonSerializer.Serialize(data))};
        }
    }

    internal static void Run(){
        double t=0;
        TaskForecast New(string s)=>new(s,()=>t);
        const string implicitGoal="Reconcile the station logs and calculate today's total. Verify Count correct.";
        Checks.Check(PageReview.Infer(implicitGoal)==AttentionTask.Calculate&&PageReview.Infer("Compare the offers")==AttentionTask.Compare&&
            PageReview.Infer("Answer the questions on this worksheet")==AttentionTask.Study,"infer review without reading commands");
        foreach(string plain in new[]{"Type this sentence","Open my mail","Click Review","Type compare both offers","Find a product","Compare only these two rows","Check the password","Review then submit","Do not compare the logs"})
            Checks.Check(PageReview.Infer(plain)==null,"exclude routine or restricted requests from automatic review");
        Checks.Check(PageReview.Relevant(implicitGoal,"Station logs")&&!PageReview.Relevant(implicitGoal,"Other settings")&&
            !PageReview.Relevant("Review the station logs","Station logs"),"require aggregate intent and matching group");
        var review=new PageReview();
        var one=new PageReview.Sample();one.Add("Current value");one.Add("14 samples");
        var changed=new PageReview.Sample();changed.Add("Current value");changed.Add("15 samples");
        Checks.Check(review.NewWords(one)==4&&review.NewWords(one)==4,"probes alone never retire new work");
        review.Accept(one);
        Checks.Check(review.NewWords(one)==0&&review.NewWords(changed)==2,"short changed value survives repeated wording");
        var cadence=TaskCadence.AtNaturalPace(()=>0,AttentionTask.Calculate,"");
        Checks.Check(cadence.Plan([],0,.5,false,panelWords:2).Words==2&&
            cadence.Plan([new(1,25)],0,.5,false,panelWords:10).Words==25,"respect short evidence without double counting OCR");
        Checks.Check(cadence.Plan(null,0,.5,false,panelWords:3).Words==3,"visible short panel survives unavailable OCR");
        var forecast=New(implicitGoal);
        forecast.ObservedGroup(5);double groupTime=forecast.Remaining;
        forecast.ObservedGroup(1);
        Checks.Check(forecast.Remaining<groupTime&&forecast.Remaining>0,"observed progress updates the panel budget");
        var tabs=TabChecklist.For("Read all 3 in-page tabs and calculate the sum")!;
        var panel=new TabChecklist.View("one",3,0,true,1);
        Checks.Check(TabChecklist.For("Open all browser tabs")==null&&TabChecklist.For("Read the selected tab")==null&&
            TabChecklist.For("Do not open all tabs")==null&&TabChecklist.For("Leia todas as abas")!=null,"distinguish page scope and exclusions");
        Checks.Check(!tabs.Record(null,null)&&!tabs.Record(panel,panel with{Content=2})&&
            !tabs.Record(panel with{Ready=false},panel with{Ready=false}),"missing, changing and loading panels are not evidence");
        Checks.Check(tabs.Record(panel,panel)&&!tabs.Record(panel,panel)&&tabs.Remaining==2,"one selected panel counted once");
        Checks.Check(tabs.Hold([new("type","test")])&&!tabs.Hold([new("wait",Amount:200)]),"hold premature writing but allow more observation");
        bool halted=false;
        try{tabs.Hold([new("done","all done")]);}catch(Handoff){halted=true;}
        Checks.Check(halted,"unresolved coverage ends without success");
        var two=panel with{Index=1}; var three=panel with{Index=2};
        Checks.Check(tabs.Record(two,two)&&tabs.Record(three,three)&&tabs.Complete&&!tabs.Hold([new("done","ok")]),"require all distinct panels");
        var loading=new TabChecklist(3);
        Checks.Check(loading.Hold([new("click")],panel with {Ready=false}),"cannot leave an unloaded panel");
        Checks.Check(loading.Record(panel,panel)&&loading.Hold([new("click"),new("click")],panel),"no second tab change before observation");
        Checks.Check(TabChecklist.For("Read all tabs inside the page. Do not submit.")!=null,"respect unrelated restrictions");
        Checks.Check(New("Read all 5 in-page tabs").InitialSeconds>New("Read all 3 in-page tabs").InitialSeconds,"forecast counts declared in-page tabs");
        Checks.Check(SessionBehavior.DocumentRead("Read all 3 in-page tabs")&&!SessionBehavior.DocumentRead("Open all 3 tabs")&&
            !SessionBehavior.DocumentRead("Skim or skip this. Read all tabs."),"review requests use reading, tab navigation alone does not");
        var missing=New("Read all tabs");var clear=New("Read all tabs");
        missing.BeginPlan();clear.BeginPlan();missing.PanelsLeft(6);missing.Plan([new("click")]);clear.Plan([new("click")]);
        Checks.Check(missing.Remaining>clear.Remaining,"unseen panels increase the forecast");
        var simple=New("Hello");
        var longRead=New("Read the 6800-word report and summarize it");
        Checks.Check(simple.InitialSeconds>0&&longRead.InitialSeconds>New("Read a report").InitialSeconds,"Forecast uses task type and declared length");
        Checks.Check(New("Compare six options").InitialSeconds>New("Compare three options").InitialSeconds,"Counted options increase expected rounds");
        Checks.Check(New("Compare 12 files").InitialSeconds>New("Compare 2 files").InitialSeconds,"Forecast accounts for numeric workload");
        var amount=New("Type 500 words");
        Checks.Check(amount.InitialSeconds>New("Type 10 words").InitialSeconds,"Explicit typing volume affects the first forecast");
        amount.BeginPlan();amount.Plan([new("type","small")]);
        Checks.Check(amount.Remaining<amount.InitialSeconds/2,"Planned text replaces initial typing allowance");
        var a=New("Write a note");var b=New("Write a note");
        a.BeginPlan();b.BeginPlan();
        t=2;
        a.Plan([new("type","Short")]);
        b.Plan([new("type",new string('A',500))]);
        Checks.Check(b.Remaining>a.Remaining+40,"New typing work revises time left");
        double before=b.Remaining;
        b.BeginAction(new("type",new string('A',500)));
        t=12;b.Completed("type");
        Checks.Check(b.Actions==1&&b.Remaining<before-40,"Completed actions retire forecast work");
        var slow=New("Read a document");var fast=New("Read a document");
        slow.BeginPlan();fast.BeginPlan();
        t+=1;fast.Plan([new("scroll")]);double speed=fast.Remaining;
        t+=9;slow.Plan([new("scroll")]);
        Checks.Check(slow.Remaining>speed,"Observed planning latency changes future work estimate");
        t+=500;
        Checks.Check(slow.Caption=="Updating…"&&slow.Remaining==0,"A missed ETA does not claim completion");
        slow.BeginPlan();
        Checks.Check(slow.Remaining>0,"Fresh observation replaces expired ETA");
        slow.Plan([new("done","private")]);
        Checks.Check(slow.Remaining==0&&!slow.Summary.Contains("private"),"Terminal forecast contains no action text");
        slow.BeginPlan();
        Checks.Check(slow.Remaining>0,"A deferred finish budgets another review");
        var reading=New("Read both passages and summarize them").Reading!;
        var compare=New("Compare both quotes").Reading!;
        Checks.Check(New("Type the words in the field").Reading==null,"no extra reading for transcription");
        TaskCadence.Phrase[] first=[new(1,40),new(2,40,4)];
        Checks.Check(reading.Count(first)==76&&reading.Count(first)==0&&reading.Count([new(2,40),new(3,40,4)])==36,"discount shared phrase spans and repeats");
        Checks.Check(reading.Count(null)==0&&reading.Misses==1,"recognition unavailable is not coverage");
        VisualAction[] moveOn=[new("click",X:1,Y:2)];
        Checks.Check(!reading.Review(76,moveOn)&&compare.Review(76,moveOn),"comparison requires checking a shorter passage");
        Checks.Check(!reading.Review(150,[new("wait",Amount:600)])&&!reading.Review(150,[new("verified")]),"never intercept loading or final verification");
        Checks.Check(reading.Review(125,moveOn)&&reading.Review(140,moveOn)&&!reading.Review(180,moveOn),"extra reading budget stays bounded");
        var f=New("Read four documents");
        var g=New("Read four documents");
        f.BeginPlan();g.BeginPlan();t+=1;f.ReadingReview();g.Plan(moveOn);
        Checks.Check(f.Remaining>g.Remaining&&f.Actions==0&&f.Plans==1,"extra review preserves remaining work without sending an action");
        f.BeginPlan();f.Plan([new("done","answer")]);f.ReviewPending();
        Checks.Check(f.Remaining>0,"include deferred verification");
        var clock=new TaskForecast("New request");
        clock.Pause();double frozen=clock.Elapsed;
        Thread.Sleep(15);
        Checks.Check(clock.Elapsed==frozen,"Paused time excluded");
        clock.Resume();Thread.Sleep(10);
        Checks.Check(clock.Elapsed>frozen,"Resume preserves the active clock");
    }

    // Explicit fixture only. Production controller, no network, capture or input.
    internal static async Task<int> Session(){
        Environment.SetEnvironmentVariable("ANTHROPIC_API_KEY","offline-test");
        const string request="Do not use my screen. What is two plus two?";
        foreach(bool enabled in new[]{false,true}){
            var fake=new Stub();
            using var client=new HttpClient(fake);
            using var session=new VisionSession(Provider.Api,client);
            using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(10));
            var log=new List<string>();
            TaskForecast? f=enabled?new TaskForecast(request):null;
            var reply=await session.Run(request,null,false,false,false,false,Pace.Humanized,VideoMode.Snapshots,
                Desktop.Foreground(),log.Add,_=>throw new Exception("Unexpected cue"),stop.Token,forecast:f);
            Checks.Check(reply=="Four"&&fake.Calls==1&&session.Screenshots.Count==0,"Same result and single local model call, forecast "+enabled);
            Checks.Check(!fake.Body.Contains("Auto estimate")&&!fake.Body.Contains("TaskForecast"),"Forecast metadata stays local");
            if(f!=null)Checks.Check(f.Plans==1&&f.Actions==0&&log.Any(s=>s.Contains("Decision")&&s.Contains("Updating")),"Session emits live forecast and completes without input");
        }
        return 0;
    }
}
