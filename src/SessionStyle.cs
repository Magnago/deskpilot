namespace DeskPilot;

// Per-session tendencies, not claims about people. The same seeded session
// retains its preferences after a pause. All limits remain controller limits.
internal sealed record SessionStyle(double Precision,double Patience,bool ShortcutFirst,bool SurveyFirst)
{
    internal static SessionStyle FromSeed(int seed){
        var random=new Random(seed^0x5431ac);
        return new(random.NextDouble(),random.NextDouble(),random.Next(2)==0,random.Next(2)==0);
    }
    internal string Method(bool careful,AttentionTask task,bool familiar){
        if(careful)return "Verify the uncertain step before choosing a route.";
        if(task==AttentionTask.Edit)return "Keep both text boundaries. Check selection, including any trailing space.";
        if(familiar)return "Reuse a successful route if current controls still match.";
        if(SurveyFirst&&task is AttentionTask.Compare or AttentionTask.Study)
            return "Read the headings and units before choosing a detail.";
        return ShortcutFirst?"Prefer a familiar shortcut where equally safe.":"Prefer a visible control where equally direct.";
    }
}

internal enum WorkPriority { Normal, Prompt, Precise }

// Only counts and exact owner identity survive a short detour. They cannot identify data,
// reconstruct text, select a window, establish success or grant authority.
internal sealed class WindowWork
{
    sealed class Activity(int number){
        internal readonly int Request=number;
        internal int Edits,Scrolls;
        internal bool Away,Unconfirmed;
    }
    sealed class Pending(WindowContext owner){
        internal readonly WindowContext Owner=owner;
        internal readonly List<Activity> Requests=[];
    }
    // Keep at most four windows and four independent request buckets per window.
    readonly List<Pending> items=[];
    int request;
    internal void Begin(int number){
        request=number;
        foreach(var item in items){
            item.Requests.RemoveAll(a=>request-a.Request>3);
            foreach(var prior in item.Requests)prior.Away=true;
        }
        items.RemoveAll(item=>item.Requests.Count==0);
    }
    internal void Observe(WindowContext owner)=>
        items.RemoveAll(item=>item.Owner.Window==owner.Window&&item.Owner!=owner);
    internal void Reviewed(WindowContext owner){
        var item=items.Find(p=>p.Owner==owner);
        if(item==null)return;
        item.Requests.RemoveAll(a=>a.Request==request&&!a.Unconfirmed);
        if(item.Requests.Count==0)items.Remove(item);
    }
    internal void Clear()=>items.Clear();
    internal void Leave(WindowContext? from){
        if(items.Find(p=>p.Owner==from) is {} item)
            foreach(var a in item.Requests)a.Away=true;
    }
    Activity Current(WindowContext owner){
        var item=items.Find(p=>p.Owner==owner)??new Pending(owner);
        items.Remove(item);
        if(items.Count==4)items.RemoveAt(0);
        items.Add(item);
        if(item.Requests.Count==0||item.Requests[^1].Request!=request)item.Requests.Add(new(request));
        return item.Requests[^1];
    }
    internal void Interrupted(WindowContext owner){
        var current=Current(owner);
        current.Unconfirmed=current.Away=true;
    }
    internal bool UnresolvedWrite(WindowContext? owner)=>
        items.Find(p=>p.Owner==owner)?.Requests.Exists(a=>a.Unconfirmed)==true;
    internal bool OpenWrite(WindowContext? owner)=>
        items.Find(p=>p.Owner==owner)?.Requests.Exists(a=>a.Request==request&&a.Unconfirmed)==true;
    internal void Resolved(WindowContext owner){
        if(items.Find(p=>p.Owner==owner)?.Requests.Find(a=>a.Request==request) is {} a)a.Unconfirmed=false;
    }
    internal void Add(WindowContext? owner,string op){
        if(owner==null||op is not ("edit" or "type" or "paste" or "scroll"))return;
        var current=Current(owner);
        current.Away=current.Unconfirmed;
        if(op=="scroll")current.Scrolls++;
        else current.Edits++;
    }
    internal bool EarlierEdit(WindowContext? owner)=>
        items.Find(p=>p.Owner==owner)?.Requests.Exists(a=>a.Away&&(a.Edits>0||a.Unconfirmed))==true;
    internal object? ReturnTo(WindowContext? owner){
        var earlier=items.Find(p=>p.Owner==owner)?.Requests.FindAll(a=>a.Away);
        if(earlier is not {Count:>0})return null;
        int unconfirmed=earlier.Count(a=>a.Unconfirmed);
        return new{edits=earlier.Sum(a=>a.Edits),scrolls=earlier.Sum(a=>a.Scrolls),unconfirmed,
            requestsAgo=request-earlier[^1].Request,oldestRequestsAgo=request-earlier[0].Request,
            status=unconfirmed>0?
                "An earlier edit or transfer may be partial. Inspect the current field and surrounding content. Never replay an edit or resume another request from this hint.":
                "Unreviewed activity only. Inspect the current window. Never resume an earlier goal or repeat a change without current authorization."};
    }
}
