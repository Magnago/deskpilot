namespace DeskPilot;

internal sealed partial class Desktop
{
    // Conditional plans never authorize a click elsewhere, arbitrary keys,
    // extra steps, submission or playback of the original literal.
    internal static bool ExactReturnPlan(VisualAction[] plan,string command,int count)=>
        plan is [{Op:"click",X:not null,Y:not null},{Op:"key",Value:{} key},{Op:"type"}]&&
        string.Equals(key,"end",StringComparison.OrdinalIgnoreCase)&&
        FollowsPrefix(command,count,plan[2].Value);

    internal async Task<bool> ConfirmReturn(WindowContext ctx,Frame view,VisualAction[] plan,Action<string> receipt){
        var deadline=conditionalDeadline;
        conditionalDeadline=null;
        if(!deadline.HasValue||resumeBoundary is not {} work||work.Owner!=ctx||!ctx.Valid)return false;
        var start=InteractionTiming.Now;
        // Observe again even if the planner needed longer than the wait
        // budget. An expired budget grants no extra polling or permission.
        var review=await InspectEntry(ctx,work,deadline.Value,false);
        Metrics.Record("return-ready",start);
        if(review!=null)receipt(review);
        bool Reject(string reason){receipt("Conditional check failed. "+reason);return false;}
        if(review==null||!work.ExactAtReview||work!=resumeBoundary)return Reject("Editor or prefix differs.");
        if(!ExactReturnPlan(plan,work.Command,work.Sent)||!plan[0].Fits(view))
            return Reject(plan.Length==1&&plan[0].Op=="see"?"Planner requested another view.":"Plan or suffix differs.");
        var point=Locate(view,plan[0].X!.Value,plan[0].Y!.Value);
        if(!work.Editor.Area.Contains(point.X,point.Y))return Reject("The click is outside the original field.");
        var fresh=await Look(ctx,check:false);
        Guard(ctx.Window);CheckPointer(work.Pointer);
        if(!ctx.Valid||!view.SameWindow()||!Stable(view,fresh,plan[0]))return Reject("Target changed visually.");
        if(!Frame.Similar(view.Jpeg,fresh.Jpeg,maxChanged:.015))return Reject("Surrounding layout changed.");
        return await ReturnTarget(ctx,point)||Reject("Target or partial value changed.");
    }

    async Task<bool> ReturnTarget(WindowContext ctx,Point point){
        if(resumeBoundary is not {ExactAtReview:true} work||work.Owner!=ctx||
           !ctx.Valid||!Hits(ctx.Window,point)||AccessGate.Stuck(ctx.Pid))return false;
        var before=Cursor.Position;
        Guard(ctx.Window);
        try{
            var observed=await Task.Run(()=>InspectPaused(work,point,out _),stop)
                .WaitAsync(TimeSpan.FromMilliseconds(280),stop);
            Guard(ctx.Window);CheckPointer(before);
            return observed==Continuation.ExactPrefix&&ctx.Valid;
        }catch(TimeoutException){return false;}
    }
}
