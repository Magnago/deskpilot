namespace DeskPilot;

// Only for a bound terminal form batch. Keep the owner across cancellation,
// never the screenshot or prediction. New requests have their own scope.
internal sealed class FormFollowup(WindowContext owner)
{
    internal WindowContext Owner=>owner;
    FormReview? pending;
    Frame? previous;
    long sent;
    int remaining=6;
    bool retried;
    internal void Begin(WindowContext? active){
        Require(active);
        if(remaining--<=0)throw new Handoff("Form response still uncertain. Inspect the result before another request.");
    }
    internal void Require(WindowContext? active){
        if(active!=owner)throw new Handoff("The original form changed. Check its result before another request.");
    }
    internal bool Allows(VisualAction[] plan)=>FormReview.Passive(plan);

    // A missing receipt can look exactly like the filled form. The first
    // answer about that unchanged view must not become a draft to approve.
    // The caller consumes the pre-press frame on the first observation.
    internal static bool Missing(Frame? before,Frame? shown,VisualAction[] plan,string? draft)=>
        draft==null&&plan is [{Op:"done"}]&&before is {Host:null}&&shown!=null&&
        ResultReview.SameFrame(before,shown);
    internal const string MissingNote="No visible response on the first view. The press may have succeeded. Check this fresh view once without repeating any input. If still unclear, report uncertainty.";
    internal void Submitted(FormReview? review,long released){
        if(review?.Owner!=owner)return;
        pending=review;
        sent=released;
    }
    // Consume each offer before observing. Exceptions, stale data, unexpected
    // plans and reconnects cannot reactivate a candidate.
    internal FormReview? Take(){
        var next=pending;
        pending=null;
        return next;
    }
    internal bool Fresh(Frame view)=>previous==null||!ResultReview.SameFrame(previous,view);
    internal void More(FormReview? candidate,Frame shown,VisualAction[] plan){
        if(retried||candidate?.Owner!=owner||plan is not [{Op:"see" or "wait"}])return;
        previous=shown;
        retried=true;
        pending=candidate;
    }
    // A short bounded readiness probe only while the result is missing.
    // A compositor signal wakes the probe but never supplies trusted pixels.
    internal async Task<Frame> Observe(FormReview review,Frame view,bool robot,
        Func<Task<Frame>> capture,Action guard,Func<long,int,CancellationToken,Task<bool>>? motion,
        CancellationToken stop){
        if(retried||review.Owner!=owner)return view;
        long since=sent;
        for(int i=0;i<6;i++){
            stop.ThrowIfCancellationRequested();
            guard();
            if(view.Host!=null||view.Bounds!=review.Before.Bounds||view.ImageSize!=review.Before.ImageSize||
                view.Handle!=owner.Window||view.Pid!=owner.Pid||
                review.CanReview(owner,view,[view.Jpeg],false))break;
            int left=(int)Math.Clamp(620-(Environment.TickCount64-sent),0,620);
            if(left==0)break;
            int horizon=Math.Min(left,45+25*i);
            if(motion!=null&&!await motion(since,horizon,stop))motion=null;
            if(motion==null){
                if(robot&&i!=0)break;
                if(!robot)await Task.Delay(horizon,stop);
            }
            stop.ThrowIfCancellationRequested();
            guard();
            since=Environment.TickCount64;
            view=await capture();
            stop.ThrowIfCancellationRequested();
            guard();
        }
        return view;
    }
}
