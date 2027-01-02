using System.ComponentModel;
using System.Runtime.InteropServices;
namespace DeskPilot;

// Typing by the operator never ends a run. While the task's window is in front their keys are
// held back, so they cannot end up in the page or between typed letters. In another window
// they clicked on, and in DeskPilot itself, keys work as usual. Esc and F8 always get through.
// Only which key goes down or up is looked at, to let its release through. Nothing is stored or sent.
internal sealed class SharedKeyboard:IDisposable
{
    [StructLayout(LayoutKind.Sequential)]
    struct Hook{internal uint Key,Scan,Flags,Time;internal nuint Extra;}
    delegate nint Callback(int code,nint message,nint data);
    [DllImport("user32.dll",SetLastError=true)] static extern nint SetWindowsHookEx(int kind,Callback callback,nint module,uint thread);
    [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(nint hook);
    [DllImport("user32.dll")] static extern nint CallNextHookEx(nint hook,int code,nint message,nint data);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode)] static extern nint GetModuleHandle(string? name);
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(nint window,out uint pid);
    [DllImport("user32.dll")] static extern void keybd_event(byte key,byte scan,uint flags,nuint extra);

    static SharedKeyboard? live;
    internal static SharedKeyboard? Live=>Volatile.Read(ref live);
    readonly object gate=new();
    readonly Action? escape;
    readonly Func<long> clock;
    readonly Func<nint,bool> front;
    readonly Func<bool> own;
    readonly Func<int,bool> pressed;
    readonly Action<int> lift;
    readonly HashSet<int> kept=[],passed=[];
    Callback? callback;
    nint hook,target;
    int clicks;
    long last=long.MinValue/2;

    internal SharedKeyboard(Action? escape=null,Func<long>? clock=null,Func<nint,bool>? front=null,Func<bool>? own=null,
        Func<int,bool>? pressed=null,Action<int>? lift=null){
        this.escape=escape;
        this.clock=clock??(()=>Environment.TickCount64);
        this.front=front??Desktop.InFront;
        this.own=own??(()=>{GetWindowThreadProcessId(Desktop.Front(),out uint pid);return pid==Environment.ProcessId;});
        this.pressed=pressed??(k=>GetAsyncKeyState(k)<0);
        this.lift=lift??(k=>keybd_event((byte)k,0,2u|(k is 0xa3 or 0xa5?1u:0),0));
        // A key already down when the run starts still gets its release.
        for(int k=8;k<255;k++)if(k is not (16 or 17 or 18)&&this.pressed(k))passed.Add(k);
    }
    // Call on a thread that keeps processing messages.
    internal void Listen(){
        callback=OnKey;
        hook=SetWindowsHookEx(13,callback,GetModuleHandle(null),0);
        if(hook==0)throw new Win32Exception(Marshal.GetLastWin32Error());
        Share();
    }
    internal void Share()=>Volatile.Write(ref live,this);
    public void Dispose(){
        Interlocked.CompareExchange(ref live,null,this);
        if(hook!=0)UnhookWindowsHookEx(hook);
        hook=0;
    }
    nint OnKey(int code,nint message,nint data){
        if(code>=0){
            var e=Marshal.PtrToStructure<Hook>(data);
            // Bit 4 marks events made by software, including DeskPilot's own.
            bool operatorInput=(e.Flags&0x10)==0||SharedMouse.Simulated!=0&&e.Extra==SharedMouse.Simulated;
            if(operatorInput&&Withhold((int)message is 0x100 or 0x104,(int)e.Key))return 1;
        }
        return CallNextHookEx(hook,code,message,data);
    }
    // Esc, F8, and the volume and media keys.
    internal static bool Always(int key)=>key is 0x1b or 0x77 or >=0xad and <=0xb7;
    // True keeps this event from reaching any window.
    internal bool Withhold(bool down,int key){
        if(Always(key)){
            // Never stop the run from inside the hook. Windows limits the time it may take.
            if(down&&key==0x1b&&escape!=null)ThreadPool.UnsafeQueueUserWorkItem(_=>escape(),null);
            return false;
        }
        lock(gate){
            if(!down){
                if(kept.Remove(key))return true;
                passed.Remove(key);last=clock();
                return false;
            }
            if(kept.Contains(key))return true;
            bool mine=Ours();
            // A repeat of a key pressed elsewhere. Its release will pass.
            if(passed.Contains(key)){if(!mine)last=clock();return mine;}
            if(mine){kept.Add(key);return true;}
            passed.Add(key);last=clock();
            return false;
        }
    }
    // The task's window, or one that came up without a click by the operator.
    bool Ours()=>target!=0&&!own()&&(front(target)||SharedMouse.Live is not {} mouse||mouse.Clicks==clicks);
    // Called before every input, while the task's window is in front.
    internal void Follow(nint window){
        lock(gate){
            target=window;
            if(SharedMouse.Live is not {} mouse||mouse.Settled(450))clicks=SharedMouse.Live?.Clicks??0;
        }
    }
    // Let somebody finish what they are typing in another window, within reason.
    internal async Task Quiet(int ms,CancellationToken stop,int longest=10000){
        long until=clock()+longest;
        while(clock()<until){
            stop.ThrowIfCancellationRequested();
            lock(gate)if(clock()-last>=ms)return;
            await Task.Delay(20,stop);
        }
    }
    // A key still held from another window would change what DeskPilot types.
    internal async Task Released(CancellationToken stop,int longest=2000){
        long until=clock()+longest;
        while(true){
            stop.ThrowIfCancellationRequested();
            int[] down;
            lock(gate)down=passed.Count==0?[]:[..passed.Where(pressed)];
            if(down.Length==0)return;
            if(clock()>=until){
                // Shift, Ctrl and Alt only. Releasing the Windows key would open Start.
                foreach(var k in down)if(k is >=0xa0 and <=0xa5)lift(k);
                return;
            }
            await Task.Delay(20,stop);
        }
    }
}
