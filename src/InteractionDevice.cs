namespace DeskPilot;

// In-process integration point for the lab rig. No plugin loading, network
// endpoints or settings. Implementations must be synchronous, bounded and
// fail closed. Point units are physical desktop pixels. Acknowledge only
// delivered events. A hardware driver needs its own independent watchdog.
internal interface IInteractionDevice
{
    DeviceSample Sense();
    void MoveTo(Point destination,CancellationToken stop);
    int Dispatch(ReadOnlySpan<Desktop.Input> inputs,CancellationToken stop);
    // Idempotent. Release only this device's holds, never user-held keys.
    void ReleaseOwned();
}
internal readonly record struct DeviceSample(Point Pointer,bool Ready);

// Sensor feedback supplements the OS checks, never replaces them. An
// uncertain delivery latches this request off instead of retrying an edit.
internal sealed class DeviceLink(IInteractionDevice device,CancellationToken stop)
{
    bool fault;
    internal void Verify(Point observed){
        if(fault)throw new Handoff("Device stopped. Check the physical controller.");
        try{
            stop.ThrowIfCancellationRequested();
            var sample=device.Sense();
            if(!sample.Ready||Math.Abs((long)sample.Pointer.X-observed.X)>2||
                Math.Abs((long)sample.Pointer.Y-observed.Y)>2)
                throw new Handoff("Device feedback disagrees with the display. Inspect before resuming.");
        }catch{Abort();throw;}
    }
    internal void Move(Point observed,Point next){
        Verify(observed);
        try{device.MoveTo(next,stop);}
        catch{Abort();throw;}
    }
    internal void Send(Point observed,Desktop.Input[] events){
        if(fault){device.ReleaseOwned();throw new Handoff("Device stopped after uncertain delivery.");}
        Verify(observed);
        try{
            if(device.Dispatch(events,stop)!=events.Length)
                throw new Handoff("Incomplete device delivery. Inspect partial work before resuming.");
        }catch{Abort();throw;}
    }
    internal void Abort(){
        fault=true;
        device.ReleaseOwned();
    }
}
