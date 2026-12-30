namespace DeskPilot;

// A return cue can request more attention. It cannot choose a window,
// supply any content or establish that an action succeeded.
internal enum ReturnCue { None, SameView, ImageChanged, LayoutChanged, UncheckedResult }

internal sealed class WindowVisits
{
    internal sealed record Review(int Request,AttentionTask Task,int Presses,int Edits,int Scrolls);
    internal sealed class Visit(WindowContext owner)
    {
        internal readonly WindowContext Owner=owner;
        internal int Request,Presses,Edits,Scrolls;
        internal bool Unseen,Interrupted,Recheck;
        internal Review? Reviewed;
        internal Size Size;
        internal byte[] Digest=[];
        internal int[] Keys=[];
        internal SceneMap? Map;
    }
    readonly List<Visit> recent=[];
    internal Visit? Active{get;private set;}
    internal ReturnCue Cue{get;private set;}
    internal int[] Regions{get;private set;}=[];
    int request;
    internal void Clear(){
        recent.Clear();
        Active=null;Cue=ReturnCue.None;Regions=[];
    }
    internal void Begin(int number){
        request=number;
        recent.RemoveAll(v=>number-v.Request>3);
        foreach(var v in recent)
            if(v.Reviewed is {} r&&number-r.Request>3)v.Reviewed=null;
        Active=null;Cue=ReturnCue.None;Regions=[];
    }
    internal SceneMap Observe(WindowContext owner,Frame view,bool switched){
        recent.RemoveAll(v=>v.Owner.Window==owner.Window&&v.Owner!=owner);
        var visit=recent.FirstOrDefault(v=>v.Owner==owner);
        var digest=System.Security.Cryptography.SHA256.HashData(view.Jpeg);
        bool resized=visit!=null&&visit.Size!=view.ImageSize;
        bool identical=visit!=null&&!resized&&digest.AsSpan().SequenceEqual(visit.Digest);
        // Always fingerprint the newly observed frame. Reuse only the
        // descriptors for an identical image, never a result or permission.
        int[] keys;
        SceneMap map;
        if(identical&&visit?.Map is {} cached){
            keys=visit.Keys;map=cached;
        }else map=new SceneMap(view,out keys);
        Cue=ReturnCue.None;
        Regions=[];
        if(visit!=null){
            recent.Remove(visit);
            // A different view invalidates the receipt, even when the window
            // is still active and the old coarse layout appears unchanged.
            bool lostReview=!identical&&visit.Reviewed!=null;
            if(lostReview)visit.Reviewed=null;
            if(visit.Recheck||visit.Interrupted||switched||lostReview||visit.Request!=request&&(visit.Unseen||!identical)){
                if(!resized&&visit.Map!=null)Regions=[..map.Changes(visit.Map).Take(3)];
                Cue=visit.Unseen?ReturnCue.UncheckedResult:
                    resized||Regions.Length>0?ReturnCue.LayoutChanged:
                    identical&&!visit.Recheck?ReturnCue.SameView:ReturnCue.ImageChanged;
                // Localize a small repaint without calling it a layout change
                // or evidence of success. Diffuse noise gives no useful location.
                if(!identical&&!resized&&keys.Length==12&&visit.Keys.Length==12){
                    var detail=Enumerable.Range(0,12).Where(i=>keys[i]!=visit.Keys[i]).Select(i=>i+1).ToArray();
                    if(detail.Length is >0 and <=3)
                        Regions=[..Regions.Concat(detail).Distinct().Take(3)];
                }
            }
        }else visit=new Visit(owner);
        if(visit.Request!=request)visit.Presses=visit.Edits=visit.Scrolls=0;
        visit.Request=request;
        visit.Unseen=visit.Interrupted=visit.Recheck=false;
        visit.Size=view.ImageSize;visit.Digest=digest;visit.Map=map;visit.Keys=keys;
        if(recent.Count>=4)recent.RemoveAt(0);
        recent.Add(visit);Active=visit;
        return map;
    }
    internal void ReferenceChanged(WindowContext owner){
        if(Active is not {} v||v.Owner!=owner)return;
        v.Reviewed=null;
        v.Recheck=true;
    }
    internal void Interrupted(WindowContext owner){
        if(recent.Find(v=>v.Owner==owner) is not {} v)return;
        v.Reviewed=null;
        v.Unseen=v.Interrupted=true;
    }
    internal void Sent(VisualAction action){
        if(Active is not {} v||action.Op is "open" or "switch" or "move" or "capture" or "wait")return;
        v.Reviewed=null;
        v.Unseen=true;
        if(action.Op is "click" or "doubleClick" or "rightClick" or "drag")v.Presses++;
        if(action.MayEdit)v.Edits++;
        if(action.Op=="scroll")v.Scrolls++;
    }
    internal object? Hint()=>Cue==ReturnCue.None?null:new{
        comparison=Cue.ToString(),inspectRegions=Regions,
        caution="Compare the current view with the goal. A visual difference can be incidental. Never repeat earlier work from memory."
    };
}
