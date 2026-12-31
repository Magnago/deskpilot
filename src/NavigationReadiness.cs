namespace DeskPilot;

// Navigation has already been dispatched. This stage may only observe the
// same surface. No locally sampled bytes may become model evidence.
internal static class NavigationReadiness
{
    internal sealed record Result(Frame View,bool Quiet,bool Shifted,int Probes);

    static void Compatible(Frame first,Frame next){
        if(first.Handle!=next.Handle||first.Pid!=next.Pid||first.Bounds!=next.Bounds||
            first.ImageSize!=next.ImageSize||first.Host!=next.Host)
            throw new StaleCapture("Navigation surface changed. Recheck the active page.");
    }

    // A new section can paint well after the first nonblank document.
    // Shorten the fragment grace period only for measurable page travel.
    static bool PageTravel(Frame before,Frame after){
        if(before.Host!=null||before.ImageSize.Height<180)return false;
        int minimum=Math.Max(35,before.ImageSize.Height/12);
        return ScrollShift.Measure(before,after,section:true) is {} moved&&moved.Shift>=minimum||
            ScrollShift.Measure(after,before,section:true) is {} back&&back.Shift>=minimum;
    }

    internal static Task<Result> Observe(Frame first,bool fragment,bool robot,bool readAhead,
        Func<bool,Task<Frame>> capture,Action guard,CancellationToken stop,
        Func<long>? clock=null,Func<int,CancellationToken,Task>? delay=null)=>
        ObserveWithMotion(first,fragment,robot,readAhead,capture,guard,stop,null,clock,delay);

    internal static async Task<Result> ObserveWithMotion(Frame first,bool fragment,bool robot,bool readAhead,
        Func<bool,Task<Frame>> capture,Action guard,CancellationToken stop,
        Func<long,int,CancellationToken,Task<bool>>? motion,
        Func<long>? clock=null,Func<int,CancellationToken,Task>? delay=null){
        clock??=()=>Environment.TickCount64;
        delay??=Task.Delay;
        long start=clock(),changed=start;
        long since=start,lastCapture=0,steady=start;
        int probes=0;
        void Check(){stop.ThrowIfCancellationRequested();guard();}
        async Task<Frame> Read(bool share){
            Check();
            since=clock();
            var view=await capture(share);
            lastCapture=Math.Clamp(clock()-since,0,55);
            Check();
            Compatible(first,view);
            probes++;
            return view;
        }
        Check();
        if(first.Host!=null)return new(first,false,false,0);
        var last=first;
        bool blank=InputPacing.EmptyViewport(first),shifted=false;
        // Keep the last share-checked view distinct from the local probes.
        var safe=first;
        // In Robot mode do not add timers. Still require enough live
        // observations for a pending anchor, a blank page or an automatic
        // reading step. Otherwise two unchanged frames are sufficient.
        int quiet=robot?(blank||readAhead||fragment?95:0):fragment||readAhead?165:125;
        int budget=blank?3600:fragment?1850:1050;
        int motionChecks=0,unchanged=0;
        var recent=new Queue<Frame>(4);
        bool Cycled(Frame prior,Frame current){
            if(!readAhead)return false;
            // A rotating view may revisit a previous page exactly when we
            // sample it. Never use the pending wheel request on that cycle.
            if(recent.Any(f=>Frame.Similar(f.Jpeg,current.Jpeg,maxChanged:.012)))return true;
            if(recent.Count==4)recent.Dequeue();
            recent.Enqueue(prior);
            return false;
        }
        // A fast local capture can exhaust 64 probes before an anchor
        // settles. Keep a separate hard bound for this readiness signal.
        int cap=robot&&fragment?128:64;
        while(clock()-start<budget&&probes<cap){
            long elapsed=clock()-changed;
            int interval=blank?Math.Clamp(60+(int)elapsed/6,60,220):
                fragment&&!shifted?80:
                readAhead&&unchanged==0?quiet/3:Math.Clamp(quiet-(int)elapsed,20,165);
            // During an outstanding response use the existing compositor
            // signal rather than repeatedly opening a new capture pool.
            // Missing or stopped streams keep the ordinary observation path.
            int pending=blank?interval:fragment&&!shifted?(int)Math.Max(0,830-(clock()-start)):
                (int)Math.Max(0,quiet-elapsed);
            // Aim for the new frame to finish near the end of the
            // observation window, without relaxing the final quiet check.
            int bound=robot?80:fragment&&!shifted&&!blank?135:interval;
            int horizon=Math.Min(bound,Math.Max(0,pending-(int)lastCapture));
            bool listened=false;
            long began=clock();
            if(motion!=null&&horizon>0){
                Check();
                listened=await motion(since,horizon,stop);
                Check();
                if(!listened)motion=null;
            }
            if(!robot&&!listened&&motion==null){
                int left=(int)Math.Max(0,interval-(clock()-began));
                if(left>0)await delay(left,stop);
            }
            var next=await Read(false);
            // Equal encoded bytes have the same blank classification. Never
            // reuse the classification after a repaint, even a small one.
            bool empty=last.Jpeg.AsSpan().SequenceEqual(next.Jpeg)?blank:InputPacing.EmptyViewport(next);
            if(empty){
                if(!last.Jpeg.AsSpan().SequenceEqual(next.Jpeg))steady=clock();
                // A short page that has been drawn is finished once not a single dot moves.
                if(robot&&!fragment&&clock()-start>=450&&clock()-steady>=300&&InputPacing.Sparse(next)){
                    safe=await Read(true);
                    if(next.Jpeg.AsSpan().SequenceEqual(safe.Jpeg))return new(safe,!readAhead,shifted,probes);
                    next=safe;steady=clock();
                }
                if(!blank)changed=clock();
                unchanged=0;blank=true;last=next;shifted=false;budget=3600;quiet=Math.Max(quiet,95);
                continue;
            }
            if(blank||!Frame.Similar(last.Jpeg,next.Jpeg,maxChanged:.012)){
                if(!blank&&Cycled(last,next))break;
                if(fragment&&!blank&&!shifted&&motionChecks++<4)
                    shifted=await Task.Run(()=>PageTravel(last,next),stop);
                quiet=Math.Max(quiet,95);
                unchanged=0;blank=false;last=next;changed=clock();
                continue;
            }
            unchanged++;
            if((readAhead&&unchanged<2)||clock()-changed<quiet||(fragment&&!shifted&&clock()-start<830))continue;
            // If any bytes differ, get a fresh full sharing check. A second
            // paint during that check restarts observation, never a command.
            if(!safe.Jpeg.AsSpan().SequenceEqual(next.Jpeg)){
                safe=await Read(true);
                blank=InputPacing.EmptyViewport(safe);
                if(blank||!Frame.Similar(next.Jpeg,safe.Jpeg,maxChanged:.012)){
                    if(!blank&&Cycled(next,safe))return new(safe,false,shifted,probes);
                    if(blank){budget=3600;shifted=false;}
                    quiet=Math.Max(quiet,95);
                    unchanged=0;last=safe;changed=clock();
                    continue;
                }
            }
            Check();
            return new(safe,true,shifted,probes);
        }
        // An animation must not trap the session or trigger a paired scroll.
        var fresh=await Read(true);
        return new(fresh,false,shifted,probes);
    }
}
