using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Automation;
using System.Text.RegularExpressions;
namespace DeskPilot;

internal enum Pace { Quick, Balanced, Detailed, Humanized }

internal sealed class InteractionChangedException(string message):InvalidOperationException(message);

internal sealed class ControlLostException(string message):InvalidOperationException(message);

internal sealed partial class Desktop(CancellationToken stop,Pace pace)
{
    readonly HumanInput? human=pace==Pace.Humanized?new HumanInput():null;
    internal static int Travel(Pace mode, Point origin, Point destination)
    {
        double distance=Math.Sqrt(Math.Pow(origin.X-destination.X,2)+Math.Pow(origin.Y-destination.Y,2));
        if(distance==0)return 0;
        return mode switch {
            Pace.Quick=>(int)Math.Clamp(80+distance*.12,95,215),
            Pace.Detailed=>(int)Math.Clamp(360+distance*.60,430,900),
            _=>(int)Math.Clamp(84+distance*.15,110,280)
        };
    }
    [StructLayout(LayoutKind.Explicit,Size=40)]
    struct Input {
        [FieldOffset(0)] public uint Kind;
        [FieldOffset(8)] public ushort Key;
        [FieldOffset(10)] public ushort Character;
        [FieldOffset(12)] public uint KeyFlags;
        [FieldOffset(16)] public int Wheel;
        [FieldOffset(20)] public uint MouseFlags;
    }
    [DllImport("user32.dll")] static extern uint SendInput(uint n,Input[] keys,int size);
    [DllImport("user32.dll")] static extern nint GetForegroundWindow();
    internal static bool InFront(nint hwnd)=>Front() is var front&&(front==hwnd||hwnd!=0&&IsPopup(front,hwnd));
    // Packaged programs nest their own window in a frame. Always speak of the outermost one.
    static nint Front()=>GetForegroundWindow() is var h&&h!=0&&GetAncestor(h,2) is var top&&top!=0?top:h;
    [DllImport("user32.dll")] static extern nint WindowFromPoint(Point p);
    [DllImport("user32.dll")] static extern nint GetAncestor(nint hwnd,uint flags);
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetWindowText(nint hwnd,System.Text.StringBuilder text,int max);
    [DllImport("user32.dll")] static extern bool GetGUIThreadInfo(uint thread,ref GuiInfo info);
    [StructLayout(LayoutKind.Sequential)] struct GuiInfo {
        public int Size,Flags;
        public nint Active,Focus,Capture,Menu,Move,Caret;
        public Rectangle CaretBounds;
    }
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(nint window);
    [DllImport("user32.dll")] public static extern bool RegisterHotKey(nint window,int id,uint mods,uint key);
    [DllImport("user32.dll")] public static extern bool UnregisterHotKey(nint window,int id);
    public int Clicks {get;private set;}
    public int Characters {get;private set;}

    // own lists keys this program is holding down itself, during a chord.
    void Guard(nint target,bool dragging=false,ushort[]? own=null)
    {
        stop.ThrowIfCancellationRequested();
        bool Down(int key)=>GetAsyncKeyState(key)<0&&own?.Contains((ushort)key)!=true;
        if(Down(0x1b)) throw new OperationCanceledException();
        if(!InFront(target))throw new InteractionChangedException("Stopped because focus changed.");
        if((GetAsyncKeyState(1)<0)!=dragging || GetAsyncKeyState(2)<0 ||
           Down(16) || Down(17) || Down(18) || Down(91) || Down(92))
            throw new InteractionChangedException("Stopped because a mouse or modifier key is held.");
    }
    static void Send(params Input[] events)
    {
        if(SendInput((uint)events.Length,events,Marshal.SizeOf<Input>())!=events.Length)
            throw new InvalidOperationException("Windows blocked the input.");
        if(InputProbe!=null)foreach(var input in events)InputProbe(input.Kind,input.MouseFlags,input.Wheel,input.Character,input.KeyFlags,Cursor.Position);
    }
    // Null in normal use. The Windows input test observes dispatched events,
    // timestamps and cursor positions without adding a global keyboard/mouse hook.
    internal static event Action<uint,uint,int,ushort,uint,Point>? InputProbe;
    internal static void ResetInputProbe()=>InputProbe=null;
    internal static bool OnDisplay(Rectangle[] screens,Point point)=>screens.Any(bounds=>bounds.Contains(point));
    async Task Move(nint window,Point target,bool dragging=false,bool wheel=false,CancellationToken cancel=default)
    {
        var token=stop;
        token.ThrowIfCancellationRequested();
        var origin=Cursor.Position;
        var expected=origin;
        var screens=Screen.AllScreens.Select(s=>s.Bounds).ToArray();
        if(!OnDisplay(screens,target))throw new Reobserve("Target is off screen.");
        Metrics.Motion(origin!=target);
        HumanInput.Path? curved=null;
        if(human!=null)curved=human.Pointer(origin,target,dragging);
        int duration=curved!=null?(int)curved.Milliseconds:Travel(pace,origin,target)*(dragging?2:1);
        if(wheel&&pace!=Pace.Detailed&&human==null)duration=Math.Min(duration,pace==Pace.Quick?65:95);
        var clock=Stopwatch.StartNew();
        while(expected!=target){
            cancel.ThrowIfCancellationRequested();
            token.ThrowIfCancellationRequested();
            Guard(window,dragging);
            CheckPointer(expected);
            double fraction=Math.Min(1,clock.Elapsed.TotalMilliseconds/Math.Max(1,duration));
            var step=curved?.Next(clock.Elapsed.TotalMilliseconds)??new Point((int)Math.Round(origin.X+(target.X-origin.X)*fraction),(int)Math.Round(origin.Y+(target.Y-origin.Y)*fraction));
            // The virtual desktop may have gaps between offset monitors.
            // Windows clamps such positions to a real edge. Never request them.
            if(curved!=null&&step==expected){await Task.Delay(1,token);continue;}
            if(!OnDisplay(screens,step)){
                if(dragging)throw new InteractionChangedException("Drag would leave the display.");
                await Task.Delay(12,token);
                continue;
            }
            expected=step;
            Cursor.Position=expected;
            await Task.Delay(human?.MotionTick(fraction)??12,token);
            // A display refresh may report a stale position briefly. Never click until it settles.
            if (Cursor.Position!=expected) {
                for(int i=0;i<8&&Cursor.Position!=expected;i++){
                    await Task.Delay(15,token);Guard(window,dragging);
                }
                Guard(window,dragging);
                CheckPointer(expected);
            }
        }
        Guard(window,dragging);
        if(Cursor.Position!=target || !Hits(window,target))
            throw new Reobserve("The control is no longer visible. Nothing clicked.");
    }
    static void CheckPointer(Point expected) {
        var current=Cursor.Position;
        int distance=Math.Max(Math.Abs(current.X-expected.X),Math.Abs(current.Y-expected.Y));
        if(distance>2) throw new InteractionChangedException($"The pointer moved {distance} px outside the planned path ({expected.X},{expected.Y} to {current.X},{current.Y}).");
    }
    // Every pause before a press is followed by the full set of target checks.
    async Task Press(WindowContext ctx,Point p,uint down,uint up,bool twice=false,bool second=false)
    {
        if(human==null){Send(new Input{MouseFlags=down},new Input{MouseFlags=up});return;}
        if(!second)await Task.Delay(human.BeforeClick(),stop);
        Check(ctx,p);
        Send(new Input{MouseFlags=down});
        try{await Task.Delay(twice?human.DoubleClickHold():human.ButtonHold(),stop);}
        finally{Send(new Input{MouseFlags=up});}
    }
    void Check(WindowContext ctx,Point p)
    {
        Guard(ctx.Window);CheckPointer(p);
        if(!ctx.Alive||!Hits(ctx.Window,p))throw new Reobserve("Destination changed.");
    }
    async Task Click(WindowContext ctx,Point p,bool twice=false,bool second=false)
    {
        await Press(ctx,p,2,4,twice,second);
        Clicks++;
        Metrics.Clicked();
    }
    [StructLayout(LayoutKind.Sequential)] struct LastInput{public uint Size,Time;}
    [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LastInput info);
    [DllImport("user32.dll")] static extern nint GetWindow(nint hwnd,uint kind);
    static int QuietFor(){
        var info=new LastInput{Size=(uint)Marshal.SizeOf<LastInput>()};
        return GetLastInputInfo(ref info)?(int)Math.Min(int.MaxValue,unchecked((uint)Environment.TickCount-info.Time)):int.MaxValue;
    }
    // Windows lets the process that sent the latest input change the front window.
    // An empty mouse event moves nothing and clicks nothing.
    static bool Raise(nint h){
        if(SetForegroundWindow(h)&&InFront(h))return true;
        SendInput(1,[new Input()],Marshal.SizeOf<Input>());
        return SetForegroundWindow(h);
    }
    static bool Held()=>new[]{1,2,16,17,18,91,92}.Any(k=>GetAsyncKeyState(k)<0);
    // Never compete with the user. Send nothing until their input has paused.
    internal async Task Idle(int quiet){
        while(QuietFor()<quiet||Held()){
            stop.ThrowIfCancellationRequested();
            await Task.Delay(40,stop);
        }
    }
    internal static HashSet<nint> OpenWindows(){
        var found=new HashSet<nint>();
        EnumWindows((h,_)=>{if(IsWindowVisible(h))found.Add(h);return true;},0);
        return found;
    }
    // Follow dialogs and windows opened by the task. Another application that
    // was already open is only followed if the model chose to switch to it.
    internal static bool Follows(WindowContext next,WindowContext from,nint ownerWindow,bool isNew,bool ours)=>
        next.Pid==from.Pid||next.App!=null&&next.App==from.App||ownerWindow==from.Window||isNew&&ours;
    internal static WindowContext? Successor(WindowContext from,HashSet<nint> known,bool ours)=>
        IdentifyContext(MainOf(Front())) is {} next&&
        Follows(next,from,GetWindow(next.Window,4),!known.Contains(next.Window),ours)?next:null;
    internal async Task<WindowContext> Regain(WindowContext from,HashSet<nint> known,bool ours,Action<string> log){
        await Idle(ours?250:900);
        var clock=Stopwatch.StartNew();
        bool told=false;
        while(clock.Elapsed<TimeSpan.FromSeconds(60)){
            stop.ThrowIfCancellationRequested();
            if(InFront(from.Window)&&IdentifyContext(from.Window) is {} same&&SameOwner(from,same))return same;
            if(Successor(from,known,ours) is {} next)return next;
            // Give a user who changed applications a moment before returning.
            if(from.Alive&&QuietFor()>=(ours?1500:3000)){
                Raise(from.Window);
                await Task.Delay(150,stop);
                if(InFront(from.Window))continue;
            }
            if(!told&&clock.ElapsedMilliseconds>1500){told=true;log("Waiting to return to the task window. Click it to continue now.");}
            await Task.Delay(120,stop);
        }
        throw new ControlLostException("I could not get back to the task window. Bring it to the front and ask me to continue.");
    }
    delegate bool WindowVisitor(nint hwnd,nint data);
    [DllImport("user32.dll")] static extern bool EnumWindows(WindowVisitor callback,nint data);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(nint hwnd);
    [DllImport("user32.dll")] static extern bool IsIconic(nint hwnd);
    static nint KeyFocus(nint window){
        var info=new GuiInfo{Size=Marshal.SizeOf<GuiInfo>()};
        if(!GetGUIThreadInfo(0,ref info)||info.Active!=window&&GetAncestor(info.Active,2)!=window&&!IsPopup(info.Active,window)||info.Focus==0||
           GetAncestor(info.Focus,2) is var root&&root!=window&&!IsPopup(root,window)||
           info.Menu!=0||info.Capture!=0||info.Move!=0)
            throw new Reobserve("Keyboard focus is uncertain. Click the intended field first.");
        return info.Focus;
    }

    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(nint wnd,out uint pid);
    [DllImport("user32.dll")] static extern uint GetClipboardSequenceNumber();
    internal static nint Foreground()=>MainOf(Front());
    async Task Chord(nint h,ushort[] keys){
        if(!InFront(h))throw new InteractionChangedException("Keyboard target changed.");
        var down=keys.Select(k=>new Input{Kind=1,Key=k,KeyFlags=k is >=33 and <=40 or 45 or 46?1u:0u}).ToArray();
        var up=down.Reverse().Select(k=>{k.KeyFlags|=2;return k;}).ToArray();
        if(human==null){try{Send([..down,..up]);}catch{Send(up);throw;}return;}
        try{
            for(int i=0;i<down.Length;i++){Guard(h,own:keys[..i]);Send(down[i]);await Task.Delay(human.KeyHold(),stop);}
            foreach(var key in up){Send(key);await Task.Delay(human.Between(18,65),stop);}
        }catch{Send(up);throw;}
    }
}
