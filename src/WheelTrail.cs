using System.Security.Cryptography;

namespace DeskPilot;

// One uninterrupted comparison in one surface. No image, coordinates or
// instructions survive a gesture. Only a current wheel command can move.
// A reverse gesture must visit adjacent fingerprints in the original order.
internal sealed class WheelTrail
{
    internal enum Match { Outbound, Returning, Inspect }
    readonly List<byte[]> path=[];
    readonly Func<long> clock;
    WindowContext? owner;
    nint focus;
    Rectangle bounds;
    Size size;
    int forward,current,observed;
    long last;
    bool reversing;
    internal WheelTrail(Func<long>? timer=null)=>clock=timer??(()=>Environment.TickCount64);
    internal int Count=>path.Count;
    internal int Passed{get;private set;}
    internal void Clear(){
        path.Clear();
        owner=null;
        focus=0;
        forward=current=observed=0;
        reversing=false;
    }
    internal void Begin(WindowContext ctx,nint field,Frame start,int amount){
        Passed=observed=0;
        int sign=Math.Sign(amount);
        if(start.Host!=null||field==0||ctx.Window!=start.Handle||ctx.Pid!=start.Pid||sign==0){
            Clear();
            return;
        }
        var id=SHA256.HashData(start.Jpeg);
        if(owner!=ctx||focus!=field||start.Bounds!=bounds||start.ImageSize!=size||clock()-last is <0 or >30000||path.Count==0||
           !path[^1].AsSpan().SequenceEqual(id)||reversing&&sign==forward){
            Clear();
            owner=ctx;
            bounds=start.Bounds;
            size=start.ImageSize;
            focus=field;
            forward=sign;
            path.Add(id);
        }
        current=sign;
        reversing=sign!=forward;
        last=clock();
    }

    // Called only after two fresh, stable samples, before any further input.
    internal Match Observe(Frame view,int direction){
        if(owner==null)return Match.Outbound;
        if(direction!=current||view.Bounds!=bounds||view.ImageSize!=size||view.Host!=null||view.Pid!=owner.Pid||view.Handle!=owner.Window||
           clock()-last is <0 or >30000){
            Clear();
            return Match.Inspect;
        }
        observed++;
        last=clock();
        var id=SHA256.HashData(view.Jpeg);
        if(reversing){
            if(path.Count<2||!path[^2].AsSpan().SequenceEqual(id)){
                Clear();
                return Match.Inspect;
            }
            path.RemoveAt(path.Count-1);
            if(path.Count==1){
                Clear();
                return Match.Inspect;
            }
            Passed++;
            return Match.Returning;
        }
        if(path.Any(prior=>prior.AsSpan().SequenceEqual(id))){
            Clear();
            return Match.Inspect;
        }
        if(path.Count==24)path.RemoveAt(0);
        path.Add(id);
        return Match.Outbound;
    }
    // A final notch may not have had any following probe. An unobserved
    // landing, interruption or different delivery breaks the chain.
    internal void Finish(int delivered){
        if(delivered==0||delivered!=current*observed)Clear();
    }
}
