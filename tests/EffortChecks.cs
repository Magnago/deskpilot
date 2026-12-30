using DeskPilot;
using System.Text.Json;

internal static class EffortChecks
{
    internal static void Run(){
        long now=1;
        SessionBehavior Start(string goal,int seed=81){
            var state=new SessionBehavior(seed,()=>now);
            state.Begin(goal,false);
            return state;
        }
        JsonElement Dispatch(SessionBehavior s)=>JsonSerializer.SerializeToElement(s.Hint()).GetProperty("dispatched");
        const string suffix=" Check the existing text before resuming.";
        Checks.Check(Start("Select the first route."+suffix).Intent==AttentionTask.Locate&&
            Start("Calculate the price."+suffix).Intent==AttentionTask.Calculate&&
            Start("Edit the final line."+suffix).Intent==AttentionTask.Edit&&
            Start("Resume typing."+suffix).Intent==AttentionTask.Transcribe&&
            Start("Resuma o artigo.").Intent==AttentionTask.Study,"English resuming does not turn unrelated goals into Portuguese reading tasks");
        var profile=Start("Read the document slowly");
        var saved=profile.Style;
        profile.Begin("Find the answer quickly",false);
        Checks.Check(profile.Priority==WorkPriority.Prompt&&profile.InspectScroll&&profile.Style==saved&&
            Start("Edit only the requested part urgently").Priority==WorkPriority.Precise&&
            !Start("Read after exactly 6 ticks").InspectScroll,
            "preservation outranks urgency and fixed tick requests stay exact");
        var owner=new WindowContext(5,7,9,22,null);
        var work=new WindowWork();
        work.Add(owner,"type");work.Add(owner,"scroll");
        Checks.Check(work.ReturnTo(owner)==null,"ordinary follow-up is not a window return");
        work.Leave(owner);
        Checks.Check(work.ReturnTo(owner with{Pid=8})==null&&work.ReturnTo(owner)!=null,"pending work belongs only to the same window");
        for(int i=0;i<4;i++)work.Add(owner with{Pid=(uint)i+10},"type");
        Checks.Check(work.ReturnTo(owner)==null,"only four pending windows are retained");
        work.Clear();
        var second=owner with{Window=31};
        work.Begin(1);work.Add(owner,"type");work.Leave(owner);
        work.Add(second,"paste");work.Leave(second);
        work.Reviewed(second);work.Begin(2);
        Checks.Check(work.ReturnTo(second)==null&&work.ReturnTo(owner)!=null&&
            work.ReturnTo(owner with{TitleStamp=4})==null,"a reviewed window cannot erase a different window's pending work or authorize a renamed document");
        work.Begin(5);
        Checks.Check(work.ReturnTo(owner)==null,"older detours expire after three follow-up requests");
        var scroll=new Desktop.Pane("pane",new System.Windows.Rect(20,35,75,40),42);
        Checks.Check(scroll.StopReason(scroll with{Percent=80},-1)==null&&scroll.StopReason(scroll with{Percent=100},-1)!=null&&
            scroll.StopReason(scroll with{Percent=0},1)!=null&&scroll.StopReason(scroll with{Percent=60},1)!=null&&
            scroll.StopReason(scroll with{Id="other"},1)!=null&&scroll.StopReason(null,-1)!=null,
            "pane progress distinguishes edges, reversed movement and lost ownership");
        int locate=0,study=0,plain=0,complex=0;
        for(int i=0;i<180;i++){
            locate+=Start("Find a row",i).Hands.ReadingTicks(580,94);
            study+=Start("Compare the results",i).Hands.ReadingTicks(580,94);
            plain+=Start("Compose the paragraph",i).Hands.CharacterGap("in use",3);
            complex+=Start("Compose the paragraph",i).Hands.CharacterGap("in spectroscopy",3);
        }
        Checks.Check(locate>study&&complex>plain,"denser review keeps overlap and longer composed words get more preparation");
        var rich=Start("Copy a line");
        var simple=Start("Select an option");
        var text=new VisualAction("type",Value:"training sample never send this to a prompt");
        var click=new VisualAction("click",X:123,Y:351);
        var size=new Size(1024,600);
        rich.Acted(text,size);simple.Acted(click,size);
        Checks.Check(rich.Effort>simple.Effort*5&&rich.MotionScale>simple.MotionScale,"long text takes more effort than a single click");
        Checks.Check(!JsonSerializer.Serialize(rich.Hint()).Contains("training sample")&&
            Dispatch(rich).GetProperty("edits").GetInt32()==1,"working memory counts edits without their contents");
        Checks.Check(!rich.AllowApproach&&simple.AllowApproach,"an edit must be reviewed before a speculative cursor approach");
        rich.ReadAhead(new("scroll",Amount:-4));rich.ReadAhead(new("scroll",Amount:1));
        rich.Begin("",true);
        var counts=Dispatch(rich);
        Checks.Check(counts.GetProperty("scrolls").GetInt32()==2&&counts.GetProperty("lastDirection").GetInt32()==1&&
            counts.GetProperty("edits").GetInt32()==1&&!counts.GetProperty("verified").GetBoolean(),
            "paired reading and backtracking survive resume as dispatches, never proof of success");
        rich.Begin("Compare two tables",false);
        Checks.Check(rich.AllowApproach&&Dispatch(rich).GetProperty("edits").GetInt32()==0&&Dispatch(rich).GetProperty("scrolls").GetInt32()==0,"new task does not inherit unrelated dispatch counts");

        double early=0,late=0;
        var active=Start("Fill the sheet");
        var idle=Start("Read the description");
        for(int i=0;i<300;i++){
            now+=3000;
            active.Acted(i%4==0?text:click,size);
            if(i==5)early=active.Effort;
            if(i>=294)late+=active.Effort/6;
            idle.Begin("Read the description",false);
        }
        Console.WriteLine($"Simulated 900s work, effort early {early:F3}, late mean {late:F3}, idle {idle.Effort:F3}");
        Checks.Check(late>early&&late<=2&&active.Load<=2&&idle.Load==0,"sustained actions increase bounded effort, elapsed time alone cannot");
        double peak=active.Effort;
        now+=25000;active.Begin("Find a label",false);
        Checks.Check(active.Effort>0&&active.Effort<peak,"a brief break partially relieves effort");
        now+=61000;active.Begin("Find a label",false);
        Checks.Check(active.Load==0&&active.Effort==0&&active.Hands.Rhythm==Rhythm.None,"one quiet minute resets workload");
        Checks.Check(!Desktop.Halfway(new(10,10),new(20,90),new(110,10))&&
            Desktop.Halfway(new(10,10),new(60,20),new(110,10))&&
            Desktop.Halfway(new(100,100),new(-30,-30),new(-100,-100)),
            "in-flight check follows measured forward travel, including negative coordinates");
        var normalHand=Start("Select the next item");
        var journey=normalHand.Hands.Pointer(new(0,0),new(730,400));
        journey.Next(900);
        Checks.Check(journey.Progress<.05,"a timer stall cannot move the in-flight verification ahead of the stroke");
        while(!journey.Done)journey.Next(1000+now++);
        Checks.Check(journey.Progress==1,"the motor clock reaches completion");
        var interior=new Rectangle(680,360,160,110);
        var end=new Point(730,400);
        normalHand.Trouble(RecoveryCause.Layout);
        Checks.Check(Enumerable.Range(0,180).All(i=>normalHand.Hands.Pointer(new(0,0),end,room:interior).Kind!=StrokeKind.Overshoot
            &&normalHand.Hands.Endpoint(end,interior,new Size(15,10))==end),"reacquisition keeps the checked point and omits overshoot");
        int compose=0,copy=0,slower=0;
        for(int seed=0;seed<200;seed++){
            var writing=Start("Compose a sentence",seed);
            var typing=Start("Copy a sentence",seed);
            compose+=writing.Hands.CharacterGap("new word",4);
            copy+=typing.Hands.CharacterGap("new word",4);
            var alert=Start("Copy a sentence",seed);alert.Trouble(RecoveryCause.Control);
            var normal=Start("Copy a sentence",seed);
            if(alert.Hands.CharacterGap("ab",1)>normal.Hands.CharacterGap("ab",1))slower++;
        }
        Checks.Check(compose>copy*1.2&&slower>=190,"matched seeds give composition more word planning and caution after control loss");
    }
}
