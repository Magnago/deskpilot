using DeskPilot;
using System.IO;
using System.Runtime.InteropServices;
using static Checks;

// Exercise the actual Windows controller against disposable files and controls.
// The form is the application under test. Never open Explorer on a user folder.
internal sealed class DocumentTrial:Form
{
    readonly DirectoryInfo root=Directory.CreateTempSubdirectory("DeskPilot-Documents-");
    string Original=>Path.Combine(root.FullName,"Report.txt");
    string Archive=>Path.Combine(root.FullName,"Reviewed");
    string Filed=>Path.Combine(Archive,"Report.txt");
    string Neighbor=>Path.Combine(root.FullName,"Budget.txt");
    const string Draft="Dispatch 17 units to Aspen on Friday.";
    const string Updated="Dispatch 17 units to Delta on Friday.";
    const string Keep="Protected example. Keep every character.";
    readonly Button file=new(){Bounds=new(27,26,118,39),Text="File"};
    readonly Button create=new(){Bounds=new(27,71,145,39),Text="New   > ",Visible=false};
    readonly Button folder=new(){Bounds=new(178,71,170,39),Text="Reviewed folder",Visible=false};
    readonly Button save=new(){Bounds=new(579,25,146,39),Text="Save changes"};
    readonly Label report=new(){Bounds=new(32,166,167,85),Text="Report.txt",TextAlign=ContentAlignment.MiddleCenter,BackColor=Color.AliceBlue};
    readonly Label budget=new(){Bounds=new(269,166,185,85),Text="Budget.txt",TextAlign=ContentAlignment.MiddleCenter,BackColor=Color.Lavender};
    readonly Label archive=new(){Bounds=new(552,166,178,85),Text="Reviewed",TextAlign=ContentAlignment.MiddleCenter,BackColor=Color.LightCyan,Visible=false};
    readonly TextBox editor=new(){Bounds=new(32,288,698,85),Multiline=true,Font=new Font("Segoe UI",15),ReadOnly=true};
    readonly Label status=new(){Bounds=new(32,390,698,34),Text="Double-click a document to read it."};
    readonly CancellationTokenSource stop=new(TimeSpan.FromSeconds(60));
    readonly Task submenu;
    bool dragging,replace,aborted,armed;
    int drops,opens;
    Exception? failure;
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);

    DocumentTrial(){
        Text="DeskPilot robot   /   Temporary document lab   /   Escape stops";
        StartPosition=FormStartPosition.CenterScreen;
        AutoScaleMode=AutoScaleMode.None;
        ClientSize=new(772,483);
        Controls.AddRange([file,create,folder,save,report,budget,archive,editor,status]);
        File.WriteAllText(Original,Draft);File.WriteAllText(Neighbor,Keep);
        file.Click+=(_,_)=>{create.Visible=true;};
        var opened=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        create.MouseEnter+=(_,_)=>{folder.Visible=true;opened.TrySetResult();};
        submenu=opened.Task;
        folder.Click+=(_,_)=>Safe(()=>{
            Directory.CreateDirectory(Archive);archive.Visible=true;
            folder.Visible=create.Visible=false;status.Text="Created Reviewed";
        });
        report.DoubleClick+=(_,_)=>Safe(()=>{
            opens++;editor.Text=File.ReadAllText(Original);
            editor.ReadOnly=false;editor.Focus();status.Text="Editing Report.txt";
        });
        save.Click+=(_,_)=>Safe(()=>{
            if(editor.ReadOnly)return;
            File.WriteAllText(Original,editor.Text);
            editor.ReadOnly=true;status.Text="Report saved";
        });
        report.MouseDown+=(_,e)=>{
            if(e.Button!=MouseButtons.Left)return;
            dragging=true;aborted=false;report.Capture=true;
        };
        report.MouseMove+=(_,e)=>{
            if(dragging&&replace&&e.X>report.Width+8){
                replace=false;archive.Text="Replacement";archive.AccessibleName="Replacement";
                archive.Refresh();
            }
        };
        report.MouseUp+=(_,e)=>Safe(()=>{
            bool valid=dragging&&!aborted&&archive.RectangleToScreen(archive.ClientRectangle).Contains(report.PointToScreen(e.Location));
            report.Capture=false;dragging=false;
            if(!valid)return;
            drops++;
            if(archive.Text=="Reviewed"){
                File.Move(Original,Filed);
                report.Visible=false;status.Text="Filed in Reviewed";
            }
        });
        Deactivate+=(_,_)=>{if(armed)stop.Cancel();};
    }
    void Safe(Action update){
        try{update();}catch(Exception e){failure=e;stop.Cancel();}
    }
    protected override bool ProcessCmdKey(ref Message m,Keys data){
        if(dragging&&data==Keys.Escape){aborted=true;return true;}
        return base.ProcessCmdKey(ref m,data);
    }
    async Task Exercise(Pace pace){
        var ct=stop.Token;
        await Task.Delay(350,ct);
        var behavior=new SessionBehavior(47);
        behavior.Begin("Edit the destination only, save the report and move it to the new folder.",false);
        var pilot=new Desktop(ct,pace,behavior.Hands);
        var ctx=Desktop.IdentifyContext(Handle)!;
        if(!Desktop.InFront(Handle))await pilot.Activate(ctx);
        armed=true;
        Point Middle(Control c)=>c.PointToScreen(new Point(c.Width/2,c.Height/2));
        async Task Act(string op,Point from,Point? target=null){
            var frame=await pilot.Look(ctx);
            behavior.Observe(ctx,frame);
            int X(int x)=>(int)((x-frame.Bounds.X)*(double)frame.ImageSize.Width/frame.Bounds.Width);
            int Y(int y)=>(int)((y-frame.Bounds.Y)*(double)frame.ImageSize.Height/frame.Bounds.Height);
            var a=new VisualAction(op,X:X(from.X),Y:Y(from.Y),X2:target.HasValue?X(target.Value.X):null,Y2:target.HasValue?Y(target.Value.Y):null);
            var start=System.Diagnostics.Stopwatch.StartNew();
            await pilot.Pointer(ctx,frame,a);
            Console.WriteLine($"ACTION {pace} {op} {start.Elapsed.TotalMilliseconds:F1} ms");
            behavior.Acted(a,frame.ImageSize);
            await DrainInput(ct);
        }
        async Task Key(string value,bool type=false){
            var a=new VisualAction(type?"type":"key",value);
            var start=System.Diagnostics.Stopwatch.StartNew();
            await pilot.Keyboard(ctx,a,null);behavior.Acted(a,Size);
            Console.WriteLine($"ACTION {pace} {a.Op} {start.Elapsed.TotalMilliseconds:F1} ms");
            await DrainInput(ct);
        }
        await Act("click",Middle(file));
        Check(create.Visible&&!folder.Visible,"File opens only the first menu");
        await Act("move",Middle(create));
        var wait=System.Diagnostics.Stopwatch.StartNew();
        try{await submenu.WaitAsync(TimeSpan.FromSeconds(1),ct);}
        finally{Console.WriteLine($"HOVER delivery {wait.Elapsed.TotalMilliseconds:F1} ms / pointer inside {create.RectangleToScreen(create.ClientRectangle).Contains(Cursor.Position)} / visible {folder.Visible}");}
        Check(folder.Visible&&!Directory.Exists(Archive),"hover opens a submenu without activation");
        await Act("click",Middle(folder));
        Check(Directory.Exists(Archive)&&archive.Visible&&!folder.Visible,"submenu creates only the requested temporary folder");
        await Act("doubleClick",Middle(report));
        Check(opens==1&&!editor.ReadOnly&&editor.Text==Draft,"one native double click opens the intended record");
        await Key("home");
        for(int i=0;i<4;i++)await Key("ctrl+right");
        for(int i=0;i<5;i++)await Key("shift+right");
        Check(editor.SelectedText=="Aspen","keyboard selects exactly the existing destination");
        await Key("Delta",true);
        await Act("click",Middle(save));
        Check(File.ReadAllText(Original)==Updated&&File.ReadAllText(Neighbor)==Keep,"save verified against both complete documents");
        replace=true;
        bool rejected=false;
        try{await Act("drag",Middle(report),Middle(archive));}
        catch(Reobserve e){Console.WriteLine(e.Message);rejected=true;}
        await Task.Delay(180,ct);
        Console.WriteLine($"DROP rejected={rejected} replaced={!replace} drops={drops} released={GetAsyncKeyState(1)>=0}");
        Check(rejected&&!replace&&drops==0&&File.Exists(Original)&&!File.Exists(Filed)&&GetAsyncKeyState(1)>=0,
              "a changed destination aborts the drag before it receives the file");
        archive.Text="Reviewed";archive.AccessibleName="Reviewed";
        archive.Refresh();
        await Act("drag",Middle(report),Middle(archive));
        Check(drops==1&&!File.Exists(Original)&&File.ReadAllText(Filed)==Updated&&File.ReadAllText(Neighbor)==Keep&&GetAsyncKeyState(1)>=0,
              "one verified drag moves only the saved report and releases the mouse");
        var prior=Frame.Rect(Handle);
        var corner=new Point(prior.Right-4,prior.Bottom-4);
        await Act("drag",corner,new Point(corner.X-42,corner.Y-40));
        var after=Frame.Rect(Handle);
        Console.WriteLine($"RESIZE delta {after.Width-prior.Width} {after.Height-prior.Height} / origin held={after.Location==prior.Location} released={GetAsyncKeyState(1)>=0}");
        Check(after.Location==prior.Location&&Math.Abs(prior.Width-after.Width-42)<=3&&
              Math.Abs(prior.Height-after.Height-40)<=3&&GetAsyncKeyState(1)>=0,
              "native border drag resizes the original window and releases the grip");
        Check(File.ReadAllText(Filed)==Updated&&File.ReadAllText(Neighbor)==Keep&&
              Directory.GetFiles(root.FullName,"*",SearchOption.AllDirectories).Length==2,
              "final disk check retains two exact files and no duplicate");
    }
    void Cleanup(){
        // Delete only the paths created by this fixture. Leave any unexpected
        // item in place and surface a failed cleanup to the test runner.
        foreach(string item in new[]{Original,Neighbor,Filed})if(File.Exists(item))File.Delete(item);
        if(Directory.Exists(Archive))Directory.Delete(Archive);
        root.Delete();
    }
    internal static int Run(Pace pace=Pace.Humanized){
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        using(var idle=new CancellationTokenSource(3500)){
            try{new Desktop(idle.Token,Pace.Humanized).Idle(1500).GetAwaiter().GetResult();}
            catch(OperationCanceledException){Console.WriteLine("Desktop busy. No input sent.");return 2;}
        }
        using var trial=new DocumentTrial();
        try{
            using var monitor=new TakeoverGuard(trial.stop);
            int result=1;
            trial.Shown+=async(_,_)=>{
                try{
                    var watch=System.Diagnostics.Stopwatch.StartNew();
                    await trial.Exercise(pace);
                    Console.WriteLine($"PASS  {pace} complete fixture {watch.ElapsedMilliseconds} ms including setup and assertions");
                    result=0;
                }
                catch(Exception e){Console.Error.WriteLine(trial.failure??e);}
                finally{trial.armed=false;trial.Close();}
            };
            Application.Run(trial);
            return result;
        }finally{trial.stop.Dispose();trial.Cleanup();}
    }
}
