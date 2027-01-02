using DeskPilot;
using System.Text.Json;
using System.Drawing;
using System.Windows.Forms;

static class Checks
{
    // The test form and controller share a UI thread. Native key events may
    // be queued behind a posted continuation. Assert on the app after delivery.
    internal static async Task DrainInput(CancellationToken ct){
        var drained=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        void Idle(object? sender,EventArgs args)=>drained.TrySetResult();
        Application.Idle+=Idle;
        try{await drained.Task.WaitAsync(TimeSpan.FromSeconds(2),ct);}
        finally{Application.Idle-=Idle;}
    }
    static int count;
    internal static void Check(bool ok,string title){
        if(!ok)throw new InvalidOperationException(title);
        Console.WriteLine($"PASS  {title}"); count++;
    }
    static bool Valid(string plan){
        try{VisualAction.Parse(plan);return true;}
        catch(JsonException){return false;}
    }
    static void StreamChecks(Frame frame){
        JsonElement Start(string phase="final_answer",string? moderation=null)=>
            JsonSerializer.SerializeToElement(new{item=new{id="i",type="agentMessage",phase,moderation}});
        JsonElement Delta(string delta,string itemId="i")=>JsonSerializer.SerializeToElement(new{itemId,delta});
        const string name="item/agentMessage/delta";
        const string prefix="""[{"op":"click","x":21,"y":45}""";
        int ticks=0;
        List<VisualAction> hints=[];
        PlanStream Open()=>new(()=>ticks++,hints.Add);
        var stream=Open();
        stream.Receive("item/started",Start("commentary"));
        stream.Receive(name,Delta(prefix+"]"));
        stream.Receive("item/started",Start());
        stream.Receive(name,Delta(prefix+"]","other"));
        Check(ticks==0&&hints.Count==0,"ignore commentary and unrelated deltas");
        var hung=new TaskCompletionSource();
        Check(!AccessGate.Abandon(4000000001,false,hung.Task)&&!AccessGate.Stuck(4000000001),"never skip a check for an application that has not passed one");
        AccessGate.Answered(4000000001);
        Check(!AccessGate.Abandon(4000000001,true,hung.Task),"web pages always need the sharing check");
        Check(AccessGate.Abandon(4000000001,false,hung.Task)&&AccessGate.Stuck(4000000001)&&!AccessGate.Stuck(4000000002),"continue without a stuck application");
        hung.SetResult();
        Check(!AccessGate.Stuck(4000000001)&&AccessGate.Seen(4000000001),"resume checks when the application answers");
        Check(Desktop.FloatingStyle("Microsoft.UI.Content.PopupWindowSiteBridge",0x94000000,0x8200000)&&Desktop.FloatingStyle("Chrome_WidgetWin_1",0x96000000,0x8200080)&&
            Desktop.FloatingStyle("Net UI Tool Window",0x96000000,0x88)&&Desktop.FloatingStyle("#32768",0x84800000,0x101),"menus belong to the task window");
        Check(!Desktop.FloatingStyle("CabinetWClass",0x14CF0000,0x100)&&!Desktop.FloatingStyle("#32770",0x94C800C4,0x10101)&&
            !Desktop.FloatingStyle("tooltips_class32",0x94000003,0x88)&&!Desktop.FloatingStyle("NUIDialog",0x94000000,0x10100),"windows, dialogs and tooltips are not menus");
        using(var menu=new Bitmap(60,40)){
            using(var g=Graphics.FromImage(menu)){g.Clear(Color.Black);g.FillRectangle(Brushes.White,6,3,45,30);}
            Check(Frame.Inked(menu)==new Rectangle(6,3,45,30),"menu shadow trimmed");
        }
        Check(AppSpec.ByName("File Explorer")!.Installed&&!new AppSpec("Missing",Package:"Example.Missing_8wekyb3d8bbwe!App").Installed&&!new AppSpec("Gone",Exe:@"C:\missing\gone.exe").Installed,"only installed programs are offered");
        Check(!InputRules.Software("In Paint draw a red rectangle")&&InputRules.Software("Install Paint from the Microsoft Store")&&InputRules.Software("instale o Paint"),"software is only installed on request");
        Check(Workspace.Shape(100,false,43,66,236,440,null)==(236,false)&&Workspace.Shape(200,false,43,66,236,440,null)==(309,false),"bar stays small, then widens with the request");
        Check(Workspace.Shape(400,false,43,66,236,440,null)==(440,true)&&Workspace.Shape(0,true,43,66,236,440,null)==(440,true),"long or broken text wraps at full width");
        Check(Workspace.Shape(0,false,43,66,236,440,520)==(520,false),"an open panel keeps its width");
        Check(Workspace.Between(new(0,0,100,40),new(10,0,200,80),0)==new Rectangle(0,0,100,40)&&Workspace.Between(new(0,0,100,40),new(10,0,200,80),1)==new Rectangle(10,0,200,80),"growth starts and ends exactly");
        using(var stamp=new Bitmap(90,70)){
            using(var g=Graphics.FromImage(stamp)){g.Clear(Color.Red);g.FillRectangle(Brushes.Blue,0,0,20,20);g.FillRectangle(Brushes.Lime,70,50,20,20);}
            foreach(var size in new[]{new Size(400,300),new Size(91,71),new Size(90,50),new Size(60,300)}){
                using var wide=new Bitmap(size.Width,size.Height);
                using(var g=Graphics.FromImage(wide))Backplate.Stretch(g,size,stamp,new Padding(30,24,30,34));
                Check(wide.GetPixel(0,0).ToArgb()==Color.Blue.ToArgb()&&wide.GetPixel(size.Width-1,size.Height-1).ToArgb()==Color.Lime.ToArgb()&&
                    wide.GetPixel(size.Width/2,size.Height/2).ToArgb()==Color.Red.ToArgb(),"outline keeps its corners at "+size);
            }
        }
        Check(Desktop.SheetFocus("EXCEL7")&&Desktop.SheetFocus("EXCEL6")&&!Desktop.SheetFocus("Edit")&&!Desktop.SheetFocus("EXCEL<"),"sheet focus only");
        foreach(char c in prefix)stream.Receive(name,Delta(c.ToString()));
        Check(ticks==1&&hints.Count==0,"no partial movement before delimiter");
        stream.Receive(name,Delta("  ,"));
        stream.Receive(name,Delta("""{"op":"see"}]"""));
        Check(hints.Count==1&&hints.Single()==new VisualAction("click",X:21,Y:45),"one exact hint from fragmented plan");
        Check(PlanStream.CanApproach(hints[0],true,frame)&&!PlanStream.CanApproach(hints[0],false,frame),"approach requires execution mode");
        Check(!PlanStream.CanApproach(hints[0] with{X=frame.ImageSize.Width},true,frame),"no out-of-frame approach");
        foreach(var op in new[]{"key","type","paste","drag","rightClick","open","done"})
            Check(!PlanStream.CanApproach(new(op,X:10,Y:10),true,frame),"no early "+op);
        hints.Clear();
        foreach(var bad in new[]{prefix+"x]",prefix.Replace("21","21.4")+"]",prefix.Replace("21","21,\"x\":4")+"]",
            prefix.Replace("21","21,\"extra\":5")+"]",new string(' ',14001)+prefix+"]"}){
            var test=Open();
            test.Receive("item/started",Start());test.Receive(name,Delta(bad));
            Check(hints.Count==0,"malformed or oversized stream rejected");
        }
        stream=Open();stream.Receive("item/started",Start(moderation:"held"));stream.Receive(name,Delta(prefix+"]"));
        Check(hints.Count==0,"moderated item cannot hint");
        long ms=System.Diagnostics.Stopwatch.Frequency/1000;
        var cold=new InteractionTiming();
        new TerraTiming(ms,81*ms,31*ms,82*ms,92*ms,191*ms).Report(cold);
        Check(cold.Report().Contains("terra-init [80]")&&cold.Report().Contains("terra-wait [51]")&&
            cold.Report().Contains("terra-submit [10]")&&cold.Report().Contains("terra-response [99]"),
            "handshake already in progress is not counted twice");
        var warm=new InteractionTiming();
        new TerraTiming(ms,20*ms,65*ms,65*ms,70*ms,90*ms).Report(warm);
        Check(warm.Report().Contains("terra-wait [0]")&&warm.Report().Contains("terra-init [19]"),
            "a prepared thread leaves no residual startup time");
        var nextTurn=new InteractionTiming();
        new TerraTiming(0,0,ms,ms,5*ms,12*ms).Report(nextTurn);
        Check(!nextTurn.Report().Contains("terra-init")&&!nextTurn.Report().Contains("terra-wait")&&
            nextTurn.Report().Contains("terra-submit [4]")&&nextTurn.Report().Contains("terra-response [7]"),
            "a later decision does not inherit the first handshake");
        var tier=JsonSerializer.SerializeToElement(new{data=new[]{new{id="gpt-6.1-terra",serviceTiers=new[]{new{id="priority"}}}}});
        Check(TerraProcess.FastAvailable(tier)&&!TerraProcess.FastAvailable(JsonSerializer.SerializeToElement(new{data=Array.Empty<object>()})),"tier discovery");
        Check(JsonSerializer.SerializeToElement(TerraProcess.Options("test",true)).GetProperty("serviceTier").GetString()=="priority"&&
            JsonSerializer.SerializeToElement(TerraProcess.Options("test")).GetProperty("serviceTier").GetString()=="default","explicit subscription tiers");
        Check(Provider.TerraFast.IsTerra()&&Provider.TerraFast.Effort()=="medium"&&
            JsonSerializer.SerializeToElement(TerraProcess.Turn("id","goal",[],Provider.TerraFast)).GetProperty("effort").GetString()=="medium","priority uses Terra Medium");
    }
    static void CaptureChecks(){
        var window=new WindowContext(25,34,19,6,null);
        var moved=window with{TitleStamp=8};
        var bounds=new Rectangle(10,10,900,720);
        bool Reject(nint foreground,uint pid,Rectangle now,bool minimized=false){
            try{Frame.ValidateSnapshot(25,34,bounds,foreground,pid,now,minimized);return false;}
            catch(StaleCapture){return true;}
        }
        Check(!Reject(25,34,bounds),"stable capture accepted");
        Check(Reject(25,34,new(12,10,900,720)),"discard movement during encoding");
        Check(Reject(25,34,new(10,10,920,720)),"discard resize during encoding");
        Check(Reject(26,34,bounds),"discard different foreground");
        Check(Reject(25,99,bounds),"discard recycled handle");
        Check(Reject(25,34,bounds,true),"discard minimization");
        int calls=0;
        var recovered=Desktop.Settle(window,()=>++calls switch{
            1=>(null,Rectangle.Empty),2=>(window,bounds),3=>(moved,bounds),
            4=>(moved,new Rectangle(12,10,900,720)),_=>(moved,bounds)
        },()=>Task.CompletedTask,CancellationToken.None).GetAwaiter().GetResult();
        Check(calls==6&&recovered==moved,"fresh title and bounds must settle twice after transition");
        bool Stops(WindowContext? other){
            calls=0;
            try{Desktop.Settle(window,()=>{calls++;return (other,bounds);},()=>Task.CompletedTask,CancellationToken.None).GetAwaiter().GetResult();}
            catch(InteractionChangedException){return true;}
            return false;
        }
        Check(Stops(null)&&calls==10,"bounded wait for missing or protected target");
        Check(Stops(window with{Pid=15})&&calls==1,"different process cannot inherit control");
        Check(Stops(window with{ThreadId=14}),"different thread cannot inherit control");
        Check(Stops(window with{Window=26}),"different window cannot inherit control");
        try{
            Desktop.Settle(window,()=>(window,bounds),()=>Task.CompletedTask,new CancellationToken(true)).GetAwaiter().GetResult();
            throw new Exception("Recovery ignored cancellation");
        }catch(OperationCanceledException){Check(true,"cancel while settling");}
    }
    static void RecoveryChecks(){
        // Captured order: a completed interaction resets streaks, not telemetry.
        var run=new RecoveryBudget();
        bool ok=true;
        foreach(char entry in "OKTEsWrC ssrKTrKrTrE ssrCssWWWKT rEsCs".Replace(" ","")){
            if(entry=='s')ok&=run.RetryCapture();
            else if(entry=='r')ok&=run.RetryControl();
            else run.Completed(entry switch{
                'C'=>"click",'T'=>"type",'O'=>"open",'W'=>"scroll",_=>"key"});
        }
        Check(ok&&run.StaleTotal==9&&run.RecheckTotal==7&&run.StaleStreak==1,"nine transitions interleaved with 19 actions continue");
        var stuck=new RecoveryBudget();
        for(int i=0;i<8;i++){
            Check(stuck.RetryCapture(),"bounded stale recovery "+(i+1));
            stuck.Completed("move");stuck.Completed("see");stuck.Completed("wait");stuck.Completed("zoom");
        }
        Check(!stuck.RetryCapture(),"ninth consecutive stale capture blocks further input");
        var controls=new RecoveryBudget();
        for(int i=0;i<14;i++){
            Check(controls.RetryControl(),"separate target changes can recover "+i);
            controls.Completed("click");
        }
        Check(Enumerable.Range(0,5).All(_=>controls.RetryControl())&&!controls.RetryControl(),"unchanged target failures bounded");
        Check(controls.RetryInvalid()&&controls.RetryInvalid()&&controls.RetryInvalid()&&!controls.RetryInvalid(),"repeated invalid commands bounded");
        controls.Completed("type");
        Check(controls.RetryInvalid()&&controls.RetryControl()&&controls.RecheckTotal==21,"new progress preserves lifetime totals");
        Check(RecoveryBudget.Summary("""[{"op":"done","value":"Partial result"}]""")=="Partial result","summary accepts prose");
        Check(RecoveryBudget.Summary("""[{"op":"click","x":10,"y":20}]""")==null,"summary cannot click");
        Check(RecoveryBudget.Summary("""[{"op":"key","value":"enter"}]""")==null,"summary cannot dispatch keys");
        Check(RecoveryBudget.Summary("invalid")==null,"reject malformed summary");
        Check(RecoveryBudget.Summary("""[{"op":"done","value":"x"},{"op":"type","value":"y"}]""")==null,"reject mixed summary");
    }
    [STAThread]
    static int Main(string[] args){
        if(args is ["--window-pick-check"])return WindowPickChecks.LocalWindows();
        if(args is ["--motion-sample"]){
            // Planned strokes and key gaps for a picture. No input is sent.
            var strokes=Enumerable.Range(0,24).Select(i=>{
                var s=new SessionBehavior(900+i*7919);s.Begin("Fill the form",false);
                var p=s.Hands.Pointer(new(0,0),new(620,i%2==0?260:-180));
                return new{kind=p.Kind.ToString(),ms=p.Milliseconds,points=Enumerable.Range(0,(int)(p.Milliseconds/8)+1)
                    .Select(k=>p.At(k*8/p.Milliseconds)).Select(q=>new[]{q.X,q.Y})};
            });
            Console.WriteLine(JsonSerializer.Serialize(strokes));
            return 0;
        }
        if(args is ["--pace-check"]){Task.Run(NaturalPaceChecks.Run).GetAwaiter().GetResult();return 0;}
        if(args is ["--page-reading",var picture,var wish,..var heights]){
            NaturalPaceChecks.Explain(picture,wish,[..heights.Select(int.Parse)]).GetAwaiter().GetResult();return 0;
        }
        if(args is ["--forecast-check"])return TaskForecastChecks.Session().GetAwaiter().GetResult();
        if(args is ["--badge-preview",var output]){
            Look.Choose(output.Contains("light")?Theme.Light:Theme.Dark);
            using var sheet=new Bitmap(560,196);
            using var gfx=Graphics.FromImage(sheet);
            gfx.Clear(Color.FromArgb(241,243,248));
            var steps=new (string Text,string? Left)[]{("Planning",null),("Typing",null),("Scrolling",null),("Checking","~2m 12s left")};
            for(int i=0;i<steps.Length;i++)
                WorkingBadge.Draw(gfx,new Rectangle(28+i%2*268,24+i/2*84,236,42),1,null,i%3+1,steps[i].Text,steps[i].Left);
            sheet.Save(output,System.Drawing.Imaging.ImageFormat.Png);return 0;
        }
        if(args is ["--bar-check",..]){Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);Application.EnableVisualStyles();return AnswerTrial.Bar(args.ElementAtOrDefault(1));}
        if(args is ["--answer-check"]){Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);return AnswerTrial.Check();}
        if(args is ["--answer-preview",var pictures]){AnswerTrial.Preview(pictures);return 0;}
        if(args is ["--delivery-check",var speed]&&speed is "human" or "robot")
            return DeliveryTrial.Run(speed=="robot"?Pace.Robot:Pace.Humanized);
        if(args is ["--detour-check",var motion,..]&&motion is "human" or "robot")
            return DetourTrial.Run(motion=="robot"?Pace.Robot:Pace.Humanized,args.Contains("--alternate"));
        if(args is ["--roll-check"]){TypingDevice.RollChecks().GetAwaiter().GetResult();return 0;}
        if(args is ["--layout-trial",var edition]&&edition is "28" or "29" or "faults" or "31a" or "31b" or "32a" or "32b" or "33a" or "33b" or "34a" or "34b" or "37a" or "37b")
            return LayoutTypingTrial.Run(edition);
        if(args is ["--native-return-extra"])return NativeReturnTrial.Run(true,true);
        if(args is ["--inline-browser"])return InlineBrowser.Run().GetAwaiter().GetResult();
        if(args is ["--inline-trial"])return NativeReturnTrial.Run(false,inline:true);
        if(args is ["--native-return"])return NativeReturnTrial.Run(false);
        if(args is ["--native-return-planner"])return NativeReturnTrial.Run(true);
        if(args is ["--word-pair-check"])return WordPairTrial.Run();
        if(args is ["--word-browser-boundary" or "--word-browser-fresh" or "--word-browser-race" or "--word-browser" or "--word-browser-extra" or "--word-browser-new" or "--word-browser-held"])return WordBrowser.Run(args[0]).GetAwaiter().GetResult();
        if(args is ["--word-unicode-check"])return WordTargetTrial.Run(true);
        if(args is ["--word-target-check"])return WordTargetTrial.Run();
        if(args is ["--private-word-check"])return PrivateWordTrial.Run();
        if(args is ["--frame-lookup"])return FrameTyping.Run(session:true,lookup:true,confirm:true).GetAwaiter().GetResult();
        if(args is ["--frame-receipt"])return FrameTyping.Run(session:true,confirm:true,receipt:true).GetAwaiter().GetResult();
        if(args is ["--frame-links"])return FrameTyping.Run(links:true).GetAwaiter().GetResult();
        if(args is ["--frame-confirm-fault"])return FrameTyping.Run(session:true,confirm:true,faults:true).GetAwaiter().GetResult();
        if(args is ["--entry-scope"])return EntryScopeStudy.Run();
        if(args is ["--timed-roll"]) {TypingDevice.RollChecks(true).GetAwaiter().GetResult();return 0;}
        if(args is ["--frame-passage"])return FrameTyping.Run(passage:true).GetAwaiter().GetResult();
        if(args is ["--frame-unseen"])return FrameTyping.Run(cadence:true,unseen:true).GetAwaiter().GetResult();
        if(args is ["--frame-variable"])return FrameTyping.Run(variable:true).GetAwaiter().GetResult();
        if(args is ["--frame-cadence-fresh"])return FrameTyping.Run(cadence:true,alternate:true).GetAwaiter().GetResult();
        if(args is ["--frame-cadence"])return FrameTyping.Run(cadence:true).GetAwaiter().GetResult();
        if(args is ["--frame-follow"])return FrameTyping.Run(session:true,confirm:true,follow:true).GetAwaiter().GetResult();
        if(args is ["--frame-confirm-late"])return FrameTyping.Run(session:true,confirm:true,late:true).GetAwaiter().GetResult();
        if(args is ["--frame-confirm"])return FrameTyping.Run(session:true,confirm:true).GetAwaiter().GetResult();
        if(args is ["--frame-confirm-fresh"])return FrameTyping.Run(session:true,confirm:true,alternate:true).GetAwaiter().GetResult();
        if(args is ["--frame-session-fresh"])return FrameTyping.Run(session:true,alternate:true).GetAwaiter().GetResult();
        if(args is ["--frame-session"])return FrameTyping.Run(session:true).GetAwaiter().GetResult();
        if(args is ["--frame-fresh"])return FrameTyping.Run(true,fresh:true).GetAwaiter().GetResult();
        if(args is ["--frame-extra"])return FrameTyping.Run(true,true).GetAwaiter().GetResult();
        if(args is ["--frame-search"])return FrameTyping.Run(true).GetAwaiter().GetResult();
        if(args is ["--frame-typing"])return FrameTyping.Run().GetAwaiter().GetResult();
        if(args is ["--private-form-timing"])return PrivateTypingTrial.Run(forms:true);
        if(args is ["--private-flow-check"])return PrivateTypingTrial.Run(flow:true);
        if(args is ["--private-typing-check"])return PrivateTypingTrial.Run();
        if(args is ["--form-browser" or "--old-form-browser"])return FormResponseStudy.Run(args[0]=="--old-form-browser").GetAwaiter().GetResult();
        if(args is ["--form-response-check"])return FormResponseStudy.Faults().GetAwaiter().GetResult();
        if(args is ["--shortcut-detours"])return WriteTrial.Shortcuts();
        if(args is ["--pattern-check"])return ImageImportTrial.PatternCheck();
        if(args is ["--paste-positions"])return ImageImportTrial.Positions();
        if(args is ["--paste-positions-extra"])return ImageImportTrial.Positions(true);
        if(args is ["--late-image-check"])return ImageImportTrial.LateChanges();
        if(args is ["--large-image-draft"])return ImageImportTrial.RunBoundaries(true);
        if(args is ["--private-image-boundaries"])return ImageImportTrial.RunBoundaries();
        if(args is ["--private-image-check"])return ImageImportTrial.Run();
        if(args is ["--private-clipboard-check"])return TransferChecks.PrivateStation();
        if(args is ["--document-check","robot"])return DocumentTrial.Run(Pace.Robot);
        if(args is ["--paste-check"])return WorkflowTrial.Run(Pace.Humanized,true);
        if(args is ["--paste-check","robot"])return WorkflowTrial.Run(Pace.Robot,true);
        if(args is ["--workflow-check","robot"])return WorkflowTrial.Run(Pace.Robot);
        if(args is ["--document-check"])return DocumentTrial.Run();
        if(args is ["--workflow-check"])return WorkflowTrial.Run();
        if(args is ["--text-route-plain"])return TextRoute.Run(noDraft:true).GetAwaiter().GetResult();
        if(args is ["--text-route-retry"])return TextRoute.Run(retryTest:true).GetAwaiter().GetResult();
        if(args is ["--text-route-changes"])return TextRoute.Run(changes:true).GetAwaiter().GetResult();
        if(args is ["--text-route-extra"])return TextRoute.Run(true).GetAwaiter().GetResult();
        if(args is ["--text-route"])return TextRoute.Run().GetAwaiter().GetResult();
        if(args is ["--transfer-click"])return TextTransferTrial.Run(click:true);
        if(args is ["--transfer-position"])return TextTransferTrial.Run(position:true);
        if(args is ["--early-transfer"])return TextTransferTrial.Run(early:true);
        if(args is ["--late-transfer"])return TextTransferTrial.Run(true);
        if(args is ["--text-transfer"])return TextTransferTrial.Run();
        if(args is ["--copy-receipt"])return CopyReceiptTrial.Run().GetAwaiter().GetResult();
        if(args is ["--capture-planner",var series])return CaptureTrials.Planner(series).GetAwaiter().GetResult();
        if(args is ["--capture-edges"])return CaptureEdgeTrial.Local();
        if(args is ["--browser-edges"])return CaptureEdgeTrial.Browser();
        if(args is ["--capture-policy"])return CaptureTrials.Policy();
        if(args is ["--capture-view",var folder])return CaptureTrials.Viewer(folder);
        if(args is ["--transfer-check"]){TransferChecks.Run();return 0;}
        if(args is ["--typing-device"])return TypingDevice.Run().GetAwaiter().GetResult();
        if(args is ["--boundary-study"])return BoundaryStudy.Run();
        if(args is ["--pair-study"])return PairStudy.Run();
        if(args is ["--typing-profile"])return TypingProfile.Run(false);
        if(args is ["--typing-profile-extra"])return TypingProfile.Run(true);
        if(args is ["--typing-distribution"])return TypingDistribution.Run();
        if(args is ["--form-transfer-planner-check"])return FormPlanner.Run(transfer:true).GetAwaiter().GetResult();
        if(args is ["--form-planner-check"])return FormPlanner.Run().GetAwaiter().GetResult();
        if(args is ["--navigation-planner-check"])return NavigationTrial.Planner().GetAwaiter().GetResult();
        if(args is ["--navigation-browser",var catalogue])return NavigationTrial.Browser(catalogue).GetAwaiter().GetResult();
        if(args is ["--navigation-cost",var sourceDir,var arm]&&arm is "control" or "live")
            return NavigationCostTrial.Run(sourceDir,arm=="live").GetAwaiter().GetResult();
        if(args is ["--navigation-signal"]){NavigationCostTrial.Faults().GetAwaiter().GetResult();return 0;}
        if(args is ["--navigation-pulse"])return NavigationTrial.Pulses().GetAwaiter().GetResult();
        if(args is ["--navigation-range"])return NavigationTrial.Range().GetAwaiter().GetResult();
        if(args is ["--navigation-check"])return NavigationTrial.Run().GetAwaiter().GetResult();
        if(args is ["--clock-digits"])return ReviewRace.Digits();
        if(args is ["--check-clock"])return ReviewRace.Browser(true);
        if(args is ["--review-browser"])return ReviewRace.Browser();
        if(args is ["--review-race"])return ReviewRace.Matrix();
        if(args is ["--clock-planner",var clockPace]&&clockPace is "human" or "robot")
            return ReviewRace.Planner(clockPace=="human",true).GetAwaiter().GetResult();
        if(args is ["--review-planner",var pace]&&pace is "human" or "robot")
            return ReviewRace.Planner(pace=="human").GetAwaiter().GetResult();
        if(args is ["--return-extra"])return ReturnPlanner.Run(true).GetAwaiter().GetResult();
        if(args is ["--return-planner"])return ReturnPlanner.Run().GetAwaiter().GetResult();
        if(args is ["--frame-resume"])return FrameTyping.Resume().GetAwaiter().GetResult();
        if(args is ["--write-returns"])return WriteTrial.Returns();
        if(args is ["--takeover-planner"])return TakeoverTrial.Planner().GetAwaiter().GetResult();
        if(args is ["--takeover-trial"])return TakeoverTrial.Run();
        if(args is ["--grip-faults"])return GripFaults.Run().GetAwaiter().GetResult();
        if(args is ["--browser-grip"])return BrowserGrip.Run().GetAwaiter().GetResult();
        if(args is ["--grip-geometry"])return GripChecks.Geometry();
        if(args is ["--compare-browser" or "--compare-main" or "--compare-other" or "--compare-near"])return CompareRoute.Run(args[0]).GetAwaiter().GetResult();
        if(args is ["--scan-browser" or "--scan-planner" or "--scan-extra" or "--scan-tail"])return ScanRoute.Run(args[0]).GetAwaiter().GetResult();
        if(args is ["--document-jumps"])return DocumentReading.Run(true);
        if(args is ["--document-reading"])return DocumentReading.Run();
        if(args is ["--reading-study"])return ReadingStudy.Run();
        if(args is ["--reading-browser" or "--reading-planner"])return ReadingStudy.Browser(args[0]=="--reading-planner").GetAwaiter().GetResult();
        if(args is ["--source-clock"])return ReferenceTrial.ClockMatrix().GetAwaiter().GetResult();
        if(args is ["--reference-guard"])return ReferenceTrial.Run();
        if(args is ["--reference-route",var group])return ReferenceTrial.Route(group).GetAwaiter().GetResult();
        if(args is ["--return-check"])return ReturnChecks.Run();
        if(args is ["--scene-planner-check"])return ScenePlanner.Run().GetAwaiter().GetResult();
        if(args is ["--attention-check"]){BehaviorChecks.Run();SceneChecks.Run();DeviceChecks.Run();EffortChecks.Run();return 0;}
        if(args is ["--model-check"])return BehaviorChecks.Simulate();
        if(args is ["--settings-preview",var preview]){Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);Application.EnableVisualStyles();return UiTrial.HiddenSettings(preview);}
        if(args is ["--settings-check"]){Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);Application.EnableVisualStyles();return UiTrial.HiddenSettings();}
        if(args is ["--input-check",..])return InputTrial.Main();
        if(args is ["--browser-check",..])return BrowserTrial.Main(args[1..]);
        AnswerTrial.Rules();
        TransferChecks.Run();
        Check(VisionSession.ActivityFor("type")=="Typing"&&VisionSession.ActivityFor("capture")=="Selecting"&&
            VisionSession.ActivityFor("sample private information")=="Checking","robot activity labels never display the input content");
        const string tap="""{"op":"click","x":200,"y":110}""";
        Check(Valid("["+string.Join(',',Enumerable.Repeat(tap,8))+"]"),"eight visual actions");
        Check(!Valid("["+string.Join(',',Enumerable.Repeat(tap,9))+"]"),"reject excessive batches");
        Check(Valid("""[{"op":"key","value":"ctrl+t"},{"op":"type","value":"public reference"},{"op":"key","value":"enter"}]"""),"compact keyboard sequence");
        Check(Valid("""[{"op":"drag","x":4,"y":5,"x2":80,"y2":30},{"op":"scroll","x":5,"y":5,"amount":-3}]"""),"drag and scroll schema");
        foreach(string bad in new[]{"[]","[null]","{}","null","[1]","[{}]",
            """[{"op":"shell","value":"test"}]""","""[{"op":"click","x":1}]""",
            """[{"op":"open","value":"C:\\unknown.exe"}]""","""[{"op":"switch","slot":0}]""",
            """[{"op":"click","x":1,"y":2,"target":4}]""","""[{"op":"click","x":1,"y":2,"op":"move"}]""",
            """[{"op":"see","x":15,"y":20}]""","""[{"op":"key","value":"win+r"}]""","""[{"op":"type","value":"javascript:1"}]""",
            """[{"op":"type","value":"a"},{"op":"done","value":"finished"}]""",
            """[{"op":"wait","amount":2501}]""","""[{"op":"scroll","amount":11,"x":1,"y":1}]"""})
            Check(!Valid(bad),"reject invalid or unsafe JSON "+bad);
        foreach(var command in new[]{"win+r","alt+f4","f8","escape","ctrl+alt+delete","ctrl+shift+i"})
            Check(!Chords.All.ContainsKey(command),"shortcut unavailable "+command);
        foreach(var command in Chords.All)
            Check(command.Value.Length is >=1 and <=3&&command.Value.All(k=>k>0&&k!=27&&k!=119),"key chord "+command.Key);
        foreach(string v in new[]{"\u200b=HYPERLINK()","a\t=WEBSERVICE(A1)","file:///C:/foo","\\\\host\\folder","https://x@site.test","http://127.0.0.1","password: example","powershell test"})
            Check(!InputRules.Literal(v),"blocked literal "+v);
        Check(InputRules.Literal("a\t2\nb\t-3.2"),"plain text, tabs and negative values");
        foreach(string v in new[]{"=SUM(A1:A4)","- first\n- second","@team","C:\\Users\\Public\\notes.txt"})
            Check(InputRules.Literal(v),"ordinary content can be typed "+v);
        foreach(var command in new[]{"ctrl+s","ctrl+c","ctrl+v","ctrl+x","delete","backspace"})
            Check(Chords.All.ContainsKey(command),"editing shortcut "+command);
        Check(new VisualAction("key","ctrl+s").Boundary&&new VisualAction("key","ctrl+enter").Boundary,"look again after saving or submitting");
        foreach(string v in new[]{"Reserve the table, don't change the date","Highlight the header row in yellow","Resume o texto sem mudar o tom"})
            Check(!InputRules.Observe(v),"limits on the work still allow it "+v);
        foreach(string v in new[]{"How to run a marathon","Log in or continue as guest","Payment options - Hotels"})
            Check(!WindowContext.Protected("chrome",v,""),"ordinary page title "+v);
        Check(WindowContext.Protected("explorer","Run",""),"Run dialog stays off limits");
        var main=new WindowContext(5,50,1,1,null);
        Check(Desktop.Follows(main with{Window=6},main,0,false,false),"follow a dialog of the same program");
        Check(Desktop.Follows(new(7,70,2,1,null),main,5,false,false),"follow an owned dialog");
        Check(Desktop.Follows(new(7,70,2,1,null),main,0,true,true),"follow a window the task opened");
        Check(!Desktop.Follows(new(7,70,2,1,null),main,0,true,false)&&!Desktop.Follows(new(7,70,2,1,null),main,0,false,true),"never follow the user into another program");
        Check(VisionSession.LayoutFree(new("key","ctrl+l"))&&VisionSession.LayoutFree(new("done"))&&
            !VisionSession.LayoutFree(new("key","enter"))&&!VisionSession.LayoutFree(new("type","x"))&&!VisionSession.LayoutFree(new("click")),"only fixed navigation skips the layout comparison");
        var nudges=new RecoveryBudget();
        for(int i=0;i<6;i++)Check(nudges.RetryHandback(),"continue after interruption "+(i+1));
        Check(!nudges.RetryHandback(),"repeated interruptions without progress stop");
        nudges.Completed("click");Check(nudges.RetryHandback(),"progress resets interruptions");
        Check(InputRules.Guide("Me mostre onde fica a opção"),"guide explicitly requested");
        Check(InputRules.Observe("Mostre onde clicar")&&InputRules.Observe("sem clicar"),"guidance and no-click request");
        Check(InputRules.NoScreen("Não use a tela"),"no implicit screen permission");
        Check(InputRules.Paste("Tire um print e cole aqui")&&!InputRules.Paste("Tire um print sem colar"),"image paste opt in");
        Check(InputRules.Sensitive("Confirm purchase")&&InputRules.Sensitive("Excluir")&&!InputRules.Sensitive("next"),"sensitive controls");
        Check(WindowContext.Protected("cmd","test","")&&WindowContext.Protected("dummy","Enter password",""),"sensitive windows");
        Check(new VisualAction("key","enter").Boundary&&new VisualAction("scroll").Boundary,"observation barriers");
        Check(new VisualAction("zoom").Read&&!new VisualAction("drag").Read,"passive mode classification");
        using var b=new Bitmap(500,300);
        using var g=Graphics.FromImage(b);
        g.Clear(Color.White);
        var bounds=new Rectangle(-1000,200,1000,600);
        Frame FrameOf()=>Frame.Encode(b,1,12,bounds);
        var image=FrameOf() with{Bounds=bounds};
        VisualAction[] Launch(string address)=>[new("open","Chrome"),new("key","ctrl+l"),new("type",address),new("key","enter")];
        Check(ResultReview.CheckStart(1,true,false,true,false,false)&&
            !ResultReview.CheckStart(2,true,false,true,false,false)&&
            !ResultReview.CheckStart(1,true,true,true,false,false)&&
            !ResultReview.CheckStart(1,true,false,false,false,false)&&
            !ResultReview.CheckStart(1,true,false,true,true,false)&&
            !ResultReview.CheckStart(1,true,false,true,false,true),"one bounded empty-screen reconsideration in Auto only");
        var route=VisualAction.Parse("""[{"op":"open","value":"Chrome"},{"op":"visit","value":"https://example.org/path","readAhead":true}]""");
        var expanded=VisualAction.ExpandVisit(route,false);
        Check(InputPacing.LaunchAddress(expanded)&&expanded[^1].ReadAhead,"direct read uses guarded browser launch and keyboard");
        foreach(string destinationPoint in new[]{"file:///foo","http://example.org","https://a@foo.org","https://127.0.0.1","https://localhost/","https://example.local/","https://example.org:90/","https://example.org/path with space","https://10.0.0.2/path"})
            Check(!InputPacing.PublicAddress(destinationPoint),"blocked public route "+destinationPoint);
        Check(!Valid("""[{"op":"visit","value":"https://example.org/"},{"op":"click","x":7,"y":8}]"""),"no blind click on destination");
        Check(!Valid("""[{"op":"open","value":"Notepad"},{"op":"visit","value":"https://example.org/"}]"""),"no visit in an editor");
        StreamChecks(image);
        LandingChecks.Run();
        DraftCorrectionChecks.Run().GetAwaiter().GetResult();
        HumanHabitChecks.Run().GetAwaiter().GetResult();
        Check(Valid("""[{"op":"click","x":120,"y":79,"readAhead":true}]"""),"paired browser click");
        Check(Valid("""[{"op":"key","value":"enter","readAhead":true}]"""),"paired browser address");
        foreach(var (sent,more) in new[]{("""[{"op":"scroll","x":5,"y":6,"amount":-6,"readAhead":true}]""",true),
            ("""[{"op":"click","x":5,"y":6,"readAhead":true},{"op":"scroll","x":5,"y":6,"amount":-6}]""",false),
            ("""[{"op":"type","value":"words","readAhead":true}]""",false)}){
            var tidy=VisualAction.Tidy(sent,false,out bool wants);
            Check(!Valid(sent)&&Valid(tidy)&&wants==more&&!tidy.Contains("readAhead"),"a misplaced reading hint does not cost a decision");
        }
        foreach(string kept in new[]{"""[{"op":"click","x":5,"y":6,"readAhead":true}]""","""[{"op":"key","value":"enter","readAhead":true}]""","""[{"op":"scroll","x":5,"y":6,"amount":-60,"readAhead":true}]""","""[{"op":"shell","value":"a","readAhead":true}]""","nonsense \"readAhead\""})
            Check(Valid(VisualAction.Tidy(kept,false,out _))==Valid(kept.Contains("-60")?"[]":kept),"other rules stay as strict");
        const string step="""[{"op":"click","x":5,"y":6},{"op":"see"}]""";
        foreach(var taskSpeed in new[]{Pace.Robot,Pace.Humanized}){
            var policy=new TaskPolicy(taskSpeed);
            var page=new WindowContext(1,1,1,1,new AppSpec("test",IsBrowser:true));
            Check(policy.Browser(page)&&!policy.Browser(page with{App=null}),taskSpeed+" browser checks require a browser");
            foreach(var provider in new[]{Provider.Subscription,Provider.Api}){
                var reply=policy.NormalizeReply("Here goes. "+step,provider,false,out var more);
                Check(reply==step&&Valid(reply)&&!more,taskSpeed+" shares checked command parsing with "+provider);
                var scroll=policy.NormalizeReply("""{"op":"scroll","x":5,"y":6,"amount":-4,"readAhead":true}""",provider,false,out more);
                Check(more&&Valid(scroll)&&!scroll.Contains("readAhead"),taskSpeed+" keeps a wrapped scroll without invalid hints");
                Check(!Valid(policy.NormalizeReply("First "+step+" then "+step,provider,false,out _))&&
                    !Valid(policy.NormalizeReply("""I will. [{"op":"shell","value":"x"}]""",provider,false,out _)),
                    taskSpeed+" rejects ambiguous replies and unknown commands");
            }
            Check(!Valid(policy.NormalizeReply("Here goes. "+step,Provider.Terra,false,out _)),taskSpeed+" keeps strict Terra replies");
            Check(policy.ExtraViews(0,true,true,true)==0&&policy.ExtraViews(1,true,false,false)==1,
                taskSpeed+" only reads ahead following a scroll");
        }
        var paced=new TaskPolicy(Pace.Humanized);
        Check(paced.ExtraViews(2,true,true,true)==1&&paced.ExtraViews(2,false,true,false)==0,
            "Human pairs one reading view and leaves exact wheel counts alone");
        var instant=new TaskPolicy(Pace.Robot);
        Check(instant.ExtraViews(1,true,false,true)==3&&instant.ExtraViews(2,true,false,false)==3&&
            instant.ExtraViews(1,false,false,false)==0&&instant.ExtraViews(2,false,false,false)==2&&
            instant.ExtraViews(1,false,true,false)==2,"Robot keeps existing short, extended and inferred read lengths");
        Check(!new TaskPolicy(Pace.Balanced).Enabled&&new TaskPolicy(Pace.Quick).NormalizeReply(
            "Next "+step,Provider.Api,false,out _)=="Next "+step,"lab speeds keep their original scope");
        string ticks=new((char)96,3);
        foreach(string wrapped in new[]{"I will open the list.\n\n"+step,"Next step:\n"+ticks+"json\n"+step+"\n"+ticks})
            Check(VisualAction.Unwrap(wrapped)==step&&Valid(step),"a sentence before the commands does not cost a decision");
        Check(Valid(VisualAction.Unwrap("""{"op":"done","value":"Sent once."}""")),"one command without a list is accepted");
        foreach(string other in new[]{"The form was sent.",step+" was my plan.","First "+step+" then "+step,"See [{\"name\":1}]","","{}"})
            Check(VisualAction.Unwrap(other)==other&&!Valid(other),"other text is never read as commands");
        Check(!Valid(VisualAction.Unwrap("""Now this. [{"op":"shell","value":"a"}]""")),"unwrapped commands follow the same rules");
        Check(VisualAction.Shape("""[{"op":"type","value":"private words","colour":1}]""")=="1: type(colour)","the log names the form of a reply, never its content");
        Check(!Valid("""[{"op":"type","value":"words","readAhead":true}]"""),"never read ahead on arbitrary text");
        Check(!Valid("""[{"op":"click","x":120,"y":79,"readAhead":true},{"op":"see"}]"""),"read ahead only at navigation boundary");
        Check(InputPacing.AddressSequence(Launch("https://example.org"),1),"group ordinary navigation");
        Check(!InputPacing.AddressSequence(Launch("https://example.org"),-1)&&
            !InputPacing.AddressSequence(Launch("https://example.org"),2)&&
            !InputPacing.AddressSequence([new("key","ctrl+f"),new("type","hello"),new("key","enter")],0),
            "no address handling for other fields");
        for(int mask=0;mask<128;mask++){
            bool Set(int bit)=>(mask&(1<<bit))!=0;
            bool ok=InputPacing.ReadNext(Set(0),Set(1),Set(2),Set(3),Set(4),Set(5),Set(6)?RecoveryBudget.Actions:0);
            if(ok!=(mask==27))throw new Exception("invalid reading guard: "+mask);
        }
        Check(true,"all 128 permission, focus, fragment and budget combinations for reading ahead");
        Check(InputPacing.FragmentBefore(Launch("https://example.org/#intro"),3)&&
            !InputPacing.FragmentBefore(Launch("https://example.org/"),3)&&
            !InputPacing.FragmentBefore(Launch("https://example.org/#intro"),0),"allow layout time for anchored links");
        var thumb=VideoFeed.Thumbnail(image);
        var same=new VideoSample(100,image,thumb,true);
        var packet=VisionPacket.Pack(VideoMode.Hybrid,[same,same with{Ms=300}],image,image,310);
        Check(packet.Kind=="sharp"&&packet.Images.Single()==image.Jpeg,"drop exact motion duplicates, preserve sharp view");
        Check(InputPacing.LaunchAddress(Launch("https://example.org/doc")),"direct HTTPS launch");
        Check(!InputPacing.LaunchAddress(Launch("http://example.org")),"reject non HTTPS launch batch");
        Check(!InputPacing.LaunchAddress(Launch("https://a@example.org")),"reject credentials in launch");
        Check(!InputPacing.LaunchAddress(Launch("file:///doc")),"reject local navigation in launch");
        Check(!InputPacing.LaunchAddress([..Launch("https://example.org"),new("key","tab")]),"no extra actions on new browser");
        Check(!InputPacing.LaunchAddress([new("open","Chrome"),new("type","hello")]),"no unverified typing after launch");
        var owner=new WindowContext(image.Handle,image.Pid,1,4,null);
        var previousScreen=SharedView.From(owner,image,20);
        Check(previousScreen.Eligible(owner,200)&&previousScreen.Matches(FrameOf()),"same-owner recent frame");
        Check(!previousScreen.Eligible(owner,91000),"expire old follow-up digest");
        Check(!previousScreen.Eligible(owner with{TitleStamp=9},200),"reject different caption");
        Check(!previousScreen.Eligible(owner with{ThreadId=2},200),"reject new window thread");
        Check(!previousScreen.Matches(image with{Jpeg=[2,3]}),"reject changed follow-up pixels");
        Check(!previousScreen.Matches(image with{Bounds=Rectangle.Empty}),"reject moved follow-up");
        Check(!previousScreen.Matches(image with{Handle=42})&&!previousScreen.Matches(image with{Pid=11}),"reject different follow-up owners");
        Check(InputPacing.EmptyViewport(image),"blank document waits for content");
        g.FillRectangle(Brushes.Black,90,100,220,45);
        Check(!InputPacing.EmptyViewport(FrameOf()),"rendered document proceeds");
        FormReviewChecks.Run(owner,image,FrameOf());
        ScanPairChecks.Run().GetAwaiter().GetResult();
        ReadingStudy.Rules();
        ReadingStudy.Delivery().GetAwaiter().GetResult();
        WheelViewChecks.Run().GetAwaiter().GetResult();
        DropRoomChecks.Run();
        TextReviewChecks.Run();
        TransferPlanChecks.Run();
        CutChecks.Run();
        ClickReceiptChecks.Run();
        SelectionFindingsChecks.Run();
        TaskCadenceChecks.Run();
        ReadingExtentChecks.Run();
        ReviewEstimateChecks.Run();
        TaskForecastChecks.Run();Task.Run(NaturalPaceChecks.Run).GetAwaiter().GetResult();
        WindowPickChecks.Run();
        EntryReviewChecks.Run();
        ReviewWindowTrial.Rules().GetAwaiter().GetResult();
        EntryScopeStudy.Rules();
        g.Clear(Color.White);
        using(var canceled=new CancellationTokenSource()){
            canceled.Cancel();
            Check(InputPacing.Wheel(Pace.Balanced,Environment.TickCount64,null,canceled.Token).IsCanceled,"wheel wait is cancellable");
        }
        ReviewRace.Rules(owner,image);
        var verify=new ResultReview();
        Check(!verify.Identical(image),"no reuse without draft");
        Check(verify.Defer("answer",true,1,image)&&verify.Identical(FrameOf()),"review identical image only");
        Check(!verify.Identical(image with{Pid=42})&&!verify.Identical(image with{Handle=42}),"no cross-owner reuse");
        Check(!verify.Identical(image with{Bounds=Rectangle.Empty}),"no changed bounds reuse");
        Check(!verify.Identical(image with{Jpeg=[1,2]}),"no changed frame reuse");
        verify.Continued();
        Check(!verify.Identical(image),"new actions invalidate review frame");
        Check(Valid("""[{"op":"verified"}]"""),"single confirmation");
        Check(Valid("""[{"op":"verified","incidentalClock":true}]""")&&
            !Valid("""[{"op":"done","value":"answer","incidentalClock":true}]""")&&
            !Valid("""[{"op":"click","x":10,"y":5,"incidentalClock":true}]""")&&
            !Valid("""[{"op":"verified","incidentalClock":true,"box":[1,2,45,67]}]"""),
            "only verified may flag a review clock and may never select an exclusion region");
        Check(Valid("""[{"op":"switch","slot":2,"sourceClock":true}]""")&&
            !Valid("""[{"op":"switch","slot":2,"sourceClock":true},{"op":"see"}]""")&&
            !Valid("""[{"op":"key","value":"ctrl+tab","sourceClock":true}]""")&&
            !Valid("""[{"op":"switch","slot":2,"incidentalClock":true}]""")&&
            !Valid("""[{"op":"open","value":"Chrome","sourceClock":true}]""")&&
            !Valid("""[{"op":"verified","sourceClock":true}]"""),"source clock confined to a sole switch");
        Check(!Valid("""[{"op":"verified"},{"op":"key","value":"enter"}]"""),"no actions alongside verification");
        Check(!Valid("""[{"op":"verified","value":"skip"}]"""),"no alternate text alongside verification");
        Check(RecoveryBudget.Summary("""[{"op":"verified"}]""")==null,"verification cannot replace partial report");
        Check(Desktop.DraftCaption("*Lake - Editor","Lakevi"),"typed caption prefix");
        Check(Desktop.DraftCaption("*Lake view - Editor","Lake view\nSecond"),"title from first line");
        Check(!Desktop.DraftCaption("*Second - Editor","Lake view\nSecond"),"ignore later lines");
        Check(!Desktop.DraftCaption("*Other - Editor","Lake"),"reject unrelated title");
        Check(!Desktop.DraftCaption("*Lake view - Editor","Lake"),"cannot predict future title");
        Check(!Desktop.DraftCaption("*","Lake"),"reject empty title");
        Check(Desktop.YieldEvery(Pace.Detailed)==1&&Desktop.YieldEvery(Pace.Balanced)==4&&Desktop.YieldEvery(Pace.Humanized)==1,"bounded input cadence");
        var humanA=new HumanInput(867);
        var humanB=new HumanInput(867);
        var origin=new Point(80,90);
        var targetPoint=new Point(930,610);
        var path=humanA.Pointer(origin,targetPoint);
        Check(path.At(0)==origin&&path.At(1)==targetPoint,"curved pointer preserves exact endpoints");
        Check(path.At(.5)!=new Point((origin.X+targetPoint.X)/2,(origin.Y+targetPoint.Y)/2),"curved pointer is not a straight line");
        var twin=humanB.Pointer(origin,targetPoint);
        Check(path.Milliseconds==twin.Milliseconds&&Enumerable.Range(0,21).All(i=>path.At(i/20d)==twin.At(i/20d)),"seeded motion is reproducible");
        foreach(var (far,tick) in new[]{(new Point(3,2),15d),(new Point(40,0),15d),(new Point(480,180),10d),(new Point(1800,900),15d),(new Point(3600,200),16d),(new Point(900,500),250d)}){
            var stroke=humanA.Pointer(new(0,0),far);
            var at=new Point(0,0);
            double longest=0,elapsed=0;
            int calls=0;
            while(at!=far&&calls<2000){
                // Every seventh sample arrives very late, as with a stalled timer.
                elapsed+=++calls%7==0?300:tick;
                var next=stroke.Next(elapsed);
                longest=Math.Max(longest,Math.Sqrt(Math.Pow(next.X-at.X,2)+Math.Pow(next.Y-at.Y,2)));
                at=next;
            }
            Check(at==far&&longest<=75,$"delayed samples stay short and arrive ({far.X},{far.Y}: {longest:F0} px)");
        }
        Check(humanA.Pointer(origin,origin).Milliseconds==0,"stationary pointer has no travel delay");
        int[] gaps=[..Enumerable.Range(1,250).Select(i=>humanA.CharacterGap(new string('a',251),i))];
        Check(gaps.All(g=>g>=35)&&gaps.Distinct().Count()>40&&gaps.Average()>65,"typing has varied per-character cadence");
        Check(Enumerable.Range(0,500).Select(_=>(Gap:humanA.CharacterGap("aa",1),0)).All(x=>humanA.CharacterHold(x.Gap) is var hold&&hold>=20&&hold<x.Gap),"keys are held and released before the next one");
        Check(humanA.ButtonHold()>=48&&humanA.DoubleClickGap()>62,"mouse buttons are held long enough to register");
        Check(Enumerable.Range(0,80).SelectMany(_=>humanA.Scroll(-5).Skip(1)).Select(t=>t.Pause).Distinct().Count()>20,"wheel ticks are individually timed");
        Check(humanA.ReadingMilliseconds(image) is >=250 and <=2600,"reading interval is bounded");
        Check(InputPacing.WheelMinimum(Pace.Detailed)==430&&InputPacing.WheelMinimum(Pace.Balanced)<215,"faster wheel retains detailed option");
        Check(new[]{1280,1920,3840,5120,7680,65536}.All(size=>Enumerable.Range(0,size).All(x=>
            (long)Desktop.AbsoluteCoordinate(x-1920,-1920,size)*size/65536==x)),"instant native motion maps every pixel including offset monitors");
        Check(Desktop.WordReplacement("Delta ")&&Desktop.WordReplacement("Delta")&&!Desktop.WordReplacement("Delta  ")&&
            !Desktop.WordReplacement(" Delta")&&!Desktop.WordReplacement(" ")&&!Desktop.WordReplacement("Delta\t"),
            "allow one shared trailing separator in a targeted replacement only");
        Check(Desktop.NarrowEdit("Edit only the requested part.")&&Desktop.NarrowEdit("Replace only this word.")&&
            !Desktop.NarrowEdit("Replace only the spaces.")&&!Desktop.NarrowEdit("Write some words.")&&
            Desktop.Word("Málaga")&&!Desktop.Word("Delta ")&&!Desktop.Word("A B"),"word edge guard requires a narrow edit and a plain token");
        Check(Desktop.EntryProgress("one two",3,"on")==Desktop.EntryStatus.Pending&&
            Desktop.EntryProgress("one two",3,"one")==Desktop.EntryStatus.Present&&
            Desktop.EntryProgress("one two",3,"one ")==Desktop.EntryStatus.Mismatch&&
            Desktop.EntryProgress("one two",3,"ox")==Desktop.EntryStatus.Mismatch,"only intact, delayed prefixes may be rechecked");
        Check(InputPacing.EntryStart(new("click"),new("type","sample"),1000)==1000&&
            InputPacing.EntryStart(new("key","end"),new("type","sample"),1000)==1000&&
            InputPacing.EntryStart(new("key","enter"),new("type","sample"),1000)==null&&
            InputPacing.EntryStart(new("click"),new("wait",Amount:300),1000)==null&&
            InputPacing.EntryStart(new("type","sample"),new("type","sample"),1000)==null&&
            InputPacing.EntryStart(new("click"),null,1000)==null,
            "entry preparation overlaps only a preceding click or non-boundary key in the same batch");
        Check(InputPacing.PreparedTransition(405,280)==150&&InputPacing.PreparedTransition(405,185)==220&&
            InputPacing.PreparedTransition(125,280)==125&&InputPacing.PreparedTransition(405,0)==405&&
            InputPacing.PreparedTransition(0,280)==0,"verified return overlaps preparation without adding waits");
        var refocus=InputPacing.EntryStart(new("click"),new("key","End"),1000,new("type","suffix"));
        var actualEnd=InputPacing.EntryStart(new("key","end"),new("type","suffix"),1250);
        Check(refocus==1000&&InputPacing.EntryRemaining(410,refocus,1340)==70&&
            actualEnd==1250&&InputPacing.EntryRemaining(410,actualEnd,1340)==320,
            "only an omitted End keeps the refocus overlap, a real End resets it");
        Check(InputPacing.EntryStart(new("click"),new("key","end"),1000)==null&&
            InputPacing.EntryStart(new("click"),new("key","home"),1000,new("type","suffix"))==null&&
            InputPacing.EntryStart(new("click"),new("key","end"),1000,new("wait",Amount:250))==null&&
            InputPacing.EntryStart(new("key","left"),new("key","end"),1000,new("type","suffix"))==null,
            "a provisional release requires the exact click, End, literal sequence");
        var directState=new SessionBehavior(178);
        directState.Begin("Copy exactly lab notes",false);
        int Lead(string text,params VisualAction[] plan)=>InputPacing.DirectLead(directState.Hands,text,plan,860);
        var plainLine=new VisualAction("type","lab notes");
        Check(Lead("Copy exactly lab notes",plainLine)==860&&
            InputPacing.DirectRemaining(633,860,true)==150&&InputPacing.DirectRemaining(633,50,true)==583&&
            InputPacing.DirectRemaining(633,860,false)==633&&InputPacing.DirectRemaining(98,860,true)==98,
            "known direct text overlaps only time already spent deciding with a final hand transition");
        Check(Lead("Copy lab NOTES",plainLine)==0&&Lead("Copy lab notes",new("click"),plainLine)==0&&
            Lead("Copy lab notes",plainLine,new("key","enter"))==0&&
            Lead("Copy lab.notes",new VisualAction("type","lab.notes"))==0&&
            InputPacing.DirectLead(null,"Copy lab notes",[plainLine],860)==0,
            "unknown text, complex input, multi-action plans and Robot have no direct preparation");
        directState.Trouble(RecoveryCause.Layout);
        Check(Lead("Copy lab notes",plainLine)==0,"recovery has no direct preparation");
        directState.Begin("Search for 'lab notes'",false);
        Check(Lead("Search for 'lab notes'",plainLine)==860&&Lead("Search for \"lab notes\"",plainLine)==860&&
            Lead("Search for lab notes",plainLine)==0&&Lead("Search for 'lab notes today'",plainLine)==0&&
            Lead("Search for 'lab notes'",plainLine,new("key","enter"))==0&&
            Lead("Search for 'room 14'",new VisualAction("type","room 14"))==0,
            "only an already quoted single lookup can use planner time");
        directState.Trouble(RecoveryCause.Interrupted);
        Check(Lead("Search for 'lab notes'",plainLine)==0,"interrupted lookup cannot use earlier planning");
        directState.Begin("Write lab notes",false);
        Check(Lead("Write lab notes",plainLine)==0,"composition retains full preparation");
        Check(InputPacing.EntryRemaining(344,1000,1230)==114&&InputPacing.EntryRemaining(344,1000,1640)==0&&
            InputPacing.EntryRemaining(344,null,2000)==344&&InputPacing.EntryRemaining(344,1000,940)==344,
            "no double billing for focus and orientation, no negative or inherited delay");
        Check(InputPacing.Remaining(160,390,180)==210&&InputPacing.Remaining(440,120,110)==330&&
            InputPacing.Remaining(160,390,455)==0,"natural pauses overlap rendering and retain technical minima");
        Check(InputPacing.Transition(Pace.Robot,null,new("click"),null,Environment.TickCount64,null,default).IsCompletedSuccessfully&&
            InputPacing.Transition(Pace.Robot,null,new("scroll"),null,Environment.TickCount64,null,default).IsCompletedSuccessfully,
            "Robot transitions with no outstanding readiness check complete synchronously");
        Check(Desktop.Travel(Pace.Robot,Point.Empty,new(1250,720))==0&&InputPacing.WheelMinimum(Pace.Robot)==0&&
            new VisualAction[]{new("type","text"),new("paste"),new("click"),new("drag"),new("key","ctrl+t"),new("key","enter")}
                .All(a=>InputPacing.Delay(a,Pace.Robot,false)==0&&InputPacing.Delay(a,Pace.Robot,true)==0),
            "Robot has no travel, wheel or post-action timer");
        Check(new Desktop(default,Pace.Robot,new SessionBehavior(77).Hands).Human==null&&
            new Desktop(default,Pace.Humanized).Human!=null,"Robot never inherits a human pacing profile");
        Check(InputPacing.Wheel(Pace.Robot,Environment.TickCount64,null,default).IsCompletedSuccessfully&&
            InputPacing.Wheel(Pace.Robot,Environment.TickCount64,null,new CancellationToken(true)).IsCanceled,
            "immediate wheel preserves cancellation");
        Check(InputPacing.Delay(new("paste"),Pace.Humanized,false)==0&&InputPacing.Delay(new("paste"),Pace.Robot,false)==0,
              "verified paste does not add another fixed settling delay");
        Check(InputPacing.Delay(new("paste"),Pace.Balanced,false)==440,"preserve clipboard wait");
        Check(InputPacing.AddressCommit(new("type","abc"),new("key","Enter")),"address commit sequence");
        Check(!InputPacing.AddressCommit(new("key","tab"),new("key","enter")),"no other address continuation");
        Check(!InputPacing.AddressCommit(new("type","abc"),new("key","ctrl+enter")),"no submit chord");
        Check(InputPacing.Navigation(new("key","ENTER"))&&!InputPacing.Navigation(new("type","enter")),"navigation barrier");
        var action=VisualAction.Parse("["+tap+"]")[0];
        Check(Desktop.Locate(image,200,110)==new Point(-599,421),"scale and negative monitor origin");
        Check(Geometry.Zone(image,[10,20,60,70])==new Rectangle(-980,240,100,100),"box projection");
        Check(!new VisualAction("drag",X:1,Y:1,X2:500,Y2:2).Fits(image),"reject drag leaving image");
        Check(!new VisualAction("zoom",Box:[20,20,0,0]).Fits(image),"reversed box rejected");
        Check(!Desktop.Stable(image,image with{Pid=542},action),"process replaced");
        Check(!Desktop.Stable(image,image with{Bounds=Rectangle.Empty},action),"window moved");
        g.FillRectangle(Brushes.Red,20,20,12,12);
        Check(Desktop.Stable(image,FrameOf(),action),"remote minor change preserves target");
        g.FillRectangle(Brushes.Black,178,98,34,25);
        Check(!Desktop.Stable(image,FrameOf(),action),"changed target interrupts batch");
        g.Clear(Color.Black);
        Check(!Desktop.Stable(image,FrameOf(),action),"new layout requires observation");
        Rectangle[] screens=[new(-1920,190,1920,1080),new(0,0,2560,1440)];
        Check(!Desktop.OnDisplay(screens,new(-70,120)),"gap between offset monitors");
        Check(Desktop.OnDisplay(screens,new(-70,190)),"upper edge of secondary monitor");
        Check(Desktop.OnDisplay(screens,new(0,0)),"primary display origin");
        foreach(string request in new[]{"Edite uma parte sem alterar o restante","Replace x without changing anything else",
                "Negrito aqui, sem modificar os demais elementos", "Change this without editing the other sections"}){
            Check(InputRules.Scope(request,true)==(false,true),"scoped preservation constraint");
            Check(InputRules.Scope(request,false)==(true,false),"user observation mode takes precedence");
        }
        foreach(string request in new[]{"Sem alterar nada", "do not change this", "sem alterar o restante, sem clicar",
               "Don't change anything else. Do not modify the document.", "sem mudar a janela", "read only", "NEVER edit anything"})
            Check(InputRules.Observe(request),"explicit observation constraint "+request);
        CaptureEdgeTrial.Rules();
        CaptureTrials.ReviewRules();
        InlineTrial.Rules();
        PrivateWordTrial.Rules();WordTargetTrial.Rules();WordPairTrial.Rules();TextTransferTrial.Rules();ReferenceTrial.Rules();
        Check(GripChecks.Geometry()==0,"native grip requires current geometry");
        bool IncompleteUnit(int prefix,int count){
            try{Desktop.NativeInsertion.Total("a\U0001F4DAz",prefix,count);return false;}catch(Handoff){return true;}
        }
        Check(IncompleteUnit(0,2)&&IncompleteUnit(2,1)&&IncompleteUnit(1,4)&&
            !IncompleteUnit(1,2)&&!IncompleteUnit(3,1),"native returns reject split surrogate boundaries and excess delivery");
        BoundaryStudy.Rules();
        PairStudy.Rules();
        TypingProfile.Rules();
        FrameTyping.Rules();
        CheckTiming.Rules();
        FormTimingTrial.Rules();
        FidelityChecks.Run();
        BehaviorChecks.Run();
        SceneChecks.Run();
        Check(ReturnChecks.Run()==0,"detours, receipt lifetime and sustained return checks");
        DeviceChecks.Run();
        TakeoverTrial.Rules();
        WriteTrial.Rules();
        EffortChecks.Run();
        Task.Run(SharedMouseChecks.Run).GetAwaiter().GetResult();
        CaptureChecks();
        RecoveryChecks();
        var review=new ResultReview();
        Check(!review.Defer("chat",false,1),"no extra screen request for chat");
        Check(review.Defer("draft",true,2)&&review.Draft=="draft","visual result requires review");
        Check(!review.Defer("verified",true,3),"review result is returned");
        review.Continued();
        Check(review.Draft==null&&review.Defer("revised",true,5),"new actions invalidate draft");
        review.Continued();
        Check(!review.Defer("end",true,8),"bound repeated reviews");
        var area=new System.Windows.Rect(10,20,140,35);
        Check(Desktop.SameEditorRegion(area,area,Rectangle.Empty),"editor transition in place");
        Check(Desktop.SameEditorRegion(area,System.Windows.Rect.Empty,new(14,22,120,29)),"verified child editor");
        Check(!Desktop.SameEditorRegion(area,System.Windows.Rect.Empty,new(0,0,900,900)),"no app-wide editor fallback");
        Check(!Desktop.SameEditorRegion(area,new(400,20,200,40),new(14,22,120,29)),"do not cross fields");
        using var msg=JsonDocument.Parse("""{"inputTokens":95,"cachedInputTokens":40,"outputTokens":5,"totalTokens":100}""");
        var tokens=TokenUsage.Terra(msg.RootElement);
        Check(tokens.Input==55&&tokens.Reads==40&&tokens.Total==100,"cache counted once");
        Check((tokens+tokens-tokens)==tokens,"multi-turn usage delta");
        Console.WriteLine($"{count} checks passed.");
        return 0;
    }
}
