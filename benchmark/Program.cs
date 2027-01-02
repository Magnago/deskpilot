using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Windows.Automation;
using DeskPilot;

// Live benchmark. One task per process, throwaway signed-out browser profile.
// Real mouse or keyboard input from the operator ends the run and is reported as such.
static class Sites {
    record Site(string id,string kind,string start,string host,string goal);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetWindowText(nint h,StringBuilder s,int size);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(nint hwnd,out uint pid);
    [DllImport("user32.dll")] static extern bool PostMessage(nint h,int msg,nint w,nint l);
    static string Title(nint h){var s=new StringBuilder(256);GetWindowText(h,s,256);return s.ToString();}
    static bool Own(nint h,Process p)=>!p.HasExited&&GetWindowThreadProcessId(h,out uint pid)!=0&&p.Id==pid;
    static Provider Model=>Option("model","terra")=="haiku"?Provider.Subscription:Provider.TerraFast;
    static readonly string dir=Path.Combine(Path.GetTempPath(),"PilotSites-"+Guid.NewGuid().ToString("N"));
    static readonly CancellationTokenSource limit=new(TimeSpan.FromSeconds(Environment.GetCommandLineArgs().Contains("--human")?440:260));
    static readonly string[] blocked=["buy","checkout","place order","add to cart","add to bag","pay","sign in","log in","subscribe","register","book"];
    static Process browser=null!;
    static WindowContext target=null!;

    static async Task Launch(string address){
        string name=Option("browser","Chrome");
        var app=AppSpec.ByName(name)!;
        var cmd=new ProcessStartInfo(app.Exe!){UseShellExecute=false};
        foreach(var o in new[]{"--user-data-dir="+dir,"--no-first-run","--no-default-browser-check","--disable-search-engine-choice-screen","--disable-sync","--disable-extensions","--disable-default-apps","--lang="+Option("lang","en-CA"),"--window-position=55,48","--window-size="+Option("size","1240,850"),"--new-window",address})cmd.ArgumentList.Add(o);
        if(Option("extra","")!="")cmd.ArgumentList.Insert(0,Option("extra",""));
        browser=Process.Start(cmd)!;
        for(int i=0;i<150;i++){
            await Task.Delay(100,limit.Token);
            foreach(var h in Desktop.OpenWindows())
                if(Own(h,browser)&&Title(h).Length>0&&Desktop.IdentifyContext(h) is {} ctx&&ctx.App?.Name==name){target=ctx;return;}
        }
        throw new Exception(name+" window did not appear");
    }
    static bool Permit(VisualAction a,Frame? f,Site site){
        string? why=null;
        // Lab pages may open their own windows and the file picker, never another program.
        if(f!=null&&!OwnProcess((int)f.Pid))why="outside the test browser";else
        if(a.Op=="visit"&&!(Uri.TryCreate(a.Value,UriKind.Absolute,out var u)&&(u.Host==site.host||u.Host.EndsWith("."+site.host))))why="visit outside site";
        else if(a.Op=="type"&&a.Value is {Length:>200})why="long entry";
        else if(a.Op is "open" or "capture" or "paste")why=a.Op+" not needed";
        else if(a.Op is "click" or "doubleClick"&&f!=null&&a.Fits(f))try{
            var p=Desktop.Locate(f,a.X!.Value,a.Y!.Value);
            var name=(AutomationElement.FromPoint(new System.Windows.Point(p.X,p.Y))?.Current.Name??"").Trim().ToLowerInvariant();
            if(blocked.Any(b=>name==b||name.StartsWith(b+" ")))why="consequential control: "+name;
        }catch(Exception e)when(e is ElementNotAvailableException or COMException or TimeoutException){}
        if(why!=null)Console.WriteLine("SCOPE "+why);
        return why==null;
    }
    // Chrome shows its file picker from a helper process started by this browser.
    static bool OwnProcess(int pid){
        if(pid==browser.Id)return true;
        try{using var p=Process.GetProcessById(pid);return p.ProcessName==browser.ProcessName&&p.StartTime>=browser.StartTime;}
        catch(Exception e)when(e is ArgumentException or InvalidOperationException){return false;}
    }
    static string Option(string name,string fallback){
        var found=Environment.GetCommandLineArgs().FirstOrDefault(a=>a.StartsWith("--"+name+"="));
        return found==null?fallback:found[(name.Length+3)..];
    }
    [DllImport("user32.dll")] static extern void keybd_event(byte key,byte scan,uint flags,nuint extra);
    static void Key(params byte[] keys){foreach(var k in keys)keybd_event(k,0,0,0);foreach(var k in keys.Reverse())keybd_event(k,0,2,0);}
    // The real window with its real buttons and shortcuts. Only the session's
    // reach is limited, to the throwaway browser.
    static async Task<bool> AppWindow(Workspace view,Site site){
        const System.Reflection.BindingFlags any=System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance;
        T Field<T>(string n)=>(T)typeof(Workspace).GetField(n,any)!.GetValue(view)!;
        IEnumerable<Control> All(Control c)=>c.Controls.Cast<Control>().SelectMany(x=>All(x).Prepend(x));
        Control Text(string t)=>All(view).First(c=>c.Text==t);
        void Press(Control c)=>typeof(Control).GetMethod("OnClick",any)!.Invoke(c,[EventArgs.Empty]);
        int failed=0;
        void Is(bool ok,string what){Console.WriteLine((ok?"APP PASS ":"APP FAIL ")+what);if(!ok)failed++;}
        using var web=new System.Net.Http.HttpClient();
        async Task<int> Posts()=>JsonDocument.Parse(await web.GetStringAsync("http://127.0.0.1:8765/log")).RootElement.GetArrayLength();
        async Task<bool> Until(Func<bool> done,int seconds){for(int i=0;i<seconds*20&&!done();i++)await Task.Delay(50);return done();}
        var status=Field<Label>("status");var pause=(Control)typeof(Workspace).GetField("pause",any)!.GetValue(view)!;
        var send=(Control)typeof(Workspace).GetField("send",any)!.GetValue(view)!;
        var box=(Control)typeof(Workspace).GetField("input",any)!.GetValue(view)!;
        var record=Field<RichTextBox>("log");
        if(Model==Provider.Subscription)Field<FlightPicker>("provider").SelectedIndex=1;
        Press(Text("Settings"));
        bool human=Environment.GetCommandLineArgs().Contains("--human");
        Press(Text(human?"Human":"Robot"));
        Is(view.SelectedPace==(human?Pace.Humanized:Pace.Robot),(human?"Human":"Robot")+" can be chosen in Settings");
        void Limit(){typeof(Workspace).GetField("chat",any)!.SetValue(view,new VisionSession(view.Mode){StudyAllows=(a,f)=>Permit(a,f,site)});}
        // An empty mouse event lets this program take the front, as a click by a person would.
        async Task Raise(nint h){for(int i=0;i<10&&!Desktop.InFront(h);i++){mouse_event(1,0,0,0,0);Desktop.SetForegroundWindow(h);await Task.Delay(60);}}
        async Task Focus(){await Raise(target.Window);await Task.Delay(700);view.Activate();await Raise(view.Handle);await Task.Delay(500);}
        await Launch(site.start);await Task.Delay(3500);
        if(Environment.GetCommandLineArgs().Contains("steer")){
            // A person clicks the bar and types a change while the form is being filled in.
            await Focus();Limit();box.Text=site.goal;Press(send);
            Is(await Until(()=>record.Text.Contains("type 4 chars"),40)&&view.Opacity==0,"the task is running behind one badge");
            if(Environment.GetCommandLineArgs().Contains("badge")){
                // The same with one click on the status badge.
                SharedMouse.Simulated=0x4450;
                var face=(Rectangle)typeof(SharedMouse).GetField("button",any)!.GetValue(SharedMouse.Live)!;
                var spot=new Point(face.X+face.Width/2,face.Y+face.Height/2);
                Cursor.Position=spot;await Task.Delay(30);
                mouse_event(2,0,0,0,0x4450);await Task.Delay(45);mouse_event(4,0,0,0,0x4450);
                Is(!face.IsEmpty&&await Until(()=>status.Text=="Paused"&&view.Opacity>.5,8),"a click on the badge pauses and brings the bar back");
            }else{
                Desktop.SetForegroundWindow(view.Handle);view.Activate();
                Is(await Until(()=>view.Opacity>.5,5),"opening DeskPilot brings the bar back");
            }
            box.Text="Change it to 5 people and the morning session.";Press(send);
            await Until(()=>record.Text.Contains("New direction added"),15);
            Is(record.Text.Contains("New direction added"),"the message steers the same task");
            if(failed>0)Console.WriteLine("APP STATE "+status.Text+" / box "+box.Text.Length+" / "+record.Text.Replace("\n"," | ")[^Math.Min(900,record.Text.Length)..]);
            await Until(()=>status.Text is "Ready for a follow-up" or "Session ended",90);await Task.Delay(300);
            var sent=JsonDocument.Parse(await web.GetStringAsync("http://127.0.0.1:8765/log")).RootElement;
            Console.WriteLine("APP SERVER "+sent);
            Is(sent.GetArrayLength()==1,"the form was sent exactly once");
            var data=sent.GetArrayLength()==0?default:sent[0].GetProperty("data");
            Is(data.ValueKind==JsonValueKind.Object&&data.GetProperty("people").GetString()=="5"&&data.GetProperty("session").GetString()=="morning","the change was applied");
            Is(data.ValueKind==JsonValueKind.Object&&data.GetProperty("first").GetString()=="Maya"&&data.GetProperty("postal").GetString()=="B3H 1A1"&&data.GetProperty("lunch").GetString()=="vegetarian","the rest of the original request was kept");
            Console.WriteLine("APP LOG "+record.Text.Replace("\n"," | "));
            return failed==0;
        }
        if(Environment.GetCommandLineArgs().Contains("--background")){
            // Nothing of DeskPilot may show, from the start until its icon is used.
            var toggle=Field<CheckBox>("background");toggle.Checked=true;
            var icon=Field<NotifyIcon>("tray");
            Is(icon.Visible,"the icon is there once Background mode is on");
            string Seen()=>string.Join(", ",Desktop.OpenWindows().Where(h=>{GetWindowThreadProcessId(h,out uint p);return p==Environment.ProcessId&&h!=GetConsoleWindow();}).Select(h=>{var r=Frame.Rect(h);return Title(h)+" "+r;}));
            async Task Quietly(int seconds,Func<bool> done,string what){
                var seen=new HashSet<string>();
                await Until(()=>!view.Visible,8);
                await Until(()=>{var s=Seen();if(s!="")seen.Add(s);return done();},seconds);
                Is(seen.Count==0&&!view.Visible,what+(seen.Count>0?": "+string.Join(" | ",seen.Take(4)):""));
            }
            async Task Icon(string when){
                string? trouble=null;
                for(int i=0;i<3;i++){trouble=await Task.Run(HiddenIcon);if(trouble==null)break;Console.WriteLine("TRAY "+trouble);await Task.Delay(700);}
                Is(trouble==null,"the icon is found under the hidden icons and clicked "+when);
            }
            await Focus();Limit();box.Text=site.goal;Press(send);
            using var calm=new CancellationTokenSource();var busy=Task.CompletedTask;
            if(Environment.GetCommandLineArgs().Contains("--busy")){await Until(()=>!view.Visible,8);busy=Busy(calm.Token);}
            await Quietly(25,()=>record.Text.Contains("type 4 chars")||record.Text.Contains("type 7 chars"),"no window while it starts");
            Is(SharedMouse.Live!=null&&SharedKeyboard.Live!=null&&Background.Active,"the mouse and keyboard stay with the operator");
            calm.Cancel();await busy;
            await Icon("during the task");
            Is(await Until(()=>status.Text=="Paused"&&view.Visible&&view.Opacity>.5,12),"opening it pauses the task and shows the bar");
            Press(pause);
            using var rest=new CancellationTokenSource();
            if(Environment.GetCommandLineArgs().Contains("--busy")){await Until(()=>!view.Visible,8);busy=Busy(rest.Token);}
            await Quietly(human?170:90,()=>status.Text is "Ready for a follow-up" or "Session ended","no window while it works");
            await Quietly(3,()=>false,"no window or answer after it finishes");
            rest.Cancel();await busy;
            Is(icon.Visible&&view.Stowed,"only the icon is left");
            Is(!record.Text.Contains("kept the border"),"Windows allowed capture without its border");
            Is(await Posts()==1,"the form was sent exactly once");
            await Icon("after the task");await Task.Delay(900);
            Is(view.Visible&&view.Opacity>.5&&Field<AnswerCard>("answer")?.Showing==true,"the icon opens the bar with the answer");
            Is(Desktop.InFront(view.Handle)&&box.Focused,"the bar is ready for typing"+(Desktop.InFront(view.Handle)?"":": "+Title(Desktop.Front())+" is in front"));
            var sentNow=JsonDocument.Parse(await web.GetStringAsync("http://127.0.0.1:8765/log")).RootElement;
            Console.WriteLine("APP SERVER "+sentNow);
            Console.WriteLine("APP LOG "+record.Text.Replace("\n"," | ")[^Math.Min(1500,record.Text.Length)..]);
            return failed==0;
        }
        // 1. Start, pause with F8, resume.
        await Focus();Limit();box.Text=site.goal;Press(send);
        await Until(()=>record.Text.Contains("type 4 chars"),40);
        Is(view.Opacity==0,"only the status badge shows while it works");
        Key(0x77);
        Is(await Until(()=>status.Text=="Paused",12),"F8 pauses a running task");
        var where=Cursor.Position;int posts=await Posts();string before=record.Text;
        await Task.Delay(4000);
        Is(Cursor.Position==where&&await Posts()==posts&&record.Text==before,"nothing moves while paused");
        Is(pause.Enabled&&pause.Text=="Resume"&&view.Opacity>.5,"Resume is offered and the bar is back");
        Press(pause);
        Is(await Until(()=>status.Text=="Ready for a follow-up"||status.Text=="Session ended",90),"the resumed task finishes");
        await Task.Delay(400);
        Is((GetWindowLongPtr(view.Handle,-20)&8)!=0&&Control.FromChildHandle(WindowFromPoint(new(view.Left+view.Width/2,view.Top+view.Height/2)))?.FindForm()==view,"the bar stays above other programs after a task");
        await Task.Delay(300);
        Is(await Posts()==1,"the form was sent exactly once ("+await Posts()+")");
        Console.WriteLine("APP LOG "+record.Text.Replace("\n"," | ")[^Math.Min(1500,record.Text.Length)..]);
        // 2. Escape ends the session.
        await Focus();Press(Text("End session"));await Task.Delay(300);
        await Focus();Limit();box.Text="Scroll slowly to the bottom of this page and back to the top three times.";Press(send);
        await Until(()=>record.Text.Contains("Decision 1"),25);
        Key(0x1b);
        Is(await Until(()=>status.Text=="Session ended",10),"Esc stops the task and ends the session");
        // 3. Choose a window by hand.
        Press(All(view).First(c=>c is not Label&&c.Text=="Auto context"));await Task.Delay(200);
        var choose=Text("Select window");
        Is(choose.Enabled,"Select window becomes available");
        Press(choose);await Task.Delay(400);Desktop.SetForegroundWindow(target.Window);await Task.Delay(700);Key(0x11,0x10,0x78);
        Is(await Until(()=>record.Text.Contains("selected for next request"),10),"a window can be chosen with "+Workspace.PickerShortcut);
        Limit();box.Text="Tell me the page heading shown. Do not change anything.";Press(send);
        Is(await Until(()=>status.Text=="Ready for a follow-up",40),"a task runs on the chosen window");
        Console.WriteLine("APP LAST "+record.Text.Replace("\n"," | ")[^Math.Min(700,record.Text.Length)..]);
        return failed==0;
    }
    [DllImport("kernel32.dll")] static extern nint GetConsoleWindow();
    [DllImport("user32.dll")] static extern void mouse_event(uint flags,int x,int y,uint data,nuint extra);
    [DllImport("user32.dll")] static extern nint WindowFromPoint(Point p);
    [DllImport("user32.dll",EntryPoint="GetWindowLongPtrW")] static extern long GetWindowLongPtr(nint h,int index);
    // Opens the hidden icons and clicks DeskPilot's, with the mouse, as a person would.
    static string? HiddenIcon(){
        const nuint tag=0x4450;
        SharedMouse.Simulated=tag;
        var screen=SystemInformation.VirtualScreen;
        bool Press(AutomationElement el){
            var r=el.Current.BoundingRectangle;
            if(r.IsEmpty)return false;
            var goal=new Point((int)(r.X+r.Width/2),(int)(r.Y+r.Height/2));
            // Movement waits during a step, so keep trying for a moment.
            for(int i=0;i<300;i++){
                mouse_event(0x8000|0x4000|1,Desktop.AbsoluteCoordinate(goal.X,screen.Left,screen.Width),Desktop.AbsoluteCoordinate(goal.Y,screen.Top,screen.Height),0,tag);
                Thread.Sleep(15);
                var p=Cursor.Position;
                if(Math.Abs(p.X-goal.X)>2||Math.Abs(p.Y-goal.Y)>2)continue;
                if(!Background.OnTray(p))return false;
                mouse_event(2,0,0,0,tag);Thread.Sleep(45);mouse_event(4,0,0,0,tag);
                return true;
            }
            return false;
        }
        AutomationElement? Child(string type)=>AutomationElement.RootElement.FindFirst(TreeScope.Children,new PropertyCondition(AutomationElement.ClassNameProperty,type));
        AutomationElement? Mine(AutomationElement? area)=>area?.FindAll(TreeScope.Descendants,new PropertyCondition(AutomationElement.AutomationIdProperty,"NotifyItemIcon"))
            .Cast<AutomationElement>().FirstOrDefault(e=>e.Current.Name.Trim()=="DeskPilot");
        try{
            var bar=Child("Shell_TrayWnd");
            if(Mine(bar)!=null)return "the icon is on the taskbar itself";
            var arrow=bar?.FindAll(TreeScope.Descendants,new PropertyCondition(AutomationElement.AutomationIdProperty,"SystemTrayIcon"))
                .Cast<AutomationElement>().FirstOrDefault(e=>e.Current.ClassName=="SystemTray.NormalButton");
            if(arrow==null||!Press(arrow))return "could not open the hidden icons";
            for(int i=0;i<30;i++){
                Thread.Sleep(100);
                if(Mine(Child("TopLevelWindowForOverflowXamlIsland")) is not {} found||found.Current.BoundingRectangle.IsEmpty)continue;
                // Somebody looking for the right icon takes about a second.
                Thread.Sleep(900);
                return Press(found)?null:"could not click the icon";
            }
            return "the icon is not under the hidden icons";
        }catch(Exception e)when(e is ElementNotAvailableException or COMException or InvalidOperationException or Reobserve){return e.GetType().Name;}
    }
    // Another program that somebody keeps using during the task. It counts the clicks it receives.
    static int Decoy(string[] at){
        int clicks=0,letters=0;
        using var form=new Form{Text="Decoy",FormBorderStyle=FormBorderStyle.FixedToolWindow,StartPosition=FormStartPosition.Manual,
            Bounds=new(int.Parse(at[1]),int.Parse(at[2]),220,160),BackColor=Color.Khaki};
        form.MouseDown+=(_,_)=>{clicks++;form.Text="Decoy "+clicks+" letters "+letters;Console.WriteLine("DECOY "+clicks);};
        form.KeyPress+=(_,e)=>{if(e.KeyChar=='h')Console.WriteLine("DECOY letters "+ ++letters);form.Text="Decoy "+clicks+" letters "+letters;};
        Application.Run(form);
        return 0;
    }
    // Moves the mouse all the time and clicks the other program every few seconds, like a person would.
    static async Task Busy(CancellationToken stop){
        const nuint tag=0x4450;
        SharedMouse.Simulated=tag;
        var area=Screen.PrimaryScreen!.WorkingArea;var web=Frame.Rect(target.Window);
        var spot=new Point(web.Right+240<area.Right?web.Right+10:Math.Max(area.Left,web.Left-230),area.Top+60);
        if(new Rectangle(spot,new(220,160)).IntersectsWith(web))Console.WriteLine("BUSY no free space beside the browser");
        var start=new ProcessStartInfo(Environment.ProcessPath!){UseShellExecute=false,RedirectStandardOutput=true};
        foreach(var x in new[]{"--decoy",spot.X.ToString(),spot.Y.ToString()})start.ArgumentList.Add(x);
        using var other=Process.Start(start)!;
        var random=new Random(7);int sent=0,missed=0,moves=0,typed=0,held=0;double angle=0;long stray=Environment.TickCount64+1500;
        async Task Letter(byte k){keybd_event(k,0,0,tag);await Task.Delay(35);keybd_event(k,0,2,tag);}
        try{
            await Task.Delay(1200,stop);Desktop.SetForegroundWindow(target.Window);
            long next=Environment.TickCount64+3500;
            while(!stop.IsCancellationRequested){
                await Task.Delay(12,stop);
                angle+=(random.NextDouble()-.5)*.9;
                mouse_event(1,(int)(9*Math.Cos(angle)),(int)(9*Math.Sin(angle)),0,tag);moves++;
                // Letters somebody types without noticing that DeskPilot's window is in front.
                if(Environment.TickCount64>=stray&&Desktop.InFront(target.Window)){
                    stray=Environment.TickCount64+random.Next(250,900);
                    await Letter(0x51);held++;
                }
                if(Environment.TickCount64<next)continue;
                next=Environment.TickCount64+3500;
                var goal=new Point(spot.X+110,spot.Y+90);
                var screen=SystemInformation.VirtualScreen;
                for(int i=0;i<200&&!stop.IsCancellationRequested;i++){
                    var p=Cursor.Position;int dx=goal.X-p.X,dy=goal.Y-p.Y;
                    if(Math.Abs(dx)+Math.Abs(dy)<12){
                        // Never click anything that is not ours.
                        GetWindowThreadProcessId(WindowFromPoint(p),out uint under);
                        if(under!=other.Id){missed++;break;}
                        mouse_event(2,0,0,0,tag);await Task.Delay(45);mouse_event(4,0,0,0,tag);sent++;
                        // Every other time they also write something in the other program.
                        if(sent%2==0){await Task.Delay(120);for(int k=0;k<5;k++){if(Desktop.InFront(target.Window))break;await Letter(0x48);typed++;await Task.Delay(70);}}
                        break;}
                    var to=new Point(p.X+Math.Clamp(dx,-70,70),p.Y+Math.Clamp(dy,-70,70));
                    mouse_event(0x8000|0x4000|1,Desktop.AbsoluteCoordinate(to.X,screen.Left,screen.Width),Desktop.AbsoluteCoordinate(to.Y,screen.Top,screen.Height),0,tag);await Task.Delay(10);
                }
            }
        }catch(OperationCanceledException){}
        finally{
            var title=Title(other.MainWindowHandle);
            Console.WriteLine($"BUSY moves {moves} clicks sent {sent} not reachable {missed} letters for it {typed}, letters over the task {held} other program got {title}");
            if(!other.HasExited)other.Kill();
        }
    }
    static async Task<bool> Exercise(Workspace view,Site site){
        bool human=Environment.GetCommandLineArgs().Contains("--human");
        if(human&&Environment.GetCommandLineArgs().Any(a=>a is "--launch"))
            throw new ArgumentException("--human cannot be combined with --launch.");
        var pace=human?Pace.Humanized:Pace.Robot;
        if(Environment.GetCommandLineArgs().Contains("app"))return await AppWindow(view,site);
        view.Hide();
        var opener=new Desktop(limit.Token,pace);
        await opener.Idle(600);
        await Launch(site.start);
        await Task.Delay(4000,limit.Token);
        await opener.Activate(Desktop.IdentifyContext(target.Window)!);
        await Task.Delay(300,limit.Token);
        var ctx=Desktop.Refresh(Desktop.IdentifyContext(target.Window)!);
        // A fresh Chrome window sometimes never draws its page. That is not a test of
        // DeskPilot, so reopen it, at most twice, and always report it.
        for(int retry=0;retry<2;retry++){
            var f=await opener.Look(ctx,check:false);
            using var im=new Bitmap(new MemoryStream(f.Jpeg));
            var first=im.GetPixel(im.Width/2,im.Height/2);bool drawn=false;
            for(int y=im.Height/7;y<im.Height-12&&!drawn;y+=5)for(int x=20;x<im.Width-20;x+=5){var c=im.GetPixel(x,y);if(Math.Abs(c.R-first.R)+Math.Abs(c.G-first.G)+Math.Abs(c.B-first.B)>60){drawn=true;break;}}
            if(drawn)break;
            Console.WriteLine("BLANK window at start, reopening");
            PostMessage(target.Window,16,0,0);
            if(!browser.WaitForExit(5000))browser.Kill(true);
            await Task.Delay(1500,limit.Token);
            await Launch(site.start);
            await Task.Delay(4000,limit.Token);
            await opener.Activate(Desktop.IdentifyContext(target.Window)!);
            await Task.Delay(300,limit.Token);
            ctx=Desktop.Refresh(Desktop.IdentifyContext(target.Window)!);
        }
        for(int z=int.Parse(Option("zoom","0"));z!=0;z-=Math.Sign(z)){SendKeys.SendWait(z>0?"^{+}":"^-");await Task.Delay(120);}
        using var session=new VisionSession(Model){StudyWindow=site.host=="127.0.0.1"?0:target.Window,StudyAllows=(a,f)=>Permit(a,f,site)};
        using var life=CancellationTokenSource.CreateLinkedTokenSource(limit.Token);
        life.CancelAfter(TimeSpan.FromSeconds(human?420:180));
        string answer="",stopCause="",error="";
        var watch=new TakeoverWatch(life);
        var log=new List<string>();
        void Log(string s){log.Add(s);Console.WriteLine(s);}
        Console.WriteLine($"BEGIN {site.id} {(human?"Human":"Robot")} {Model.Label()}");
        using var quiet=new CancellationTokenSource();Task busy=Task.CompletedTask;
        var timer=Stopwatch.StartNew();
        try{
            await watch.Start(shareMouse:true);
            Background.Active=Environment.GetCommandLineArgs().Contains("--background");
            if(Environment.GetCommandLineArgs().Contains("--busy"))busy=Busy(quiet.Token);
            if(Environment.GetCommandLineArgs().Contains("--launch")){
                // Open a program while somebody uses the mouse. Close it only if it was not open before.
                var pilot=new Desktop(life.Token,Pace.Robot);
                for(int i=0;i<4;i++){
                    await pilot.Activate(Desktop.IdentifyContext(target.Window)!);
                    await Task.Delay(900*i);
                    nint opened=await pilot.OpenApp(AppSpec.ByName("Calculator")!,Desktop.Front());
                    Console.WriteLine("LAUNCH "+(i+1)+" in front "+Desktop.InFront(opened)+" new "+pilot.NewWindow);
                    if(pilot.NewWindow)PostMessage(opened,16,0,0);
                    await Task.Delay(800);
                }
            }
            var forecast=human?new TaskForecast(site.goal,provider:Model):null;
            forecast?.Resume();
            answer=await session.Run(site.goal,ctx,false,true,false,false,pace,VideoMode.Hybrid,target.Window,Log,_=>{},life.Token,
                draftCorrections:human,forecast:forecast);
        }catch(Exception e){
            error=e.GetType().Name+": "+e.Message;
            stopCause=watch.Escape?"escape":watch.Taken?"operator input":e is OperatorIntervention?"pointer or focus change":life.IsCancellationRequested?"time limit":"app stopped";
        }
        timer.Stop();
        quiet.Cancel();await busy;
        await watch.DisposeAsync();
        try{
            if(Desktop.InFront(target.Window)){
                var shot=await opener.Look(Desktop.Refresh(Desktop.IdentifyContext(target.Window)!));
                File.WriteAllBytes("shots/"+site.id+".jpg",shot.Jpeg);
            }
        }catch(Exception e){Console.WriteLine("Final picture unavailable: "+e.Message);}
        var address=await Task.Run(()=>PageLinks.Read(target.Window));
        Console.WriteLine("ADDRESS "+address);
        var line=JsonSerializer.Serialize(new{site.id,setup=string.Join(" ",Environment.GetCommandLineArgs().Where(x=>x.StartsWith("--"))),address,site.kind,seconds=Math.Round(timer.Elapsed.TotalSeconds,1),answer,stopCause,error,title=Title(target.Window),
            decisions=log.Count(l=>l.StartsWith("Decision ")),
            unconfirmedScrolls=log.Count(l=>l.Contains("No pane movement confirmed")),
            rechecks=log.Count(l=>l.StartsWith("Recheck")||l.StartsWith("Reobserve")||l.StartsWith("Interrupted")),usage=session.Usage});
        Console.WriteLine("RESULT "+line);
        File.AppendAllText("results.jsonl",line+"\n");
        return answer!="";
    }
    [STAThread] static int Main(string[] args){
        if(args is ["--decoy",..]){Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);return Decoy(args);}
        var site=JsonSerializer.Deserialize<Site[]>(File.ReadAllText("sites.json"))!.Concat(JsonSerializer.Deserialize<Site[]>(File.ReadAllText("lab.json"))!).Single(s=>s.id==args[0]);
        site=site with{goal=site.goal.Replace("{note}",Path.GetFullPath("pilot-note.txt"))};
        Directory.CreateDirectory("shots");Directory.CreateDirectory(dir);
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        using var view=new Workspace();
        int code=1;
        view.Shown+=async(_,_)=>{
            try{code=await Exercise(view,site)?0:2;}
            catch(Exception e){Console.WriteLine("HARNESS FAIL "+e);}
            finally{
                if(browser!=null)foreach(var h in Desktop.OpenWindows().Where(h=>Own(h,browser)))PostMessage(h,16,0,0);
                view.Close();
            }
        };
        Application.Run(view);
        if(browser!=null){if(!browser.WaitForExit(4000))browser.Kill(true);browser.Dispose();}
        try{Directory.Delete(dir,true);}catch(Exception e)when(e is IOException or UnauthorizedAccessException){}
        return code;
    }
}
