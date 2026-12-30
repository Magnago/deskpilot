using System.Runtime.InteropServices;
using DeskPilot;
using static Checks;

internal sealed class WorkflowTrial:Form
{
    // All data stays inside this form. No system clipboard reads, writes or backups.
    sealed class SampleClipboard:ITransferPort,IDisposable
    {
        DataObject data=new();
        uint sequence=2;
        internal Action? Published;
        Bitmap? picture;
        public ClipboardStamp ReadStamp()=>new(sequence,(uint)Environment.ProcessId);
        internal string Text=>data.GetText();
        internal void Copy(string value){
            data=new DataObject();
            data.SetText(value);
            sequence++;
        }
        public ClipboardStamp PutImage(Bitmap image,ClipboardStamp expected,bool temporary){
            if(ReadStamp()!=expected)throw new Handoff("Data changed.");
            picture?.Dispose();
            picture=new Bitmap(image);
            data=new DataObject();data.SetImage(picture);sequence++;
            Published?.Invoke();
            return ReadStamp();
        }
        internal Bitmap Image()=>new(data.GetImage()!);
        public bool ClearTemporary(ClipboardStamp expected){
            if(ReadStamp()==expected){data=new DataObject();sequence++;Dispose();}
            return true;
        }
        public void Dispose(){picture?.Dispose();picture=null;}
    }
    sealed class SampleBox(SampleClipboard port):TextBox
    {
        protected override bool ProcessCmdKey(ref Message message,Keys keys){
            if(keys==(Keys.Control|Keys.C)){
                if(SelectionLength>0)port.Copy(SelectedText);
                return true;
            }
            if(keys==(Keys.Control|Keys.V)){SelectedText=port.Text;return true;}
            return base.ProcessCmdKey(ref message,keys);
        }
    }

    enum Reply { Normal, Delayed, Ignore, Corrupt, Duplicate, Replace, Neighbor }
    // A real Windows RichEdit. Only the source of its data is private.
    // Intercept Ctrl+V so no test accesses the interactive clipboard.
    sealed class DraftEditor(SampleClipboard port):RichTextBox
    {
        internal int Attempts;
        internal bool MoveOnControl;
        protected override void OnKeyDown(KeyEventArgs e){
            base.OnKeyDown(e);
            if(MoveOnControl&&e.KeyCode==Keys.ControlKey){
                MoveOnControl=false;
                Select(0,1);
            }
        }
        internal Reply Response;
        internal Task Delivery=Task.CompletedTask;
        internal void ResetDraft(Reply reply){
            Response=reply;
            Text="Before\n|\nAfter";
            Select(Text.IndexOf('|'),1);
            Refresh();
        }
        protected override bool ProcessCmdKey(ref Message message,Keys keys){
            if(keys!=(Keys.Control|Keys.V))return base.ProcessCmdKey(ref message,keys);
            Attempts++;
            Delivery=Deliver();
            return true;
        }
        async Task Deliver(){
            using var image=port.Image();
            if(Response==Reply.Ignore)return;
            if(Response==Reply.Delayed)await Task.Delay(370);
            if(IsDisposed||!Focused)return;
            if(Response==Reply.Corrupt)image.SetPixel(image.Width-1,image.Height-1,Color.Crimson);
            using var png=new System.IO.MemoryStream();
            image.Save(png,System.Drawing.Imaging.ImageFormat.Png);
            string hex=Convert.ToHexString(png.ToArray());
            int w=(int)Math.Round(1440.0*image.Width/DeviceDpi),h=(int)Math.Round(1440.0*image.Height/DeviceDpi);
            var figure=@"{\pict\pngblip\picw"+image.Width+@"\pich"+image.Height+@"\picwgoal"+w+@"\pichgoal"+h+" "+hex+"}";
            SelectedRtf=@"{\rtf1\ansi "+figure+(Response==Reply.Duplicate?@"\line "+figure:"")+"}";
            if(Response==Reply.Neighbor){
                Select(0,1);SelectedText="X";
            }
            if(Response==Reply.Replace)port.Copy("foreign");
            Refresh();
        }
        // Never let a programmatic paste request reach the OS clipboard.
        protected override void WndProc(ref Message msg){
            if(msg.Msg==0x0302)return;
            base.WndProc(ref msg);
        }
    }

    readonly SampleClipboard port=new();
    readonly Panel chart=new(){Bounds=new(30,50,322,166),BackColor=Color.FromArgb(17,99,167)};
    readonly PictureBox draft=new(){Bounds=new(408,50,322,166),BackColor=Color.White};
    readonly Button insert=new(){Text="Insert selected figure",Bounds=new(440,227,240,36)};
    readonly TextBox locked=new(){Bounds=new(35,320,245,28),UseSystemPasswordChar=true,Text="sample only"};
    readonly SampleBox source,destination;
    readonly CancellationTokenSource stop=new(TimeSpan.FromSeconds(32));
    bool armed;
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
    WorkflowTrial(){
        Text="DeskPilot robotics lab   ·   Region selection and private draft   ·   Esc to stop";
        StartPosition=FormStartPosition.CenterScreen;
        ClientSize=new(770,380);
        AutoScaleMode=AutoScaleMode.None;
        source=new(port){Bounds=new(30,274,320,30),Text="Kepler 41",ShortcutsEnabled=false};
        destination=new(port){Bounds=new(408,274,322,30),Text="Before | After",ShortcutsEnabled=false};
        chart.Paint+=(_,e)=>{
            e.Graphics.FillRectangle(Brushes.Orange,65,68,37,75);
            e.Graphics.FillRectangle(Brushes.White,122,42,37,101);
            e.Graphics.FillRectangle(Brushes.Orange,179,93,37,50);
            e.Graphics.FillRectangle(Brushes.White,236,24,37,119);
        };
        insert.Click+=(_,_)=>{draft.Image?.Dispose();draft.Image=port.Image();};
        Controls.AddRange([chart,draft,insert,source,destination,locked,
            new Label{Text="Figure 1   ·   Sample observations",Bounds=new(30,21,320,25)},
            new Label{Text="Local draft   ·   Private transfer",Bounds=new(408,21,320,25)}]);
        Deactivate+=(_,_)=>{if(armed){Console.WriteLine("Focus lost. Stopping trial.");stop.Cancel();}};
    }
    static async Task Reject<T>(Func<Task> attempt,string title) where T:Exception{
        try{await attempt();}catch(T){Check(true,title);return;}
        throw new InvalidOperationException(title);
    }
    static VisualAction Select(Frame f,Rectangle area){
        int X(int x)=>(int)Math.Round((x-f.Bounds.Left)*(double)f.ImageSize.Width/f.Bounds.Width);
        int Y(int y)=>(int)Math.Round((y-f.Bounds.Top)*(double)f.ImageSize.Height/f.Bounds.Height);
        return new("capture",Box:[X(area.Left),Y(area.Top),X(area.Right),Y(area.Bottom)]);
    }
    async Task Exercise(Pace pace){
        var ct=stop.Token;
        using var escape=new System.Threading.Timer(_=>{
            if(GetAsyncKeyState(27)<0)try{stop.Cancel();}catch(ObjectDisposedException){}
        },null,0,15);
        await Task.Delay(350,ct);
        var desktop=new Desktop(ct,pace,new SessionBehavior(44).Hands){Transfers=new(port)};
        var ctx=Desktop.IdentifyContext(Handle)!;
        if(!Desktop.InFront(Handle))await desktop.Activate(ctx);
        armed=true;
        Check(Desktop.InFront(Handle),"only the disposable form is active");
        int presses=0;
        Desktop.InputProbe+=e=>presses++;
        var pointer=Cursor.Position;
        var frame=await desktop.Look(ctx);
        var bounds=chart.RectangleToScreen(chart.ClientRectangle);
        var capture=Select(frame,bounds);
        const string request="Take a screenshot of the chart and paste it in the local draft.";
        var zoom=await desktop.Look(ctx,bounds);
        Check(zoom.Bounds==bounds&&pointer==Cursor.Position&&presses==0,"internal zoom leaves cursor and buttons alone");
        await Reject<Handoff>(()=>desktop.SelectRegion(ctx,frame,capture,"Explain the chart."),"no region export on an inspection request");
        var secret=Select(frame,locked.RectangleToScreen(locked.ClientRectangle));
        await Reject<Handoff>(()=>desktop.SelectRegion(ctx,frame,secret,request),"real UI Automation protected area blocked");
        Check(Cursor.Position==pointer&&presses==0,"refusals before movement");
        var extents=new HashSet<Rectangle>();
        desktop.Transfers.BeginSelection();
        var watch=System.Diagnostics.Stopwatch.StartNew();
        using var image=await desktop.SelectRegion(ctx,frame,capture,request,r=>extents.Add(r));
        Console.WriteLine($"ACTION {pace} capture {watch.Elapsed.TotalMilliseconds:F1} ms");
        if(pace==Pace.Robot)Check(extents.SetEquals([bounds])&&Cursor.Position==pointer&&presses==0,
            "Robot checks the full crop without simulating pointer travel");
        else Check(extents.Count>4&&extents.Contains(bounds)&&extents.All(bounds.Contains)&&
              Cursor.Position==new Point(bounds.Right-1,bounds.Bottom-1)&&presses==0,"visible progressive selection without clicking the document");
        Check(image.Size==bounds.Size&&image.GetPixel(19,16)==Color.FromArgb(17,99,167)&&
              image.GetPixel(78,83).ToArgb()==Color.Orange.ToArgb(),"native crop preserves size and exact RGB samples");
        for(int y=0;y<image.Height;y++)for(int x=0;x<image.Width;x++){
            int expected=(new Rectangle(65,68,37,75).Contains(x,y)||new Rectangle(179,93,37,50).Contains(x,y)
                ?Color.Orange:new Rectangle(122,42,37,101).Contains(x,y)||new Rectangle(236,24,37,119).Contains(x,y)
                ?Color.White:chart.BackColor).ToArgb();
            if(image.GetPixel(x,y).ToArgb()!=expected)throw new Exception($"Unexpected pixel at {x},{y}");
        }
        Check(true,$"all {image.Width*image.Height} native chart pixels match");
        Check(!Application.OpenForms.Cast<Form>().Any(f=>f is RegionSelection),"selection guide closed");
        await Reject<Handoff>(()=>desktop.Keyboard(ctx,new("paste"),image),"image paste refused in an unapproved app");
        desktop.Transfers.Publish(image,true);
        desktop.Transfers.CheckImage();
        async Task ClickControl(Control control){
            var view=await desktop.Look(ctx);
            var p=control.PointToScreen(new Point(control.Width/2,control.Height/2));
            await desktop.Pointer(ctx,view,new("click",X:p.X-view.Bounds.Left,Y:p.Y-view.Bounds.Top));
            await DrainInput(ct);
        }
        await ClickControl(insert);
        Check(draft.Image is Bitmap displayed&&WindowsTransfer.SamePixels(image,displayed)&&
              destination.Text=="Before | After"&&desktop.Transfers.Finish(),"insert the selected figure once in a private draft");
        async Task Key(string key){
            await desktop.Keyboard(ctx,new("key",key),null);
            await DrainInput(ct);
        }
        await ClickControl(source);
        await Key("home");await Key("shift+end");
        Check(source.SelectedText==source.Text,"native keyboard selection");
        await Key("ctrl+c");
        Check(port.Text==source.Text,"native Ctrl+C captured the sample selection in the private data object");
        await ClickControl(destination);
        await Key("home");
        for(int i=0;i<7;i++)await Key("right");
        await Key("shift+right");
        Check(destination.SelectedText=="|","only the requested placeholder is selected");
        await Key("ctrl+v");
        Check(destination.Text=="Before Kepler 41 After"&&source.Text=="Kepler 41","native Ctrl+V retained both neighbors and the source");
        port.Copy("changed");
        await Reject<Handoff>(()=>Key("ctrl+v"),"clipboard replacement stops another paste");
        Check(destination.Text=="Before Kepler 41 After","no content changed after ownership loss");
        int inputs=presses;
        frame=await desktop.Look(ctx);
        bool changed=false;
        await Reject<Reobserve>(async ()=>{
            using var invalid=await desktop.SelectRegion(ctx,frame,capture,request,r=>{
                if(!changed&&r.Width>40){chart.BackColor=Color.Brown;chart.Refresh();changed=true;}
            });
        },"changed pixels during selection discarded");
        Check(changed&&presses==inputs,"source update did not trigger any clicks or keys");
        frame=await desktop.Look(ctx);
        using var cancel=CancellationTokenSource.CreateLinkedTokenSource(ct);
        var interrupted=new Desktop(cancel.Token,pace);
        await Reject<OperationCanceledException>(async ()=>{
            using var invalid=await interrupted.SelectRegion(ctx,frame,capture,request,r=>{if(r.Width>35)cancel.Cancel();});
        },"selection cancellation");
        ct.ThrowIfCancellationRequested();
        Check(presses==inputs&&!Application.OpenForms.Cast<Form>().Any(f=>f is RegionSelection)&&port.Text=="changed","guide and input cleanup after cancellation");
        Console.WriteLine($"Observed {extents.Count} unique selection extents.");
    }

    async Task ExercisePaste(Pace pace){
        var ct=stop.Token;
        using var escape=new System.Threading.Timer(_=>{
            if(GetAsyncKeyState(27)<0)try{stop.Cancel();}catch(ObjectDisposedException){}
        },null,0,15);
        using var editor=new DraftEditor(port){Bounds=new(392,36,358,329),DetectUrls=false,ShortcutsEnabled=false,
            Font=new Font("Segoe UI",10),AccessibleName="Private figure draft",ScrollBars=RichTextBoxScrollBars.None};
        Controls.Add(editor);editor.BringToFront();
        // Register just this test executable as a draft editor in the short-lived
        // fixture process. The production catalog and launch rules are unchanged.
        var saved=AppSpec.All[^1];
        AppSpec.All[^1]=new AppSpec("Disposable draft",Environment.ProcessPath,LocalEditor:true);
        try{
            await Task.Delay(300,ct);
            var ctx=Desktop.IdentifyContext(Handle)!;
            var desktop=new Desktop(ct,pace,new SessionBehavior(44).Hands){Transfers=new(port)};
            if(!Desktop.InFront(Handle))await desktop.Activate(ctx);
            armed=true;
            Check(ctx.App?.Name=="Disposable draft"&&Desktop.InFront(Handle),"only the private editor owns input");
            editor.Focus();
            var view=await desktop.Look(ctx);
            var bounds=new Rectangle(chart.PointToScreen(new Point(42,15)),new Size(240,120));
            var capture=Select(view,bounds);
            using var image=await desktop.SelectRegion(ctx,view,capture,"Take a screenshot of the chart and paste into this draft.");
            var evidence=new PasteEvidence(image);
            editor.ResetDraft(Reply.Normal);
            desktop.Transfers.BeginSelection();
            port.Published=()=>editor.Select(0,1);
            try{
                await Reject<Handoff>(()=>desktop.Keyboard(ctx,new("paste"),image),"selection changed on publication");
                Check(editor.Attempts==0&&editor.SelectedText=="B"&&desktop.Transfers.Finish(),
                    "changed selection receives no paste and private data is released");
            }finally{port.Published=null;}
            if(pace==Pace.Humanized){
                editor.ResetDraft(Reply.Normal);
                desktop.Transfers.BeginSelection();
                editor.MoveOnControl=true;
                await Reject<Handoff>(()=>desktop.Keyboard(ctx,new("paste"),image),"selection moved on modifier");
                await DrainInput(ct);
                Check(!editor.MoveOnControl&&editor.Attempts==0&&editor.SelectedText=="B"&&
                    GetAsyncKeyState(17)>=0&&desktop.Transfers.Finish(),"late selection change cancels V and releases Ctrl");
            }
            using(var cancel=CancellationTokenSource.CreateLinkedTokenSource(ct)){
                var interrupted=new Desktop(cancel.Token,pace){Transfers=new(port)};
                interrupted.Transfers.BeginSelection();
                port.Published=cancel.Cancel;
                try{
                    await Reject<OperationCanceledException>(()=>interrupted.Keyboard(ctx,new("paste"),image),"cancellation after publication");
                    Check(editor.Attempts==0&&interrupted.Transfers.Finish(),"cancelled transfer sends no shortcut");
                }finally{port.Published=null;}
            }
            foreach(var reply in new[]{Reply.Normal,Reply.Delayed,Reply.Ignore,Reply.Corrupt,Reply.Duplicate,Reply.Neighbor,Reply.Replace}){
                ct.ThrowIfCancellationRequested();
                editor.ResetDraft(reply);
                await DrainInput(ct);
                int attempts=editor.Attempts;
                desktop.Transfers.BeginSelection();
                string? reason=null;
                var watch=System.Diagnostics.Stopwatch.StartNew();
                try{await desktop.Keyboard(ctx,new("paste"),image);}
                catch(Handoff e){reason=e.Message;}
                await DrainInput(ct);
                await editor.Delivery.WaitAsync(ct);
                using var rendered=new Bitmap(editor.Width,editor.Height);
                editor.DrawToBitmap(rendered,new Rectangle(Point.Empty,editor.Size));
                var count=evidence.Find(rendered,ct);
                Console.WriteLine($"{pace} {reply} at {editor.DeviceDpi} dpi, {watch.ElapsedMilliseconds} ms, received {editor.Attempts-attempts}, rendered {count}, result {reason??"exact"}");
                Check(editor.Attempts==attempts+1,"the editor received exactly one native paste shortcut");
                if(reply==Reply.Neighbor){
                    Check(reason?.Contains("Surrounding text")==true&&editor.Text.StartsWith("Xefore")&&
                        count==PasteEvidence.Count.One,"correct pixels cannot hide a changed neighboring line");
                    Check(desktop.Transfers.Finish(),"cleanup after damaged neighboring text");
                    continue;
                }
                if(reason==null)Check(desktop.PasteTextChecked,"native selection and surrounding text were verified");
                Check(editor.Text.StartsWith("Before\n")&&editor.Text.EndsWith("\nAfter")&&
                    editor.Text.Contains('|')==(reply==Reply.Ignore),"both neighboring lines and the intended placeholder state survive");
                Check((reason==null)==(reply is Reply.Normal or Reply.Delayed),"only a verified paste reports success");
                if(reply!=Reply.Replace)
                    Check(count==(reply switch{Reply.Normal or Reply.Delayed=>PasteEvidence.Count.One,
                        Reply.Duplicate=>PasteEvidence.Count.Multiple,_=>PasteEvidence.Count.None}),"independent RichEdit rendering agrees");
                Check(desktop.Transfers.Finish()&&GetAsyncKeyState(17)>=0&&GetAsyncKeyState(86)>=0,
                    "release modifiers and finish cleanup");
                if(reply==Reply.Replace)Check(port.Text=="foreign","preserve replacement clipboard contents");
                if(reply==Reply.Normal){
                    desktop.Transfers.BeginSelection();
                    await Reject<Handoff>(()=>desktop.Keyboard(ctx,new("paste"),image),"existing image stops a duplicate paste");
                    Check(editor.Attempts==attempts+1,"duplicate refusal sends no shortcut");
                }
            }
        }finally{AppSpec.All[^1]=saved;}
    }

    internal static int Run(Pace pace=Pace.Humanized,bool paste=false){
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        using(var start=new CancellationTokenSource(3500)){
            try{new Desktop(start.Token,Pace.Humanized).Idle(1500).GetAwaiter().GetResult();}
            catch(OperationCanceledException){Console.WriteLine("Desktop busy. No input sent.");return 2;}
        }
        using var trial=new WorkflowTrial();
        using var deadline=trial.stop;
        using var guard=new TakeoverGuard(deadline);
        int result=1;
        trial.Shown+=async(_,_)=>{
            try{
                    var watch=System.Diagnostics.Stopwatch.StartNew();
                    if(paste)await trial.ExercisePaste(pace);
                    else await trial.Exercise(pace);
                    Console.WriteLine($"PASS  {pace} complete fixture {watch.ElapsedMilliseconds} ms including setup and assertions");
                    result=0;
                }
            catch(Exception e){Console.Error.WriteLine(e);}
            finally{
                trial.armed=false;
                Desktop.ResetInputProbe();
                trial.port.Dispose();trial.draft.Image?.Dispose();trial.Close();
            }
        };
        Application.Run(trial);
        return result;
    }
}
