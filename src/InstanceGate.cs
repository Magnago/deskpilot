using System.Security.Principal;

namespace DeskPilot;

// Keep a single workspace per interactive user across install folders.
// A test run has its own slot, so it cannot take over the user's session.
internal sealed class InstanceGate : IDisposable
{
    readonly EventWaitHandle signal;
    RegisteredWaitHandle? listener;
    internal bool Primary {get;}

    internal static string Slot(string[] args)=>args.Contains("--evaluation")?"Evaluation":
        "Workspace.Humanized";

    internal InstanceGate(string slot){
        using var identity=WindowsIdentity.GetCurrent();
        string sid=identity.User?.Value??Environment.UserName;
        signal=new EventWaitHandle(false,EventResetMode.AutoReset,
            @"Local\DeskPilot."+sid+"."+slot,out bool primary);
        Primary=primary;
        if(!primary)signal.Set();
    }

    internal void Listen(Action onLaunch){
        if(!Primary||listener!=null)throw new InvalidOperationException();
        listener=ThreadPool.RegisterWaitForSingleObject(signal,(_,timedOut)=>{
            if(!timedOut)onLaunch();
        },null,Timeout.Infinite,false);
    }

    public void Dispose(){
        listener?.Unregister(null);
        signal.Dispose();
    }
}
