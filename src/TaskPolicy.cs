namespace DeskPilot;

// Both user-facing modes run the same task checks. Speed controls how
// input is delivered. The older lab speeds keep their original scope.
internal readonly record struct TaskPolicy(Pace Speed)
{
    internal bool Enabled=>Speed is Pace.Robot or Pace.Humanized;
    internal bool Instant=>Speed==Pace.Robot;
    internal bool Browser(WindowContext owner)=>Enabled&&owner.App?.IsBrowser==true;

    // Normalize only the envelope. Every command still goes through Parse.
    internal string NormalizeReply(string reply,Provider provider,bool comparisonScroll,out bool askedMore){
        askedMore=false;
        if(!Enabled)return reply;
        if(!provider.IsTerra())reply=VisualAction.Unwrap(reply);
        return VisualAction.Tidy(reply,comparisonScroll,out askedMore);
    }

    // A paced reader pauses on each view and pairs at most two. Timed
    // document reads already have a separate per-view reading budget.
    internal int ExtraViews(int run,bool reading,bool askedMore,bool fullRead){
        if(!Enabled||run<=0)return 0;
        if(!Instant)return reading?1:0;
        if(!reading)return askedMore||run>1?2:0;
        return run==1&&!fullRead?1:3;
    }
}
