using System.Runtime.InteropServices;

// Lab only. Receive device presence notifications on a dedicated message
// window so the trial can yield during inference too. Read only the header,
// never keyboard codes, motion, text or other event payloads.
internal sealed class TakeoverGuard:IDisposable
{
    [DllImport("user32.dll")] static extern bool PostMessageW(nint hwnd,int msg,nint w,nint l);
    readonly Thread thread;
    readonly nint hwnd;
    internal TakeoverGuard(CancellationTokenSource cancel){
        var ready=new TaskCompletionSource<nint>(TaskCreationOptions.RunContinuationsAsynchronously);
        thread=new Thread(()=>{
            try{
                using var receiver=new DeskPilot.TakeoverMonitor(()=>{
                    if(!cancel.IsCancellationRequested)Console.WriteLine("Physical input detected. Ending trial.");
                    cancel.Cancel();
                },dedicatedThread:true);
                receiver.Listen();ready.SetResult(receiver.Handle);
                Application.Run();
                GC.KeepAlive(receiver);
            }catch(Exception e){ready.TrySetException(e);cancel.Cancel();}
        }){IsBackground=true};
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        hwnd=ready.Task.WaitAsync(TimeSpan.FromSeconds(3)).GetAwaiter().GetResult();
    }
    public void Dispose(){
        PostMessageW(hwnd,0x10,0,0);
        thread.Join(1500);
    }
}
