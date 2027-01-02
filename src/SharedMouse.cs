using System.ComponentModel;
using System.Runtime.InteropServices;

namespace DeskPilot;

// DeskPilot and the operator use one mouse. The operator keeps it between steps. During a
// click, scroll or drag their movement waits for a moment, so that it lands exactly.
// Only positions and button changes are looked at. Nothing is stored or sent.
internal sealed class SharedMouse:IDisposable
{
    [StructLayout(LayoutKind.Sequential)]
    struct Hook{internal Point At;internal uint Data,Flags,Time;internal nuint Extra;}
    delegate nint Callback(int code,nint message,nint data);
    [DllImport("user32.dll",SetLastError=true)] static extern nint SetWindowsHookEx(int kind,Callback callback,nint module,uint thread);
    [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(nint hook);
    [DllImport("user32.dll")] static extern nint CallNextHookEx(nint hook,int code,nint message,nint data);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode)] static extern nint GetModuleHandle(string? name);

    // A hold always ends by itself. A fault can never lock the mouse.
    internal const int Longest=6000;
    // Null in normal use. Tests mark their own events as the operator's with it.
    internal static nuint Simulated;
    static SharedMouse? live;
    internal static SharedMouse? Live=>Volatile.Read(ref live);
    // Clicks that always get through, such as those on the hidden icons in Background mode.
    internal Func<Point,bool>? Passes;
    // Where DeskPilot left the pointer. While it holds the mouse this is the real position.
    internal static Point At=>Live is {} shared?shared.Position:Cursor.Position;

    readonly object gate=new();
    readonly Func<long> clock;
    readonly Func<Point> cursor;
    readonly Action<Point> place;
    readonly Func<bool> pressedNow;
    Callback? callback;
    nint hook;
    Point home,rest;
    Rectangle button;
    Action? pressed;
    int holds,stills,down,swallowed,clicks;
    bool passing;
    long since,used=long.MinValue/2,clicked=long.MinValue/2;

    internal SharedMouse(Action? pressed=null,Func<long>? clock=null,Func<Point>? cursor=null,Action<Point>? place=null,Func<bool>? pressedNow=null){
        this.pressed=pressed;
        this.clock=clock??(()=>Environment.TickCount64);
        this.cursor=cursor??(()=>Cursor.Position);
        this.place=place??(p=>Cursor.Position=p);
        this.pressedNow=pressedNow??Desktop.ButtonHeld;
        home=this.cursor();
    }
    // Call on a thread that keeps processing messages.
    internal void Listen(){
        callback=OnMouse;
        hook=SetWindowsHookEx(14,callback,GetModuleHandle(null),0);
        if(hook==0)throw new Win32Exception(Marshal.GetLastWin32Error());
        Share();
    }
    internal void Share()=>Volatile.Write(ref live,this);
    public void Dispose(){
        Interlocked.CompareExchange(ref live,null,this);
        if(hook!=0)UnhookWindowsHookEx(hook);
        hook=0;
    }
    nint OnMouse(int code,nint message,nint data){
        if(code>=0){
            var e=Marshal.PtrToStructure<Hook>(data);
            // Bit 0 marks events made by software, including DeskPilot's own.
            bool operatorInput=(e.Flags&1)==0||Simulated!=0&&e.Extra==Simulated;
            if(operatorInput&&Withhold((int)message,e.At))return 1;
        }
        return CallNextHookEx(hook,code,message,data);
    }
    // True keeps this event from reaching any window.
    internal bool Withhold(int message,Point at){
        Action? notify=null;
        bool keep;
        lock(gate){
            long now=clock();
            used=now;
            bool held=holds>0&&now-since<Longest;
            int press=message switch{0x201=>1,0x204=>2,0x207=>4,0x20b=>8,_=>0};
            int release=message switch{0x202=>1,0x205=>2,0x208=>4,0x20c=>8,_=>0};
            if(press!=0){
                // While a step borrows the pointer, the operator is still aiming from where it was.
                bool own=button.Contains(held&&stills>0?rest:at);
                if(own)notify=pressed;
                keep=own||held&&Passes?.Invoke(at)!=true;
                if(keep)swallowed|=press;
                else{down|=press;clicked=now;clicks++;passing|=held;}
            }else if(release!=0){
                // A press that went through always gets its release.
                keep=(swallowed&release)!=0;
                swallowed&=~release;
                if(!keep){down&=~release;clicked=now;passing&=down!=0;}
            }else keep=held&&(message!=0x200||stills>0);
        }
        notify?.Invoke();
        return keep;
    }
    internal Point Position{get{lock(gate)return stills>0?cursor():home;}}
    // Buttons matter to a step only while the mouse is held for it.
    internal bool Holding{get{lock(gate)return holds>0&&!passing;}}
    // A step at a human pace can take longer than a hold lasts. Every check it passes starts
    // the time again. A hold that has already ended stays ended.
    internal void Renew(){lock(gate)if(holds>0&&clock()-since<Longest)since=clock();}
    // Moves a resting pointer a little, unless somebody has used the mouse.
    internal bool Drift(Point to){
        lock(gate){
            if(holds>0||clock()-used<1500||cursor()!=home)return false;
            place(to);home=to;
            return true;
        }
    }
    internal int Clicks{get{lock(gate)return clicks;}}
    // The status badge lets clicks through to the page. Only the operator's own click on it counts.
    internal void Button(Rectangle bounds){lock(gate)button=bounds;}

    // Windows changes the front window a little after the click that asked for it.
    internal bool Settled(int ms){lock(gate)return down==0&&clock()-clicked>=ms;}
    // Wait until the operator is between clicks, never until the mouse stops moving.
    internal async Task Quiet(int ms,CancellationToken stop){
        while(true){
            stop.ThrowIfCancellationRequested();
            if(Settled(ms))return;
            await Task.Delay(20,stop);
        }
    }
    internal sealed class Hold:IDisposable
    {
        SharedMouse? owner;
        Point origin;
        bool move,give;
        // move keeps the pointer in place too. Otherwise only clicks and the wheel wait.
        internal async Task Take(CancellationToken stop,bool move=true,bool giveBack=true){
            if(owner!=null||Live is not {} shared)return;
            while(true){
                stop.ThrowIfCancellationRequested();
                lock(shared.gate)if(shared.down==0){
                    origin=shared.cursor();
                    if(shared.holds++==0)shared.since=shared.clock();
                    if(move&&shared.stills++==0)shared.rest=origin;
                    owner=shared;this.move=move;give=giveBack;
                    break;
                }
                await Task.Delay(10,stop);
            }
            // Windows reports a release slightly after it passes through.
            for(int i=0;i<20&&shared.pressedNow();i++)await Task.Delay(5,stop);
        }
        public void Dispose()=>Release();
        internal void Release(){
            if(owner is not {} shared)return;
            owner=null;
            lock(shared.gate){
                if(move)shared.home=shared.cursor();
                shared.holds--;
                if(move)shared.stills--;
                // Return the pointer only to somebody who is using it.
                if(move&&give&&shared.stills==0&&shared.clock()-shared.used<700&&origin!=shared.home)shared.place(origin);
            }
        }
    }
}
