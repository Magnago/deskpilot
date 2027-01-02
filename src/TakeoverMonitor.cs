using System.Runtime.InteropServices;
namespace DeskPilot;

// Only inspect the device header. Never read the payload, keystrokes or movement.
internal sealed class TakeoverMonitor(Action stop,bool dedicatedThread=false,bool mouse=true,bool keys=true):NativeWindow,IDisposable
{
    [StructLayout(LayoutKind.Sequential)]
    struct Device{internal ushort Page,Usage;internal uint Flags;internal nint Target;}
    [StructLayout(LayoutKind.Sequential)]
    struct Header{internal uint Type,Size;internal nint Device,Code;}
    [DllImport("user32.dll",SetLastError=true)] static extern bool RegisterRawInputDevices(Device[] inputs,uint count,uint size);
    [DllImport("user32.dll")] static extern uint GetRawInputData(nint input,uint command,out Header data,ref uint size,uint headerSize);
    bool registered;
    internal static bool Intervention(uint result,uint expected,nint device)=>result!=expected||device!=0;
    internal void Listen(){
        CreateHandle(new CreateParams{Parent=-3,Caption="DeskPilot takeover guard"});
        Device Watch(ushort usage)=>new(){Page=1,Usage=usage,Flags=0x100,Target=Handle};
        Device[] watched=[..mouse?[Watch(2)]:Array.Empty<Device>(),..keys?[Watch(6)]:Array.Empty<Device>()];
        if(!RegisterRawInputDevices(watched,(uint)watched.Length,(uint)Marshal.SizeOf<Device>()))
            throw new InvalidOperationException("Cannot monitor device takeover.");
        registered=true;
    }
    protected override void WndProc(ref Message m){
        if(m.Msg==0xff){
            uint size=(uint)Marshal.SizeOf<Header>();
            uint expected=size;
            uint result=GetRawInputData(m.LParam,0x10000005,out var header,ref size,expected);
            if(Intervention(result,expected,header.Device))stop();
        }
        base.WndProc(ref m);
        if(dedicatedThread&&m.Msg==0x10)Application.ExitThread();
    }
    public void Dispose(){
        Device Remove(ushort usage)=>new(){Page=1,Usage=usage,Flags=1};
        Device[] watched=[..mouse?[Remove(2)]:Array.Empty<Device>(),..keys?[Remove(6)]:Array.Empty<Device>()];
        if(registered)RegisterRawInputDevices(watched,(uint)watched.Length,(uint)Marshal.SizeOf<Device>());
        registered=false;
        if(Handle!=0)DestroyHandle();
    }
}
