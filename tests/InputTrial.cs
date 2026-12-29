using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Automation;
using System.Windows.Forms;
using DeskPilot;

internal sealed class InputTrial:Form
{
    sealed class StableTextBox:TextBox
    {
        [DllImport("user32.dll")] static extern bool HideCaret(nint window);
        internal void FreezeCaret()=>HideCaret(Handle);
    }
    readonly StableTextBox field=new(){Multiline=true,Dock=DockStyle.Fill,Font=new Font("Segoe UI",14),ScrollBars=ScrollBars.Vertical};
    readonly string filler=string.Join(Environment.NewLine,Enumerable.Range(1,80).Select(i=>$"Scrollable line {i}."));
    readonly List<(long Ms,uint Kind,uint Mouse,int Wheel,ushort Character,uint Flags,Point Position)> events=[];
    readonly List<(long Ms,Point Position)> motion=[];
    readonly string typed="Variable human typing test.";
    readonly Stopwatch clock=Stopwatch.StartNew();
    [DllImport("user32.dll",EntryPoint="mouse_event")] static extern void MouseEvent(uint flags,int x,int y,int data,nint extra);
    readonly bool repeat=Environment.GetCommandLineArgs().Contains("--interruptions");
    InputTrial()
    {
        Text="DeskPilot humanized input test";Width=680;Height=360;TopMost=true;
        StartPosition=FormStartPosition.CenterScreen;
        Controls.Add(field);
    }
    // A separate thread sees every position. A UI timer only ticks every 15 ms
    // and would merge neighbouring steps into one apparent jump.
    async Task Watch(CancellationToken done)=>await Task.Run(()=>{
        while(!done.IsCancellationRequested){
            var now=Cursor.Position;
            if(motion.Count==0||motion[^1].Position!=now)motion.Add((Stopwatch.GetTimestamp(),now));
            // Sleep(1) can last 15 ms on Windows, so spin instead.
            Thread.SpinWait(200);
        }
    });
    void Progress(string step)=>Console.WriteLine("INPUT STEP  "+step);
    void Check(bool ok,string title)
    {
        if(!ok)throw new InvalidOperationException(title);
        Console.WriteLine("PASS  "+title);
    }
    async Task Run()
    {
        Show();Activate();TopMost=true;field.Text=filler;
        await Task.Delay(700);
        // Windows may give the front to another program during startup.
        for(int i=0;i<10&&!Desktop.InFront(Handle);i++){Activate();Desktop.SetForegroundWindow(Handle);await Task.Delay(300);}
        Check(Desktop.InFront(Handle),"the test window is in front");
        var stop=new CancellationTokenSource(TimeSpan.FromSeconds(60));
        var desktop=new Desktop(stop.Token,Pace.Humanized);
        var context=Desktop.IdentifyContext(Handle)!;
        var frame=await desktop.Look(context);
        var root=AutomationElement.FromHandle(Handle);
        var edit=(AutomationElement)root.FindFirst(TreeScope.Descendants,new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Edit))!;
        var clickPoint=edit.Current.BoundingRectangle;
        var click=new Point((int)(clickPoint.X+clickPoint.Width/2),(int)(clickPoint.Y+clickPoint.Height/2));
        Desktop.InputProbe+=(kind,mouse,wheel,character,flags,position)=>
            events.Add((Stopwatch.GetTimestamp(),kind,mouse,wheel,character,flags,position));
        try
        {
            Progress("move");
            Cursor.Position=new(Math.Max(0,click.X-450),Math.Max(0,click.Y-180));
            using(var done=new CancellationTokenSource()){
                var watching=Watch(done.Token);
                await Task.Delay(50);
                await desktop.Pointer(context,frame,new VisualAction("move",X:field.Width/2,Y:field.Height/2));
                done.Cancel();await watching;
            }
            var samples=motion.ToArray();
            if(samples.Length>1)
                Progress($"pointer elapsed {Stopwatch.GetElapsedTime(samples[1].Ms,samples[^1].Ms).TotalMilliseconds:F0} ms / samples {samples.Length}");
            double[] steps=[..samples.Zip(samples.Skip(1),(a,b)=>Math.Sqrt(Math.Pow(a.Position.X-b.Position.X,2)+Math.Pow(a.Position.Y-b.Position.Y,2)))];
            if(steps.Max()>=45)foreach(var (a,b) in samples.Zip(samples.Skip(1)).Where(x=>x.First.Position!=x.Second.Position))
                Progress($"jump {Stopwatch.GetElapsedTime(a.Ms,b.Ms).TotalMilliseconds:F1} ms {a.Position} -> {b.Position}");
            double[] activeSteps=[..steps.Where(x=>x>0)];
            Check(samples.Length>20,$"pointer path is sampled smoothly ({samples.Length} samples)");
            Check(steps.Max()<45,$"pointer has no large coordinate jumps ({steps.Max():F0} px max)");
            var firstHalf=activeSteps.Take(Math.Max(1,activeSteps.Length/4)).Average();
            var secondHalf=activeSteps.TakeLast(Math.Max(1,activeSteps.Length/4)).Average();
            Check(activeSteps.Take(3).Average()<activeSteps.Max()/2,$"pointer accelerates from rest ({activeSteps.Take(3).Average():F1} of {activeSteps.Max():F0} px)");
            Check(firstHalf>secondHalf,$"pointer decelerates into its target ({firstHalf:F1} -> {secondHalf:F1} px/sample)");
            Progress("click");
            field.FreezeCaret();
            var clickFrame=await desktop.Look(context);
            try{await desktop.Pointer(context,clickFrame,new VisualAction("click",X:field.Width/2,Y:field.Height/2));}
            finally{Activate();field.Focus();}
            int down=events.Count(x=>(x.Mouse&2)!=0),up=events.Count(x=>(x.Mouse&4)!=0);
            Check(down==1&&up==1,"real Windows click has one press and one release");
            long press=events.Single(x=>(x.Mouse&2)!=0).Ms,release=events.Single(x=>(x.Mouse&4)!=0).Ms;
            double hold=Stopwatch.GetElapsedTime(press,release).TotalMilliseconds;
            Check(hold>=35&&hold<=350,$"mouse hold is human-sized ({hold:F0} ms)");
            // Start at the top: the command below scrolls down.
            field.Select(0,0);field.ScrollToCaret();
            await Task.Delay(200);
            int scrollPosition=field.GetPositionFromCharIndex(0).Y;
            Progress("scroll");
            field.FreezeCaret();
            var scrollFrame=await desktop.Look(context);
            try{await desktop.Pointer(context,scrollFrame,new VisualAction("scroll",X:field.Width/2,Y:field.Height/2,Amount:-5));}
            finally{Activate();field.Focus();}
            await Task.Delay(250);
            int wheels=events.Count(x=>(x.Mouse&0x800)!=0);
            Check(wheels==5,"multi-tick wheel command dispatches individual ticks");
            Check(field.GetPositionFromCharIndex(0).Y<scrollPosition,"real wheel events scroll the target");
            long[] wheelTimes=[..events.Where(x=>(x.Mouse&0x800)!=0).Select(x=>x.Ms)];
            double[] wheelGaps=[..wheelTimes.Zip(wheelTimes.Skip(1),(a,b)=>Stopwatch.GetElapsedTime(a,b).TotalMilliseconds)];
            Check(wheelGaps.All(x=>x>=35)&&wheelGaps.Select(x=>Math.Round(x)).Distinct().Count()>2,
                $"wheel ticks have variable spacing ({wheelGaps.Average():F0} ms mean)");
            Progress("double click");
            events.Clear();
            int doubles=0;
            field.MouseDoubleClick+=(_,_)=>doubles++;
            for(int i=0;i<3;i++){
                await Task.Delay(SystemInformation.DoubleClickTime+100);
                field.FreezeCaret();
                var doubleFrame=await desktop.Look(context);
                try{await desktop.Pointer(context,doubleFrame,new VisualAction("doubleClick",X:field.Width/2,Y:field.Height/2));}
                finally{Activate();field.Focus();}
                await Task.Delay(100);
            }
            Check(doubles==3,$"Windows recognises each double click ({doubles} of 3)");
            Progress("drag");
            await Task.Delay(SystemInformation.DoubleClickTime+100);
            field.Select(0,0);events.Clear();
            field.FreezeCaret();
            var dragFrame=await desktop.Look(context);
            await desktop.Pointer(context,dragFrame,new VisualAction("drag",X:60,Y:field.Height/3,X2:200,Y2:field.Height*2/3));
            await Task.Delay(100);
            Check(field.SelectionLength>20,$"drag selects text ({field.SelectionLength} characters)");
            Check(events.Count(x=>(x.Mouse&2)!=0)==1&&events.Count(x=>(x.Mouse&4)!=0)==1,"drag has one press and one release");
            Progress("right click");
            events.Clear();field.ContextMenuStrip=new();
            int menus=0;
            field.ContextMenuStrip.Opening+=(_,e)=>{menus++;e.Cancel=true;};
            field.Select(0,0);field.FreezeCaret();
            var rightFrame=await desktop.Look(context);
            await desktop.Pointer(context,rightFrame,new VisualAction("rightClick",X:field.Width/2,Y:field.Height/2));
            await Task.Delay(100);
            Check(menus==1,"right click opens one menu");
            Progress("interruption");
            // Bump the mouse early, in mid stroke and near the target.
            foreach(int moment in repeat?[..Enumerable.Range(0,45).Select(i=>20+i*11)]:new[]{60,155,200,315,380}){
                field.FreezeCaret();
                var bumpFrame=await desktop.Look(context);
                events.Clear();
                var from=new Point(Math.Max(0,click.X-450),Math.Max(0,click.Y-180));
                Cursor.Position=from;
                motion.Clear();
                long begun=Stopwatch.GetTimestamp();
                using var done=new CancellationTokenSource();
                var watching=Watch(done.Token);
                var bumped=desktop.Pointer(context,bumpFrame,new VisualAction("click",X:field.Width/2,Y:field.Height/2));
                await Task.Delay(moment);
                // Real relative movement, as a hand sends it. Setting the cursor position
                // directly is not equivalent: Windows can undo it within a millisecond.
                var at=Cursor.Position;
                bool jump=moment%2==0;
                if(jump)MouseEvent(1,90,60,0,0);
                else for(int i=0;i<6;i++){MouseEvent(1,15,10,0,0);await Task.Delay(1);}
                string outcome="click completed";
                try{await bumped;}catch(InteractionChangedException e){outcome=e.Message;}
                done.Cancel();await watching;
                string trail=string.Join(" ",motion.Where(x=>x.Ms>=begun).Select(x=>$"{Stopwatch.GetElapsedTime(begun,x.Ms).TotalMilliseconds:F0}:{x.Position.X},{x.Position.Y}"));
                bool stopped=outcome!="click completed"&&!events.Any(x=>x.Mouse!=0);
                Check(stopped,$"a mouse {(jump?"jolt":"drift")} after {moment} ms stops the click ({outcome})"+(stopped?"":" / nudged from "+at+" / "+trail));
                field.Focus();
            }
            if(repeat)return;
            field.Clear();field.Focus();events.Clear();
            Progress("type");
            await desktop.Keyboard(context,new VisualAction("type",typed),null);
            Check(field.Text==typed,"humanized typing preserves every character");
            long[] chars=[..events.Where(x=>x.Character!=0&&x.Flags==4).Select(x=>x.Ms)];
            double[] gaps=[..chars.Zip(chars.Skip(1),(a,b)=>Stopwatch.GetElapsedTime(a,b).TotalMilliseconds)];
            Check(chars.Length==typed.Length&&gaps.Min()>20&&gaps.Select(x=>Math.Round(x)).Distinct().Count()>10,
                $"real typing is varied between characters ({chars.Length} keys, {gaps.Min():F0}-{gaps.Max():F0} ms, {gaps.Average():F0} mean)");
            long[] releases=[..events.Where(x=>x.Character!=0&&x.Flags==6).Select(x=>x.Ms)];
            double[] holds=[..chars.Zip(releases,(a,b)=>Stopwatch.GetElapsedTime(a,b).TotalMilliseconds)];
            Check(releases.Length==chars.Length&&holds.Min()>=15&&chars.Skip(1).Zip(releases,(next,up)=>next>=up).All(x=>x),
                $"typed keys are held and released in order ({holds.Min():F0}-{holds.Max():F0} ms)");
            Progress("symbols and lines");
            field.Clear();events.Clear();
            string mixed="Olá 😀!\nLine 2";
            await desktop.Keyboard(context,new VisualAction("type",mixed),null);
            Check(field.Text.ReplaceLineEndings("\n")==mixed,"accents, emoji and new lines arrive intact");
            Progress("cancel");
            field.Clear();events.Clear();
            using(var cancel=new CancellationTokenSource()){
                var interrupted=new Desktop(cancel.Token,Pace.Humanized);
                var typing=interrupted.Keyboard(context,new VisualAction("type",filler),null);
                while(events.Count<8&&!typing.IsCompleted)await Task.Delay(5);
                cancel.Cancel();
                bool cancelled=false;
                try{await typing;}catch(OperationCanceledException){cancelled=true;}
                int sent=events.Count;
                await Task.Delay(300);
                Check(cancelled&&events.Count==sent&&events.Count(x=>x.Flags==4)==events.Count(x=>x.Flags==6),"cancelling stops typing at once with no key left down");
            }
            field.Text=typed;field.Focus();
            await Task.Delay(100);
            Progress("shortcut");
            await desktop.Keyboard(context,new VisualAction("key","ctrl+a"),null);
            await Task.Delay(100);
            Check(field.SelectionLength==typed.Length,"a modifier shortcut is delivered and released");
            await desktop.Keyboard(context,new VisualAction("type","ok"),null);
            await Task.Delay(100);
            Check(field.Text=="ok","typing works after a shortcut");
            Console.WriteLine("Windows humanized input checks passed.");
        }
        finally{Desktop.ResetInputProbe();}
    }
    [STAThread]
    internal static int Main()
    {
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        using var trial=new InputTrial();
        var result=1;
        trial.Shown+=async(_,_)=>{
            try{await trial.Run();result=0;}
            catch(Exception e){Console.Error.WriteLine(e);}
            finally{trial.Close();}
        };
        Application.Run(trial);
        return result;
    }
}
