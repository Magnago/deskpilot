namespace DeskPilot;

// A new local observation can veto a departure. Only the normal, protected
// observation path can give the next planner turn a new image or value.
internal sealed class ReferenceReview(string goal)
{
    internal const string Changed="The reference view changed during planning. No switch was sent. Read the latest visible labels, numbers and units again. Replace any earlier reading of this source before continuing.";
    internal const string AfterAction="The current view needs a check after the preceding action. No switch sent. Inspect its result before leaving this source.";
    readonly bool relevant=SessionBehavior.Classify(goal) is AttentionTask.Compare or AttentionTask.Calculate;
    internal const string SwitchGuidance="For a single switch to another window only, if an isolated wall clock labelled Clock or Relógio showing HH:mm:ss is irrelevant to the request and all readings, include \"sourceClock\":true on that switch. Never for a timer, status, timestamp, schedule or time question.";
    int changes;
    bool navigationOnly=true;
    int switched;
    internal void Planned(VisualAction[] actions){
        if(actions.Any(a=>a.Op is not ("switch" or "see" or "wait" or "done" or "verified")))navigationOnly=false;
    }
    internal void Switched()=>switched++;
    internal bool ClockScope(int executed,string? draft,bool clean)=>
        clean&&relevant&&navigationOnly&&switched==executed&&(draft==null||switched>0)&&ReviewClock.NonTemporal(goal,draft);

    // A local tick proof is restricted to one switch between known windows.
    // Use the same strict pixel and owner checks again after asynchronous OCR.
    internal async Task<bool> CheckSource(WindowContext owner,Frame shown,WindowContext current,Frame fresh,
        VisualAction action,bool eligible,double elapsed,Func<Task<Frame>> recheck,CancellationToken ct){
        ct.ThrowIfCancellationRequested();
        if(eligible&&relevant&&navigationOnly&&ReviewClock.NonTemporal(goal,null)&&action is {Op:"switch",SourceClock:true}&&owner==current&&
           owner.Window==shown.Handle&&owner.Pid==shown.Pid&&!ResultReview.SameFrame(shown,fresh)&&
           await ReviewClock.Check(shown,fresh,elapsed,ct)){
            ct.ThrowIfCancellationRequested();
            var last=await recheck();
            ct.ThrowIfCancellationRequested();
            // Compare against fresh so a transient change back cannot pass.
            return Confirm(owner,fresh,current,last);
        }
        return Confirm(owner,shown,current,fresh);
    }

    internal bool Leaving(VisualAction action)=>relevant&&
        (action.Op is "switch" or "open"||action.Op=="key"&&
            action.Value?.ToLowerInvariant() is "ctrl+tab" or "ctrl+shift+tab");

    internal bool Confirm(WindowContext shownOwner,Frame shown,WindowContext current,Frame fresh){
        if(!Desktop.SameOwner(shownOwner,current)||shownOwner.Window!=shown.Handle||shownOwner.Pid!=shown.Pid||
           current.Window!=fresh.Handle||current.Pid!=fresh.Pid)
            throw new Handoff("The reference window was replaced. Check the current source before continuing.");
        if(current==shownOwner&&ResultReview.SameFrame(shown,fresh)){
            changes=0;
            return true;
        }
        if(++changes>=3)
            throw new Handoff("The reference keeps changing. No switch sent. Verify the latest values before continuing.");
        return false;
    }
}
