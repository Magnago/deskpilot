using DeskPilot;
using System.Text.Json;
using System.Drawing;
using System.Windows.Forms;

static class Checks
{
    static int count;
    static void Check(bool ok,string title){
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
        if(args is ["--settings-check"]){Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);Application.EnableVisualStyles();return UiTrial.HiddenSettings();}
        if(args is ["--input-check",..])return InputTrial.Main();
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
        Check(Valid("""[{"op":"click","x":120,"y":79,"readAhead":true}]"""),"paired browser click");
        Check(Valid("""[{"op":"key","value":"enter","readAhead":true}]"""),"paired browser address");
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
        g.Clear(Color.White);
        using(var canceled=new CancellationTokenSource()){
            canceled.Cancel();
            Check(InputPacing.Wheel(Pace.Balanced,Environment.TickCount64,null,canceled.Token).IsCanceled,"wheel wait is cancellable");
        }
        var verify=new ResultReview();
        Check(!verify.Identical(image),"no reuse without draft");
        Check(verify.Defer("answer",true,1,image)&&verify.Identical(FrameOf()),"review identical image only");
        Check(!verify.Identical(image with{Pid=42})&&!verify.Identical(image with{Handle=42}),"no cross-owner reuse");
        Check(!verify.Identical(image with{Bounds=Rectangle.Empty}),"no changed bounds reuse");
        Check(!verify.Identical(image with{Jpeg=[1,2]}),"no changed frame reuse");
        verify.Continued();
        Check(!verify.Identical(image),"new actions invalidate review frame");
        Check(Valid("""[{"op":"verified"}]"""),"single confirmation");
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
            Check(at==far&&longest<=36,$"delayed samples stay short and arrive ({far.X},{far.Y}: {longest:F0} px)");
        }
        Check(humanA.Pointer(origin,origin).Milliseconds==0,"stationary pointer has no travel delay");
        int[] gaps=[..Enumerable.Range(1,250).Select(i=>humanA.CharacterGap(new string('a',251),i))];
        Check(gaps.All(g=>g>=35)&&gaps.Distinct().Count()>40&&gaps.Average()>65,"typing has varied per-character cadence");
        Check(Enumerable.Range(0,500).Select(_=>(Gap:humanA.CharacterGap("aa",1),0)).All(x=>humanA.CharacterHold(x.Gap) is var hold&&hold>=20&&hold<x.Gap),"keys are held and released before the next one");
        Check(humanA.ButtonHold()>=48&&humanA.DoubleClickGap()>62,"mouse buttons have human holds and double-click gaps");
        Check(Enumerable.Range(0,80).Select(_=>humanA.WheelGap()).Distinct().Count()>20,"wheel ticks are individually timed");
        Check(humanA.ReadingMilliseconds(image)>=900,"reading interval is bounded below");
        Check(InputPacing.WheelMinimum(Pace.Detailed)==430&&InputPacing.WheelMinimum(Pace.Balanced)<215,"faster wheel retains detailed option");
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
