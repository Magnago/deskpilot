using System.Drawing.Drawing2D;
namespace DeskPilot;

internal sealed partial class Workspace
{
    enum Drawer { None, Chat, Activity, Settings }
    const string Hint="Ask DeskPilot";
    // Widths in 96-dpi units. The bar grows with the request, then wraps.
    const int Slim=236,Full=440,Card=520,Most=8;
    readonly ChoiceStrip provider=new("Model",0,"Terra · Med","Haiku · Med","Terra · Low","Haiku API"),
        inference=new("Inference",1,"Standard","Fast (more usage)"),
        video=new("Live vision",0,"Hybrid","Sheet","Frames","Snapshots"),
        duration=new("Task time limit",2,"3 min","6 min","15 min","30 min","60 min");
    readonly FlightPicker modePicker=new(){AccessibleName="Mode",
        Items={"Human","Robot"},SelectedIndex=0};
    readonly FlightPicker targetPicker=new(){AccessibleName="Human task target",
        Items={"Natural pace","Target 15 sec","Target 30 sec","Target 1 min","Target 5 min","Target 15 min","Target 30 min"},SelectedIndex=0};
    static readonly int[] Targets=[0,15,30,60,300,900,1800];
    internal int TargetSeconds=>SelectedPace==Pace.Humanized?Targets[targetPicker.SelectedIndex]:0;
    internal Pace SelectedPace=>modePicker.SelectedItem switch{
        "Human"=>Pace.Humanized,"Robot"=>Pace.Robot,_=>throw new InvalidOperationException("Choose a mode.")};
    readonly FlightButton send=new("Send","send"),chatButton=new("Conversation","chat"),settings=new("Settings","tune"),
        pause=new("Pause   F8",soft:true),close=new("End session",soft:true),chrome=new("Select window",soft:true),
        talk=new("Chat"),details=new("Activity"),screenshots=new("Screenshots",soft:true),min=new("Minimize","min"),exit=new("Quit DeskPilot","quit"),
        fold=new("Collapse","up");
    readonly FlightSwitch draftCorrections=new("Simulate typos"){Checked=false};
    readonly FlightSwitch autoMode=new("Auto mode");
    readonly Label autoInfo=new(){Text="Act on screen. No routine prompts.",ForeColor=Flight.Soft,BackColor=Flight.Base,TextAlign=ContentAlignment.MiddleLeft,Font=Flight.Face(9)};
    readonly FlightSwitch autoContext=new("Auto context");
    readonly Label contextInfo=new(){Text="The model can see the active window for your request.",ForeColor=Flight.Soft,BackColor=Flight.Base,TextAlign=ContentAlignment.MiddleLeft,Font=Flight.Face(9)};
    readonly FlightSwitch pin=new("Always on top"),cues=new("Visual guides");
    readonly ConversationView feed=new();
    readonly ToolTip hints=new(){InitialDelay=450,ReshowDelay=150,AutoPopDelay=7000};
    readonly Label[] settingsLabels=new[]{"Model","Inference","Mode","Live vision","Time limit"}.Select(t=>new Label{
        Text=t,TextAlign=ContentAlignment.MiddleLeft,BackColor=Flight.Base,ForeColor=Flight.Soft,Font=Flight.Face(10,true)}).ToArray();
    readonly Label prefsLabel=new(){Text="Settings",Font=Flight.Face(12,true),ForeColor=Flight.Ink,BackColor=Flight.Base,TextAlign=ContentAlignment.MiddleLeft};
    readonly Label keysLabel=new(){Text="Enter to send    ·    Shift + Enter for a new line    ·    Esc to stop",Font=Flight.Face(9),ForeColor=Flight.Dim,
        BackColor=Flight.Base,TextAlign=ContentAlignment.MiddleCenter};
    readonly System.Windows.Forms.Timer pulse=new(){Interval=80};
    readonly WorkingBadge working=new();
    readonly Label workingText=new(){BackColor=Flight.Shell,ForeColor=Flight.Ink,Font=Flight.Face(9.5f,true),TextAlign=ContentAlignment.MiddleLeft};
    long busyStart;
    bool badgeFailed;
    readonly Icon appIcon=Flight.AppIcon();
    Drawer drawer;
    int barHeight,stateHeight;
    bool arranging,initialized,centered=true,unread,dragging;
    Point offset,anchor;
    readonly Backplate plate=new();
    readonly System.Windows.Forms.Timer glide=new(){Interval=10};
    Rectangle glideFrom,goal;
    long glideStart;
    float radius;
    bool stacked,plateFailed;
    int D(float n)=>(int)Math.Round(n*DeviceDpi/96f);
    bool Busy=>running!=null||paused;
    internal static Rectangle DockBounds(Rectangle work,Size size,int gap,Point? previous=null){
        var x=previous?.X??(work.Left+(work.Width-size.Width)/2);
        var y=previous?.Y??(work.Top+gap);
        return new(Math.Clamp(x,work.Left,Math.Max(work.Left,work.Right-size.Width)),
            Math.Clamp(y,work.Top,Math.Max(work.Top,work.Bottom-size.Height)),size.Width,size.Height);
    }
    void InitializeView(){
        Text=$"DeskPilot {Program.Version}   /   Robot assistant";Icon=appIcon;
        StartPosition=FormStartPosition.Manual;FormBorderStyle=FormBorderStyle.None;MaximizeBox=false;
        AutoScaleMode=AutoScaleMode.None;DoubleBuffered=true;KeyPreview=true;
        BackColor=Flight.Shell;ForeColor=Flight.Ink;Font=Flight.Face(10);
        Location=Screen.PrimaryScreen!.WorkingArea.Location;
        input.BackColor=Flight.Shell;input.ForeColor=Flight.Ink;input.Font=Flight.Face(11.5f);
        input.ScrollBars=ScrollBars.None;input.Hint=Hint;
        input.AcceptsReturn=true;input.WordWrap=true;input.TabIndex=0;
        input.TextChanged+=(_,_)=>ArrangeView();
        input.GotFocus+=(_,_)=>SyncPlate();input.LostFocus+=(_,_)=>SyncPlate();
        input.Scrolled+=()=>{if(input.LineTotal>Most)Invalidate(ScrollTrack);};
        glide.Tick+=(_,_)=>GlideStep();
        log.AccessibleName="Activity log";log.BackColor=Flight.Base;log.ForeColor=Flight.Ink;log.Font=Flight.Face(10);
        log.HandleCreated+=(_,_)=>ConversationView.SetWindowTheme(log.Handle,"DarkMode_Explorer",null);
        foreach(var b in new Control[]{talk,details,min,exit,fold,close,chrome,pin,meter})b.BackColor=Flight.Base;
        status.ForeColor=Flight.Soft;status.Font=Flight.Face(9.5f,true);
        meter.ForeColor=Flight.Dim;meter.Font=Flight.Face(9);meter.TextAlign=ContentAlignment.MiddleLeft;
        meter.TextChanged+=(_,_)=>hints.SetToolTip(meter,meter.Text);
        status.TextChanged+=(_,_)=>hints.SetToolTip(status,status.Text);
        send.TabIndex=1;chatButton.TabIndex=2;settings.TabIndex=3;
        Controls.AddRange([input,send,chatButton,settings,workingText,status,pause,close,log,feed,talk,details,fold,meter,screenshots,provider,inference,modePicker,targetPicker,draftCorrections,video,duration,cues,chrome,pin,autoMode,autoInfo,autoContext,contextInfo,min,exit,prefsLabel,keysLabel,..settingsLabels]);
        foreach(var b in new[]{chatButton,settings,send,fold,min,exit})hints.SetToolTip(b,b.Text);

        hints.SetToolTip(video,"Hybrid, Sheet and Frames use Windows live capture with a system border. Snapshots captures one view at a time. All modes use Windows mouse and keyboard input.");
        hints.SetToolTip(cues,"Show marks only for guidance or when you need to take over. Routine actions use the Windows pointer.");
        hints.SetToolTip(autoMode,"Use the mouse and keyboard automatically. It finishes what you ask for without asking again.");
        autoMode.CheckedChanged+=(_,_)=>autoInfo.Text=autoMode.Checked?
            "Act on screen. No routine prompts.":"Look and explain only. No input.";
        hints.SetToolTip(inference,"Terra Medium only. Fast may use more of your Codex allowance. End session to change.");
        hints.SetToolTip(provider,"Terra Medium and Low use ChatGPT via Codex. Haiku Medium uses Claude Code. Haiku API uses ANTHROPIC_API_KEY. End session to change.");
        hints.SetToolTip(modePicker,"Human paces the robot's actions. Robot skips simulated delays. Both check targets and stop on takeover.");
        hints.SetToolTip(draftCorrections,"Optional occasional typing slips in verified Notepad and Word drafts. Exact text is checked after correction. An interruption can leave a partial edit.");
        hints.SetToolTip(targetPicker,"Optional Human target for one task. Counts new prose locally during reading. No waiting at the end. The time limit still stops the run.");
        modePicker.SelectedIndexChanged+=(_,_)=>{
            draftCorrections.Enabled=modePicker.Enabled&&SelectedPace==Pace.Humanized;
            targetPicker.Enabled=modePicker.Enabled&&SelectedPace==Pace.Humanized;
        };
        hints.SetToolTip(autoContext,"Use the window in front before you click the bar. Images may be sent to the selected model when needed.");
        autoContext.CheckedChanged+=(_,_)=>{TrackFocus(autoContext.Checked);contextInfo.Text=autoContext.Checked?
            "The model can see the active window for your request.":"Select a window manually for new tasks.";};
        hints.SetToolTip(pin,"Keep the idle bar above other windows");
        hints.SetToolTip(this,"Drag to move   ·   Double-click the plane to center");
        chatButton.Click+=(_,_)=>ShowDrawer(drawer is Drawer.Chat or Drawer.Activity?Drawer.None:Drawer.Chat);
        settings.Click+=(_,_)=>ShowDrawer(drawer==Drawer.Settings?Drawer.None:Drawer.Settings);
        fold.Click+=(_,_)=>ShowDrawer(Drawer.None);
        talk.Click+=(_,_)=>ShowDrawer(Drawer.Chat);
        details.Click+=(_,_)=>ShowDrawer(Drawer.Activity);
        screenshots.Click+=(_,_)=>{
            if(running!=null||chat?.Screenshots is not {Count:>0} images)return;
            using var viewer=new CaptureViewer(images);
            viewer.ShowDialog(this);
            ArrangeView();
        };
        hints.SetToolTip(screenshots,"View, save or discard screenshots before ending this session");
        min.Click+=(_,_)=>{ShowDrawer(Drawer.None);WindowState=FormWindowState.Minimized;};
        exit.Click+=(_,_)=>Close();
        pin.CheckedChanged+=(_,_)=>TopMost=pin.Checked&&running==null;
        pulse.Tick+=(_,_)=>{
            Invalidate(new Rectangle(D(12),barHeight,D(27),stateHeight));
            UpdateWorking();
        };
        SetupGuide();Disposed+=(_,_)=>{working.Dispose();plate.Dispose();};
        Shown+=(_,_)=>{ArrangeView();input.Focus();};
        Resize+=(_,_)=>{if(!arranging&&initialized&&WindowState==FormWindowState.Normal)ArrangeView();};
        DpiChanged+=(_,_)=>BeginInvoke(()=>{ArrangeView();feed.Arrange();});
        FormClosed+=(_,_)=>{pulse.Dispose();glide.Dispose();plate.Conceal();hints.Dispose();appIcon.Dispose();};
        initialized=true;
        ArrangeView();
    }
    void ShowDrawer(Drawer next){
        drawer=next;
        if(next==Drawer.Chat)unread=false;
        ArrangeView();
        if(next==Drawer.Chat)feed.Arrange();
        if(next==Drawer.Activity){log.SelectionStart=log.TextLength;log.ScrollToCaret();}
        if(input.Enabled&&ContainsFocus)input.Focus();
    }
    void ClearTranscript(){feed.ClearMessages();log.Clear();unread=false;}
    void UpdateWorking(){
        if(running==null||IsDisposed||!IsHandleCreated)return;
        var elapsed=Environment.TickCount64-busyStart;
        var waiting=running.IsCancellationRequested?(pausing?"Pausing…":"Stopping…"):
            selecting?"Press Ctrl + Shift + J":null;
        workingText.Text=waiting==null?WorkingBadge.Caption(elapsed):"Waiting";
        if(Desktop.InFront(Handle)||badgeFailed){working.Dismiss();return;}
        try{working.UpdateView(Screen.FromControl(this).WorkingArea,DeviceDpi,elapsed,waiting,chat?.Activity??"Starting");}
        catch(Exception e)when(e is InvalidOperationException or System.Runtime.InteropServices.ExternalException){
            // An unavailable overlay should not end a task or steal focus.
            working.Dismiss();badgeFailed=true;
        }
    }
    void StartRun(){
        TopMost=false;ShowDrawer(Drawer.None);
        busyStart=Environment.TickCount64;badgeFailed=false;
        UpdateWorking();pulse.Start();
    }
    void EndRun(bool keepTarget=false){
        pulse.Stop();working.Dismiss();TopMost=pin.Checked;
        unread=keepTarget;
        ShowDrawer(keepTarget?Drawer.None:Drawer.Chat);
    }
    int Cluster(bool sending)=>D(8)+D(28)*2+D(2)+(sending?D(34):0);
    // One line while it fits. Longer requests use the whole width with the buttons below.
    internal static (int Width,bool Stacked) Shape(int text,bool breaks,int lead,int cluster,int slim,int full,int? card){
        int needed=lead+text+cluster;
        int limit=card??full;
        if(breaks||needed>limit)return (limit,true);
        return (card??Math.Max(slim,needed),false);
    }
    Rectangle ScrollTrack=>new(input.Right+D(7),input.Top,D(4),input.Height);
    void ArrangeView(){
        if(!initialized||arranging||WindowState==FormWindowState.Minimized||IsDisposed)return;
        arranging=true;SuspendLayout();
        try{
            var work=Screen.FromControl(this).WorkingArea;
            bool chatOpen=drawer is Drawer.Chat or Drawer.Activity;
            bool prefs=drawer==Drawer.Settings;
            bool sending=input.TextLength>0;
            int room=work.Width-D(16),lead=D(43),line,cluster=Cluster(sending);
            const TextFormatFlags plain=TextFormatFlags.NoPrefix|TextFormatFlags.NoPadding|TextFormatFlags.SingleLine|TextFormatFlags.TextBoxControl;
            string value=input.Text;
            bool breaks=value.Contains('\n');
            int text=breaks?0:TextRenderer.MeasureText(value,input.Font,Size.Empty,plain).Width+D(16);
            (int width,stacked)=Shape(text,breaks,lead,cluster,Math.Min(D(Slim),room),Math.Min(D(Full),room),
                drawer!=Drawer.None||Busy?Math.Min(D(Card),room):null);
            int fieldWidth=stacked?width-lead-D(20):width-lead-cluster-D(6);
            if(input.Width!=fieldWidth)input.Width=fieldWidth;
            int lines=stacked?input.GetLineFromCharIndex(input.TextLength)+1:1;
            line=input.LineHeight;
            int rows=Math.Clamp(lines,1,Most),h=rows*line+(lines>Most?0:D(2));
            barHeight=stacked?D(11)+h+D(41):D(42);
            stateHeight=Busy?D(44):0;
            int top=barHeight+stateHeight;
            int body=prefs?D(499):drawer==Drawer.Chat?Math.Clamp(feed.MeasureHeight(width-D(22))+D(104),D(210),D(396)):chatOpen?D(396):0;
            body=Math.Min(body,Math.Max(0,work.Height-top-D(32)));
            int tall=top+body;
            radius=stacked||drawer!=Drawer.None||Busy?D(20):tall/2f;
            goal=DockBounds(work,new(width,tall),D(18),centered?null:new(anchor.X-width/2,anchor.Y));
            void At(Control c,int x,int y,int w,int height,bool visible=true){
                c.Visible=visible;
                if(visible)c.SetBounds(x,y,Math.Max(1,w),Math.Max(1,height));
            }
            At(input,lead,stacked?D(11):(barHeight-h)/2,fieldWidth,h);
            // The control may have scrolled before it had room for the new line.
            if(lines<=Most)input.ScrollLines(-input.FirstLine);
            else if(input.SelectionLength==0)input.ScrollToCaret();
            send.Visible=sending;
            chatButton.Selected=chatOpen;settings.Selected=prefs;
            int progress=running!=null?D(82):0;
            At(workingText,D(39),barHeight+D(3),progress,D(37),running!=null);
            At(status,D(39)+progress,barHeight+D(3),width-D(263)-progress,D(37),Busy);
            At(pause,width-D(222),barHeight+D(5),D(104),D(32),Busy);
            close.ForeColor=Busy?Flight.Rose:Flight.Soft;
            At(close,width-(Busy?D(113):D(168)),Busy?barHeight+D(5):top+D(12),Busy?D(100):D(116),D(32),Busy||chatOpen);
            At(talk,D(15),top+D(12),D(65),D(32),chatOpen);
            At(details,D(83),top+D(12),D(87),D(32),chatOpen);
            int available=width-D(348);
            int count=chat?.Screenshots.Count??0;
            screenshots.Text=available>=D(130)?$"Screenshots  {count}":$"Shots {count}";
            screenshots.AccessibleName=$"View screenshots ({count})";
            At(screenshots,D(175),top+D(12),Math.Min(available,D(146)),D(32),chatOpen&&running==null&&count>0);
            talk.Selected=drawer==Drawer.Chat;details.Selected=drawer==Drawer.Activity;
            At(fold,width-D(47),top+D(12),D(32),D(32),chatOpen);
            At(feed,D(11),top+D(55),width-D(22),body-D(102),drawer==Drawer.Chat);
            At(log,D(22),top+D(60),width-D(44),body-D(109),drawer==Drawer.Activity);
            At(meter,D(23),tall-D(42),width-D(46),D(36),chatOpen);
            At(prefsLabel,D(24),top+D(10),D(98),D(36),prefs);
            At(draftCorrections,D(128),top+D(10),width-D(224),D(36),prefs);
            At(min,width-D(88),top+D(12),D(32),D(32),prefs);
            At(exit,width-D(50),top+D(12),D(32),D(32),prefs);
            int row=Math.Min(D(44),(body-D(250))/5);
            Control[] groups=[provider,inference,modePicker,video,duration];
            for(int i=0;i<groups.Length;i++){
                int y=top+D(54)+row*i;
                At(settingsLabels[i],D(24),y,D(104),row-D(7),prefs);
                if(groups[i]==modePicker){
                    int pickerHeight=modePicker.PreferredHeight;
                    At(modePicker,D(128),y+Math.Max(0,(row-D(7)-pickerHeight)/2),D(116),pickerHeight,prefs);
                    At(targetPicker,D(256),y+Math.Max(0,(row-D(7)-pickerHeight)/2),width-D(274),pickerHeight,prefs);
                }else At(groups[i],D(128),y,width-D(146),row-D(7),prefs);
            }
            int opts=tall-D(104);
            At(autoMode,D(25),opts-D(90),D(145),D(36),prefs);
            At(autoInfo,D(175),opts-D(90),width-D(187),D(36),prefs);
            At(autoContext,D(25),opts-D(45),D(145),D(36),prefs);
            At(contextInfo,D(175),opts-D(45),width-D(187),D(36),prefs);
            At(cues,D(25),opts,D(138),D(36),prefs);
            At(pin,D(178),opts,D(150),D(36),prefs);
            At(chrome,width-D(167),opts,D(149),D(36),prefs);
            At(keysLabel,D(10),tall-D(45),width-D(20),D(30),prefs);
        }finally{ResumeLayout();arranging=false;}
        if(goal==Bounds&&Region!=null){glide.Stop();Place(goal);return;}
        // Motion shows where the extra room comes from. Respect the Windows setting.
        if(!Visible||Region==null||!SystemInformation.UIEffectsEnabled||!SystemInformation.IsMenuAnimationEnabled){
            glide.Stop();Place(goal);return;
        }
        glideFrom=Bounds;glideStart=Environment.TickCount64-10;
        glide.Start();GlideStep();
    }
    internal static Rectangle Between(Rectangle a,Rectangle b,double t){
        t=1-Math.Pow(1-Math.Clamp(t,0,1),3);
        int Mix(int from,int to)=>(int)Math.Round(from+(to-from)*t);
        return new(Mix(a.X,b.X),Mix(a.Y,b.Y),Mix(a.Width,b.Width),Mix(a.Height,b.Height));
    }
    void GlideStep(){
        if(IsDisposed||WindowState!=FormWindowState.Normal){glide.Stop();return;}
        double t=(Environment.TickCount64-glideStart)/150d;
        if(t>=1)glide.Stop();
        Place(t>=1?goal:Between(glideFrom,goal,t));
    }
    void Place(Rectangle next){
        bool was=arranging;arranging=true;
        try{
            bool reshape=next.Size!=Size||Region==null;
            // The outline belongs to the plate. Keep the bar one unit inside it.
            float inset=plateFailed?0:D(1)+.5f,round=Math.Min(radius,next.Height/2f)-inset;
            using(var clip=Flight.Round(new(inset,inset,next.Width-2*inset,next.Height-2*inset),round)){
                var old=Region;Region=new Region(clip);old?.Dispose();
            }
            Bounds=next;
            int edge=stacked?barHeight-D(35):(barHeight-D(28))/2,right=next.Width-D(8);
            if(send.Visible){send.SetBounds(right-D(28),edge,D(28),D(28));right-=D(34);}
            settings.SetBounds(right-D(28),edge,D(28),D(28));
            chatButton.SetBounds(right-D(58),edge,D(28),D(28));
            if(reshape)Update();
        }finally{arranging=was;}
        SyncPlate();Invalidate();
    }
    void SyncPlate(){
        if(!initialized||plateFailed||IsDisposed||!IsHandleCreated||!Visible)return;
        try{plate.Follow(Handle,Bounds,Math.Min(radius,Height/2f),DeviceDpi/96f,input.Focused);}
        catch(Exception e)when(e is InvalidOperationException or System.Runtime.InteropServices.ExternalException){
            plateFailed=true;plate.Conceal();
        }
    }
    protected override void OnPaint(PaintEventArgs e){
        base.OnPaint(e);if(!initialized)return;
        var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;
        int y=barHeight+stateHeight,width=goal.Width,tall=goal.Height;
        using var rule=new Pen(Flight.Edge);
        if(drawer!=Drawer.None){
            g.DrawLine(rule,D(21),y,width-D(21),y);
            if(drawer==Drawer.Settings){
                g.DrawLine(rule,D(21),tall-D(53),width-D(21),tall-D(53));
                g.DrawLine(rule,D(21),tall-D(208),width-D(21),tall-D(208));
            }
        }
        if(Busy){
            g.DrawLine(rule,D(21),barHeight,width-D(21),barHeight);
            float pulse=paused?0f:(float)(.5+.5*Math.Sin(Environment.TickCount64/230d));
            var color=paused?Flight.Violet:Flight.Mint;
            using var glow=new SolidBrush(Color.FromArgb((int)(25+40*pulse),color));
            using var core=new SolidBrush(color);
            g.FillEllipse(glow,D(17),barHeight+D(14),D(14),D(14));
            g.FillEllipse(core,D(21),barHeight+D(18),D(6),D(6));
        }
        Flight.Plane(g,new(D(14),D(10.5f),D(21),D(21)));
        if(unread){
            using var dot=new SolidBrush(Flight.Mint);g.FillEllipse(dot,chatButton.Left-D(5),chatButton.Top+D(2),D(6),D(6));
        }
        int total=stacked?input.LineTotal:1;
        if(total>Most){
            var track=ScrollTrack;
            float size=Math.Max(D(18),track.Height*Most/(float)total);
            float at=(track.Height-size)*Math.Min(1,input.FirstLine/(float)(total-Most));
            Flight.Fill(g,new(track.X,track.Y+at,D(3),size),D(2),Flight.Hex(0x5a5a78));
        }
        if(plateFailed){
            using var edge=new Pen(Flight.Hex(0x5d5a80),Math.Max(1.4f,DeviceDpi/75f));
            using var path=Flight.Round(new(1,1,Width-2,Height-2),radius);
            g.DrawPath(edge,path);
        }
    }
    protected override void OnMouseDown(MouseEventArgs e){
        base.OnMouseDown(e);
        if(e.Button!=MouseButtons.Left||e.Y>barHeight)return;
        if(e.Clicks==2&&e.X<D(42)){centered=true;ArrangeView();return;}
        glide.Stop();Place(goal);
        dragging=true;Capture=true;offset=e.Location;
    }
    protected override void OnMouseMove(MouseEventArgs e){
        base.OnMouseMove(e);
        if(!dragging||!Capture||(e.Button&MouseButtons.Left)==0)return;
        centered=false;
        var pos=Cursor.Position;
        Bounds=DockBounds(Screen.FromPoint(pos).WorkingArea,Size,0,new Point(pos.X-offset.X,pos.Y-offset.Y));
        goal=Bounds;anchor=new(Left+Width/2,Top);
    }
    protected override void OnMouseUp(MouseEventArgs e){dragging=false;Capture=false;base.OnMouseUp(e);}
}
