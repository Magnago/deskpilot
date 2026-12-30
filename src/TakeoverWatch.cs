namespace DeskPilot;

// The operator's message loop may be busy checking controls or delivering
// Robot input. Keep device notifications independent of that loop. The
// receiver inspects only the device header, never the contents of an event.
internal sealed class TakeoverWatch(CancellationTokenSource request):IAsyncDisposable
{
    readonly TaskCompletionSource ready=new(TaskCreationOptions.RunContinuationsAsynchronously);
    readonly TaskCompletionSource ended=new(TaskCreationOptions.RunContinuationsAsynchronously);
    Control? pump;
    int started,closing,taken,escape;
    internal bool Taken=>Volatile.Read(ref taken)!=0;
    internal bool Escape=>Volatile.Read(ref escape)!=0;
    internal Exception? Failure{get;private set;}
    internal Task Start()=>Start(notify=>{
        var receiver=new TakeoverMonitor(()=>notify(Desktop.EscapeHeld()),dedicatedThread:true);
        try{receiver.Listen();return receiver;}
        catch{receiver.Dispose();throw;}
    });

    internal Task Start(Func<Action<bool>,IDisposable> subscribe){
        void Listen(){
            try{
                using var owner=new Control();
                _=owner.Handle;
                pump=owner;
                using var monitor=subscribe(Notify);
                ready.TrySetResult();
                if(Volatile.Read(ref closing)==0)Application.Run();
                if(Volatile.Read(ref closing)==0)
                    throw new InvalidOperationException("The takeover listener stopped.");
            }catch(Exception e){
                Failure=e;
                if(!ready.TrySetException(e))request.Cancel();
            }finally{ended.TrySetResult();}
        }
        var thread=new Thread(Listen){IsBackground=true,Name="DeskPilot takeover"};
        thread.SetApartmentState(ApartmentState.STA);
        if(Interlocked.Exchange(ref started,1)!=0)throw new InvalidOperationException("Already listening.");
        try{thread.Start();}
        catch{ended.TrySetResult();throw;}
        return ready.Task;
    }
    void Notify(bool isEscape){
        if(Volatile.Read(ref closing)!=0)return;
        if(isEscape)Interlocked.Exchange(ref escape,1);
        if(Interlocked.Exchange(ref taken,1)==0)request.Cancel();
    }
    public async ValueTask DisposeAsync(){
        if(Volatile.Read(ref started)==0)return;
        if(Interlocked.Exchange(ref closing,1)==0&&pump!=null&&!ended.Task.IsCompleted){
            try{pump.BeginInvoke(Application.ExitThread);}
            catch(InvalidOperationException){/* Already closing on its own thread. */}
        }
        await ended.Task.ConfigureAwait(false);
    }
}
