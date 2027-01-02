using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Automation;
using System.Text.RegularExpressions;
namespace DeskPilot;

internal enum Pace { Quick, Balanced, Detailed, Humanized, Robot }

internal class InteractionChangedException(string message):InvalidOperationException(message);
internal sealed class OperatorIntervention(string message):InteractionChangedException(message);

internal sealed partial class Desktop(CancellationToken stop,Pace pace,HumanInput? hands=null,IInteractionDevice? device=null)
{
    readonly TaskPolicy policy=new(pace);
    readonly DeviceLink? link=device==null?null:pace is Pace.Humanized or Pace.Robot?new(device,stop):
        throw new ArgumentException("The lab device requires Human or Robot mode.");
    readonly NativeDelivery native=new(stop,batch=>SendInput((uint)batch.Length,batch,Marshal.SizeOf<Input>()));
    internal void ReleaseDevice(){
        if(link!=null)link.Abort();
        else native.Release();
    }
    readonly HumanInput? human=pace==Pace.Humanized?hands??new HumanInput():null;
    // The session paces its own waits with the same state.
    internal HumanInput? Human=>human;
    internal static int Travel(Pace mode, Point origin, Point destination)
    {
        double distance=Math.Sqrt(Math.Pow(origin.X-destination.X,2)+Math.Pow(origin.Y-destination.Y,2));
        if(distance==0)return 0;
        return mode switch {
            Pace.Robot=>0,
            Pace.Quick=>(int)Math.Clamp(80+distance*.12,95,215),
            Pace.Detailed=>(int)Math.Clamp(360+distance*.60,430,900),
            _=>(int)Math.Clamp(84+distance*.15,110,280)
        };
    }
    [StructLayout(LayoutKind.Explicit,Size=40)]
    internal struct Input {
        [FieldOffset(0)] public uint Kind;
        [FieldOffset(8)] public int X;
        [FieldOffset(12)] public int Y;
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
    internal static nint Front()=>GetForegroundWindow() is var h&&h!=0&&GetAncestor(h,2) is var top&&top!=0?top:h;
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
    internal ClickReceipt? ClickEvidence{get;set;}
    public int Clicks {get;private set;}
    public int Characters {get;private set;}

    // own lists keys this program is holding down itself, during a chord.
    void Guard(nint target,bool dragging=false,ushort[]? own=null)
    {
        stop.ThrowIfCancellationRequested();
        bool Down(int key)=>GetAsyncKeyState(key)<0&&own?.Contains((ushort)key)!=true;
        if(Down(0x1b)) throw new OperationCanceledException();
        if(!InFront(target))throw new InteractionChangedException("Stopped because focus changed.");
        SharedKeyboard.Live?.Follow(target);
        // Between steps the operator may be clicking elsewhere with the shared mouse.
        bool buttons=SharedMouse.Live is not {} shared||shared.Holding;
        // Held since before this window came to the front. Look again instead of giving up.
        if(SharedKeyboard.Live!=null&&(Down(16)||Down(17)||Down(18)||Down(91)||Down(92)))
            throw new InteractionChangedException("Stopped because a modifier key is held.");
        if(buttons&&((GetAsyncKeyState(1)<0)!=dragging || GetAsyncKeyState(2)<0) ||
           Down(16) || Down(17) || Down(18) || Down(91) || Down(92))
            throw new OperatorIntervention("Stopped because a mouse or modifier key is held.");
        if(human!=null)SharedMouse.Live?.Renew();
    }
    void SendUnit(char c)=>Send(new Input{Kind=1,Character=c,KeyFlags=4},new Input{Kind=1,Character=c,KeyFlags=6});
    void Send(params Input[] events)
    {
        try{
            if(link!=null)link.Send(SharedMouse.At,events);
            else native.Send(events);
        }catch(OperationCanceledException)when(link==null&&stop.IsCancellationRequested){throw;}
        catch{
            attempt?.Sent(events,uncertain:true);
            throw;
        }
        attempt?.Sent(events);
        entryTiming?.Sent(events,InteractionTiming.Now);
        if(formTiming!=null)formTiming.Delivered(events,InteractionTiming.Now);
        if(InputProbe!=null)foreach(var input in events)InputProbe(new(input.Kind,input.MouseFlags,input.Wheel,input.Key,input.Character,input.KeyFlags,SharedMouse.At));
    }
    // Null in normal use. The Windows input test observes dispatched events,
    // timestamps and cursor positions without adding a global keyboard/mouse hook.
    // Code is a UTF-16 unit when Flags has 4 (Unicode), otherwise a scan code.
    internal readonly record struct Sent(uint Kind,uint Mouse,int Wheel,ushort Key,ushort Code,uint Flags,Point Position);
    internal static event Action<Sent>? InputProbe;
    internal static void ResetInputProbe()=>InputProbe=null;
    internal static bool OnDisplay(Rectangle[] screens,Point point)=>screens.Any(bounds=>bounds.Contains(point));
    internal static int AbsoluteCoordinate(int value,int origin,int size){
        if(size<=0||size>65536||value<origin||(long)value-origin>=size)
            throw new Reobserve("Pointer destination cannot be represented exactly.");
        return (int)((((long)value-origin)*65536+32768)/size);
    }
    internal static bool Halfway(Point origin,Point current,Point target){
        double x=(double)target.X-origin.X,y=(double)target.Y-origin.Y;
        return ((current.X-(double)origin.X)*x+(current.Y-(double)origin.Y)*y)*2>=x*x+y*y;
    }
    // Scope timer precision to a burst. Dispose on cancellation and faults too.
    // No process-wide persistent timer or polling loop.
    sealed class InputTimer:IDisposable
    {
        [DllImport("winmm.dll")] static extern uint timeBeginPeriod(uint period);
        [DllImport("winmm.dll")] static extern uint timeEndPeriod(uint period);
        readonly bool started=timeBeginPeriod(1)==0;
        public void Dispose(){if(started)timeEndPeriod(1);}
    }
    internal IDisposable? TypingTimer(int length)=>length>=2&&
        human?.Behavior is {Careful:false,Intent:AttentionTask.Transcribe or AttentionTask.Compose}
        ?new InputTimer():null;

    // Two rounded waits (hold + release) can lock short search phrases
    // to the Windows timer tick. Keep the request scoped to this entry.
    internal IDisposable? TypingTimer(string value,bool exactField)=>
        human?.QueryPhrase(value,exactField)==true?new InputTimer():TypingTimer(value.Length);

    async Task Move(nint window,Point target,bool dragging=false,bool wheel=false,CancellationToken cancel=default,Rectangle? room=null,Func<Task>? feedback=null,Action<Point>? progress=null,Action? beforeStep=null)
    {
        var token=stop;
        token.ThrowIfCancellationRequested();
        var origin=SharedMouse.At;
        var expected=origin;
        var screens=Screen.AllScreens.Select(s=>s.Bounds).ToArray();
        if(!OnDisplay(screens,target))throw new Reobserve("Target is off screen.");
        Metrics.Motion(origin!=target);
        HumanInput.Path? curved=null;
        if(human!=null)human.Area=screens.Where(b=>b.Contains(target)).Select(b=>(Rectangle?)b).FirstOrDefault();
        if(human!=null)curved=human.Pointer(origin,target,dragging,room);
        int duration=curved!=null?(int)curved.Milliseconds:Travel(pace,origin,target)*(dragging?2:1);
        if(wheel&&pace!=Pace.Detailed&&human==null)duration=Math.Min(duration,pace==Pace.Quick?65:95);
        using var precision=curved is {Brisk:true}&&origin!=target&&link==null?new InputTimer():null;
        var clock=Stopwatch.StartNew();
        bool sampled=false;
        // Keep the in-flight identity check on shorter, brisk approaches too.
        bool inspect=duration>=340||human?.Behavior!=null&&duration>=205;
        while(expected!=target||curved is {Done:false}){
            cancel.ThrowIfCancellationRequested();
            token.ThrowIfCancellationRequested();
            Guard(window,dragging);
            CheckPointer(expected);
            double fraction=pace==Pace.Robot?1:Math.Min(1,clock.Elapsed.TotalMilliseconds/Math.Max(1,duration));
            // Poll a long approach once in flight. A changed control requires a new
            // observation and plan. Never chase a moving target across the screen.
            if(!sampled&&inspect&&feedback!=null&&Halfway(origin,SharedMouse.At,target)){
                sampled=true;
                await feedback();
                cancel.ThrowIfCancellationRequested();
                Guard(window,dragging);CheckPointer(expected);
            }
            var step=curved?.Next(clock.Elapsed.TotalMilliseconds)??new Point((int)Math.Round(origin.X+(target.X-origin.X)*fraction),(int)Math.Round(origin.Y+(target.Y-origin.Y)*fraction));
            // The virtual desktop may have gaps between offset monitors.
            // Windows clamps such positions to a real edge. Never request them.
            if(curved!=null&&step==expected){await Task.Delay(1,token);continue;}
            if(!OnDisplay(screens,step)){
                if(dragging)throw new InteractionChangedException("Drag would leave the display.");
                await Task.Delay(12,token);
                continue;
            }
            beforeStep?.Invoke();
            expected=step;
            if(link!=null)link.Move(SharedMouse.At,expected);
            else if(pace==Pace.Robot){
                // Queue a native, non-coalescing motion event before button
                // events. SetCursorPos alone can skip intermediate drag events.
                var area=SystemInformation.VirtualScreen;
                Send(new Input{MouseFlags=0x8000|0x4000|0x2000|1,
                    X=AbsoluteCoordinate(expected.X,area.Left,area.Width),
                    Y=AbsoluteCoordinate(expected.Y,area.Top,area.Height)});
            }else{
                token.ThrowIfCancellationRequested();
                Cursor.Position=expected;
            }
            Placed=expected;
            progress?.Invoke(expected);
            if(pace!=Pace.Robot)await Task.Delay(human?.MotionTick(curved?.Progress??fraction)??12,token);
            // A display refresh may report a stale position briefly. Never click until it settles.
            if (SharedMouse.At!=expected) {
                for(int i=0;i<8&&SharedMouse.At!=expected;i++){
                    await Task.Delay(15,token);Guard(window,dragging);
                }
                Guard(window,dragging);
                CheckPointer(expected);
            }
        }
        Guard(window,dragging);
        if(SharedMouse.At!=target || !Hits(window,target))
            throw new Reobserve("The control is no longer visible. Nothing clicked.");
    }
    void CheckPointer(Point expected) {
        var current=SharedMouse.At;
        link?.Verify(current);
        int distance=Math.Max(Math.Abs(current.X-expected.X),Math.Abs(current.Y-expected.Y));
        if(distance>2)throw new OperatorIntervention("Pointer moved outside the planned path.");
    }
    // Every pause before a press is followed by the full set of target checks.
    async Task Press(WindowContext ctx,Point p,uint down,uint up,bool twice=false,bool second=false,Func<Task>? confirm=null,long? arrived=null)
    {
        if(human!=null&&!second){
            var pause=InputPacing.ClickPause(human,arrived,Environment.TickCount64);
            Metrics.Milliseconds("click-overlap",pause.Overlap);
            Metrics.Milliseconds("click-wait",pause.Wait);
            await Task.Delay(pause.Wait,stop);
        }
        if(human!=null)stop.ThrowIfCancellationRequested();
        if(policy.Enabled){
            if(confirm!=null)await confirm();
            Check(ctx,p);
        }
        await DeliverPress(ClickEvidence,down,up,Send,human,twice,stop);
    }
    // Both delivery backends acknowledge an entire batch or throw. Release
    // during cancellation is cleanup, not proof that a click completed.
    internal static async Task DeliverPress(ClickReceipt? receipt,uint down,uint up,Action<Input[]> send,
        HumanInput? timing,bool twice,CancellationToken stop){
        stop.ThrowIfCancellationRequested();
        if(down!=2)receipt=null;
        receipt?.Begin();
        if(timing==null){
            try{send([new(){MouseFlags=down},new(){MouseFlags=up}]);}
            catch{send([new(){MouseFlags=up}]);throw;}
        }else{
            send([new(){MouseFlags=down}]);
            try{await Task.Delay(twice?timing.DoubleClickHold():timing.ButtonHold(),stop);}
            finally{send([new(){MouseFlags=up}]);}
        }
        receipt?.Complete();
    }
    void Check(WindowContext ctx,Point p)
    {
        Guard(ctx.Window);CheckPointer(p);
        if(!ctx.Alive||!Hits(ctx.Window,p))throw new Reobserve("Destination changed.");
    }
    async Task Click(WindowContext ctx,Point p,bool twice=false,bool second=false,Func<Task>? confirm=null,long? arrived=null)
    {
        await Press(ctx,p,2,4,twice,second,confirm,arrived);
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
    bool Raise(nint h){
        stop.ThrowIfCancellationRequested();
        if(SetForegroundWindow(h)&&InFront(h))return true;
        stop.ThrowIfCancellationRequested();
        SendInput(1,[new Input()],Marshal.SizeOf<Input>());
        stop.ThrowIfCancellationRequested();
        return SetForegroundWindow(h);
    }
    internal static bool SubmitHeld()=>GetAsyncKeyState(13)<0||GetAsyncKeyState(119)<0||GetAsyncKeyState(32)<0||GetAsyncKeyState(1)<0;
    internal static bool ButtonHeld()=>GetAsyncKeyState(1)<0||GetAsyncKeyState(2)<0;
    internal static bool EscapeHeld()=>GetAsyncKeyState(27)<0;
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
    // Focus can pass to an owned dialog after an action. Observe it,
    // but never raise a background window to take control away from a person.
    internal static async Task<WindowContext> AwaitTaskOwner(Func<WindowContext?> foreground,
        Func<Task> wait,CancellationToken token){
        for(int attempt=0;attempt<10;attempt++){
            token.ThrowIfCancellationRequested();
            var candidate=foreground();
            token.ThrowIfCancellationRequested();
            if(candidate!=null)return candidate;
            if(attempt<9)await wait();
        }
        throw new OperatorIntervention("The task window lost focus. Inspect partial work before resuming.");
    }
    // Set by the session. Brings the task back to the front after the operator clicked elsewhere.
    internal Func<WindowContext,Task<bool>>? Return{get;set;}
    Task<bool> Back(WindowContext ctx)=>SharedMouse.Live==null||Return==null?Task.FromResult(false):Return(ctx);
    // True when it was the operator's click that took the window away.
    internal bool Interrupted(WindowContext ctx)=>SharedMouse.Live is {} mouse&&!InFront(ctx.Window)&&mouse.Clicks!=seenClicks;
    int seenClicks=SharedMouse.Live?.Clicks??0;
    // The operator clicked another window while DeskPilot was working. Wait until that click
    // is over, then return to the task. A window opened by the task itself is left in front.
    internal async Task<bool> Reclaim(WindowContext? ctx,HashSet<nint> known){
        if(SharedMouse.Live is not {} mouse||ctx==null)return false;
        int counted=mouse.Clicks;
        // A click still on its way to another window is not over yet. Keep it in mind.
        if(InFront(ctx.Window)){
            if(mouse.Settled(450))seenClicks=counted;
            if(SharedKeyboard.Live is {} held){held.Follow(ctx.Window);await held.Released(stop);}
            return false;
        }
        if(Background.Active)await Background.TrayClosed(stop);
        GetWindowThreadProcessId(Front(),out uint owner);
        if(owner==Environment.ProcessId)throw new OperatorIntervention("DeskPilot was opened.");
        // A window of the task closed, and the one behind it belongs to the operator. Go back to
        // the task's earlier window. The caller then follows it as usual.
        if(!ctx.Alive&&Successor(ctx,known,false)==null&&Earlier?.Invoke(ctx) is {} earlier){
            await Free();
            counted=mouse.Clicks;
            await RaiseFully(earlier.Window);
            seenClicks=counted;
            return false;
        }
        if(mouse.Clicks==seenClicks)return false;
        // Another program opened with that click belongs to the operator, not to the task.
        bool opened=Front() is var front&&!known.Contains(MainOf(front))&&Successor(ctx,known,false)!=null;
        if(opened)return false;
        await Free();
        // The title may have changed meanwhile, as after sending a form. It is still the same window.
        if(!ctx.Alive)return false;
        counted=mouse.Clicks;
        // The click may have come just after the task opened a window of its own. Return to
        // that one. The caller then follows it like any window the task has opened.
        if(OpenedBy(ctx,known) is var child&&child!=0){
            await RaiseFully(child);
            seenClicks=counted;
            return false;
        }
        await RaiseFully(ctx.Window);
        seenClicks=counted;
        Metrics.Milliseconds("window-returned",1);
        return InFront(ctx.Window);
        // The operator has finished clicking, and typing in another window.
        async Task Free(){
            await mouse.Quiet(450,stop);
            if(SharedKeyboard.Live is not {} keys)return;
            await keys.Quiet(900,stop);
            await keys.Released(stop);
            await mouse.Quiet(450,stop);
        }
        // Windows can refuse while the operator is moving the mouse. Ask again.
        async Task RaiseFully(nint window){
            for(int again=0;again<4&&!InFront(window);again++){
                Raise(window);
                for(int i=0;i<6&&!InFront(window);i++)await Task.Delay(25,stop);
            }
        }
    }
    // Set by the session. The last window the task used before this one, in the same program.
    internal Func<WindowContext,WindowContext?>? Earlier{get;set;}
    [DllImport("user32.dll",EntryPoint="GetWindowLongW")] static extern int WindowStyle(nint hwnd,int index);
    // The topmost new window of the same program in front of the task's window. 0 if there is none.
    internal static nint OpenedBy(WindowContext ctx,HashSet<nint> known){
        nint found=0;
        EnumWindows((h,_)=>{
            if(h==ctx.Window)return false; // Top to bottom. Everything further down is behind it.
            if(known.Contains(h)||!IsWindowVisible(h)||IsIconic(h)||(WindowStyle(h,-16)&0xC00000)!=0xC00000||
               GetWindowThreadProcessId(h,out uint pid)==0||pid!=ctx.Pid&&GetWindow(h,4)!=ctx.Window||IdentifyContext(h)==null)return true;
            found=h;
            return false;
        },0);
        return found;
    }
    internal Task<WindowContext> Regain(WindowContext from,HashSet<nint> known,bool ours,Point pointer)=>
        AwaitTaskOwner(()=>{
            RequireStill(pointer,SharedMouse.At);
            if(InFront(from.Window)&&IdentifyContext(from.Window) is {} same&&SameOwner(from,same))return same;
            return Successor(from,known,ours);
        },()=>Task.Delay(80,stop),stop);

    // Last position this controller sent the pointer to. A step abandoned after
    // travel leaves the pointer there without any operator involvement.
    internal Point? Placed{get;private set;}
    // Only the controller's own exact position can replace the tracked one.
    // Any other position still counts as an operator movement.
    internal static Point AfterAbandoned(Point tracked,Point? placed,Point actual)=>placed==actual?actual:tracked;
    internal static void RequireStill(Point expected,Point actual){
        if(actual!=expected)throw new OperatorIntervention("Pointer moved during observation. Check partial work.");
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
    internal static nint Foreground()=>MainOf(Front());
    async Task Chord(nint h,ushort[] keys,nint focus=0,string? editId=null,Action? beforeCommand=null,Func<Task>? verifyTarget=null){
        if(!InFront(h))throw new InteractionChangedException("Keyboard target changed.");
        // Applications read the physical key from the scan code. Other speeds keep their original events.
        var layout=human==null?0:KeyLayout.Of(h);
        var down=keys.Select(k=>new Input{Kind=1,Key=k,Character=human==null?(ushort)0:KeyLayout.ScanOf(k,layout),KeyFlags=k is >=33 and <=40 or 45 or 46?1u:0u}).ToArray();
        var up=down.Reverse().Select(k=>{k.KeyFlags|=2;return k;}).ToArray();
        if(human==null){
            if(pace==Pace.Robot){
                var initial=SharedMouse.At;
                if(!string.IsNullOrEmpty(editId)){
                    try{
                        var status=await Task.Run(()=>ProbeEntry(editId,null,0,false),stop)
                            .WaitAsync(TimeSpan.FromMilliseconds(160),stop);
                        if(status==EntryStatus.Lost)throw new Reobserve("Editor changed before shortcut.");
                    }catch(TimeoutException){throw new Reobserve("Editor verification timed out.");}
                }
                if(verifyTarget!=null)await verifyTarget();
                Guard(h);CheckPointer(initial);
                if(focus!=0&&focus!=KeyFocus(h))throw new Reobserve("Focus changed before shortcut.");
            }
            beforeCommand?.Invoke();
            try{Send([..down,..up]);}catch{Send(up);throw;}
            if(pace==Pace.Robot)await Task.Yield();
            return;
        }
        var pointer=SharedMouse.At;
        int held=0;
        try{
            for(int i=0;i<down.Length;i++){
                // A modifier can outlive its original focus. Check again before
                // the command key, including a web editor inside a shared HWND.
                if(i>0&&i==down.Length-1&&!string.IsNullOrEmpty(editId)){
                    EntryStatus status;
                    try{
                        status=await Task.Run(()=>ProbeEntry(editId,null,0,false),stop)
                            .WaitAsync(TimeSpan.FromMilliseconds(160),stop);
                    }catch(TimeoutException){status=EntryStatus.Lost;}
                    if(status==EntryStatus.Lost)throw new Reobserve("Editor changed during shortcut. Inspect the focused field.");
                }
                if(i==down.Length-1&&verifyTarget!=null)await verifyTarget();
                Guard(h,own:keys[..i]);
                if(SharedMouse.At!=pointer)throw new OperatorIntervention("Pointer moved during shortcut.");
                if(focus!=0&&focus!=KeyFocus(h)||KeyLayout.Of(h)!=layout)
                    throw new Reobserve("Focus or layout changed during shortcut.");
                if(keys.Take(i).Any(k=>GetAsyncKeyState(k)>=0))
                    throw new OperatorIntervention("Modifier released before shortcut completion.");
                if(i==down.Length-1)beforeCommand?.Invoke();
                held++;
                Send(down[i]);
                await Task.Delay(i+1==down.Length?human.KeyHold():human.ModifierLead(),stop);
            }
            while(held>0){
                Send(up[up.Length-held]);
                held--;
                if(held>0)await Task.Delay(human.ModifierLag(),stop);
            }
        }finally{
            if(held>0)Send(up[^held..]);
        }
    }
    static Input KeyEvent(ushort key,ushort scan,bool extended,bool up=false)=>
        new(){Kind=1,Key=key,Character=scan,KeyFlags=(extended?1u:0)|(up?2u:0)};
    internal async Task TypeUnicode(char c,int hold){
        stop.ThrowIfCancellationRequested();
        try{
            Send(new Input{Kind=1,Character=c,KeyFlags=4});
            await Task.Delay(hold,stop);
        }finally{Send(new Input{Kind=1,Character=c,KeyFlags=6});}
    }
    // Single strokes and short uppercase runs share the same ownership and
    // release path. The lab can report modifier state without using OS input.
    Task Type(KeyStroke key,int hold,Action<ushort[]> ready)=>
        TypeSequence([(key,0,hold)],0,ready,_=>Task.CompletedTask,k=>GetAsyncKeyState(k)<0);

    internal async Task<(int Count,int Wait)> TypeMapped(string text,int index,KeyStroke first,
        int gap,int hold,nint layout,bool caps,bool exactField,Action<ushort[]> ready,
        Func<int,Task> confirm,Func<(nint Layout,bool Caps)> current,Func<ushort,bool> down){
        List<(KeyStroke Key,int Gap,int Hold)> keys=[(first,gap,hold)];
        // Only join plain uppercase letters. Never hold Shift over a space,
        // punctuation, a composed letter, a correction or an unknown editor.
        if(exactField&&!caps&&char.IsUpper(text[index])&&first is {Extended:false,Held:[KeyLayout.Shift]}&&
            human?.Behavior is {Careful:false,Rethink:false,Priority:not WorkPriority.Precise,
                Intent:AttentionTask.Transcribe or AttentionTask.Compose or AttentionTask.Locate}){
            for(int i=index+1;i<text.Length&&keys.Count<4&&gap<=180&&char.IsUpper(text[i]);i++){
                if(KeyLayout.Find(text[i],layout,caps) is not {Extended:false,Held:[KeyLayout.Shift]} next)break;
                gap=human.CharacterGap(text,i+1,false,next,null,true);
                hold=Math.Min(gap-12,human.KeyHold());
                keys.Add((next,gap,hold));
            }
        }
        void Check(ushort[] own){
            ready(own);
            if(current()!=(layout,caps))
                throw new Reobserve("Layout or Caps Lock changed. Inspect partial input.");
            if(own.Any(k=>!down(k)))throw new OperatorIntervention("Modifier lost during typing.");
        }
        await TypeSequence(keys,layout,Check,confirm,down);
        return (keys.Count,gap-hold);
    }

    async Task TypeSequence(List<(KeyStroke Key,int Gap,int Hold)> keys,nint layout,
        Action<ushort[]> ready,Func<int,Task> confirm,Func<ushort,bool> down){
        List<Input> held=[];
        List<ushort> own=[];
        void Press(ushort k,ushort scan,bool extended){
            held.Insert(0,KeyEvent(k,scan,extended,up:true));
            Send(KeyEvent(k,scan,extended));
        }
        try{
            foreach(var modifier in keys[0].Key.Held){
                ready([..own]);
                bool altGr=modifier==KeyLayout.AltGr;
                own.AddRange(altGr?[KeyLayout.Control,KeyLayout.Alt]:new[]{modifier});
                Press(modifier,KeyLayout.ScanOf(altGr?KeyLayout.Alt:modifier,layout),altGr);
                if(altGr&&!down(KeyLayout.Control))
                    Press(KeyLayout.LeftControl,KeyLayout.ScanOf(KeyLayout.Control,layout),false);
                await Task.Delay(human!.ModifierLead(),stop);
            }
            for(int i=0;i<keys.Count;i++){
                if(i>0)await confirm(i);
                ready([..own]);
                stop.ThrowIfCancellationRequested();
                var (key,gap,hold)=keys[i];
                try{
                    Send(KeyEvent(key.Key,key.Scan,key.Extended));
                    Characters++;
                    await Task.Delay(hold,stop);
                }finally{Send(KeyEvent(key.Key,key.Scan,key.Extended,up:true));}
                if(i+1<keys.Count)await Task.Delay(gap-hold,stop);
            }
            if(held.Count>0)await Task.Delay(human!.ModifierLag(),stop);
        }finally{if(held.Count>0)Send([..held]);}
    }
}
