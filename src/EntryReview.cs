using System.Runtime.InteropServices;
using System.Windows.Automation;

namespace DeskPilot;

// Ephemeral proof of one exact entry. No screen text, proposal or editor
// value is carried into a later task. This cannot authorize input.
internal sealed record EntryProof(WindowContext Owner,Desktop.Field Field,nint Focus,Desktop.NativeInsertion? Native)
{
    // Monotonic instant immediately before the final readback. This stamp
    // is scoped to one entry and never used as evidence of success.
    internal long? DeliveredAt {get;init;}
    internal bool Matches(WindowContext active,Desktop.Field current,nint focus)=>
        Owner==active&&Focus!=0&&Focus==focus&&Field.RuntimeId.Length>0&&
        !Field.RuntimeId.StartsWith("window:",StringComparison.Ordinal)&&
        current is {Edit:true,Address:false,Sensitive:false,Link:false,PlainEdit:true}&&
        Field==current&&Field.Text==null;
}
internal sealed record EntryReview(EntryProof Proof,Frame Before,string Literal,string? Proposal)
{
    internal static bool Eligible(string goal,int round,int executed,bool restricted)=>
        !restricted&&round==1&&executed==0&&EntryScope.Literal(goal)!=null;
    internal static bool Plain(string value)=>value.Length is >=3 and <=160&&
        value.All(c=>char.IsLetterOrDigit(c)||c==' ')&&value.Any(char.IsLetter)&&value.Trim()==value;

    // Neither an edit nor an inferred answer, a typed search, or a partial
    // batch is sufficient. The literal must already be supplied by the user.
    internal static EntryReview? Create(string goal,VisualAction[] plan,string? proposal,
        EntryProof? proof,WindowContext? owner,Frame? before,bool restricted){
        return string.IsNullOrWhiteSpace(proposal)?null:Bind(goal,plan,proposal,proof,owner,before,restricted);
    }

    // A closed receipt explicitly requested by the user can be checked
    // against the post-entry image even if the planner offered no wording.
    // It is never a result without visual review and both editor checks.
    internal static EntryReview? Bind(string goal,VisualAction[] plan,string? proposal,
        EntryProof? proof,WindowContext? owner,Frame? before,bool restricted){
        if(restricted||proof==null||owner==null||before is not {Host:null}||EntryScope.Parse(goal) is not {} scope||
           owner!=proof.Owner||before.Handle!=owner.Window||before.Pid!=owner.Pid||
           plan is not [{Op:"type",Value:{} text}]||text!=scope.Text||
           !proof.Matches(owner,proof.Field,proof.Focus)||proof.Field.Area.IsEmpty||
           proof.Field.Area.Width<4||proof.Field.Area.Height<4)return null;
        var area=proof.Field.Area;
        if(!(area.Left>=before.Bounds.Left&&area.Top>=before.Bounds.Top&&
             area.Right<=before.Bounds.Right&&area.Bottom<=before.Bounds.Bottom))return null;
        return new(proof,before,text,scope.Reply??(string.IsNullOrWhiteSpace(proposal)?null:proposal));
    }

    // A predicted reply is valid only on the identical full post-entry
    // image. An unchanged screenshot alone cannot prove focus or text.
    internal bool Confirm(WindowContext current,Frame shown,Frame fresh,bool exact,bool masked)=>
        exact&&FormReview.Current(Proof.Owner,current,shown,fresh,masked);

    // A replacement editor can paint precisely the same pixels. Check
    // identity and value on both sides of the protected capture.
    internal async Task<Frame> ConfirmView(Func<Task<bool>> exact,Func<Task<Frame>> capture,
        Action guard,CancellationToken stop){
        async Task Check(){
            stop.ThrowIfCancellationRequested();
            guard();
            bool ready=await exact();
            stop.ThrowIfCancellationRequested();
            guard();
            if(!ready)throw new Handoff("Cannot confirm the original editor and exact text. Inspect the entry.");
        }
        await Check();
        var view=await capture();
        await Check();
        return view;
    }

    // Only changed pixels inside the field can request an early review.
    // This threshold is not proof of the requested text or of success.
    internal bool CanReview(WindowContext? owner,Frame? view,byte[][] images,bool masked){
        if(masked||owner!=Proof.Owner||view is not {Host:null}||images.Length==0||images[^1]!=view.Jpeg||
           view.Bounds!=Before.Bounds||view.ImageSize!=Before.ImageSize||view.Pid!=Before.Pid||
           view.Handle!=Before.Handle||ResultReview.SameFrame(Before,view))return false;
        using var first=new MemoryStream(Before.Jpeg,false);
        using var second=new MemoryStream(view.Jpeg,false);
        using var a=new Bitmap(first);
        using var b=new Bitmap(second);
        if(a.Size!=b.Size||a.Size!=view.ImageSize)return false;
        var box=Proof.Field.Area;
        var r=view.Bounds;
        double sx=(double)a.Width/r.Width,sy=(double)a.Height/r.Height;
        int left=(int)Math.Ceiling((box.Left-r.Left)*sx),top=(int)Math.Ceiling((box.Top-r.Top)*sy);
        int right=(int)((box.Right-r.Left)*sx),bottom=(int)((box.Bottom-r.Top)*sy);
        int count=0,step=Math.Max(1,Math.Min(right-left,bottom-top)/160);
        for(int y=top;y<bottom;y+=step)
        for(int x=left;x<right;x+=step){
            var p=a.GetPixel(x,y);var q=b.GetPixel(x,y);
            if(Math.Abs(p.R-q.R)+Math.Abs(p.G-q.G)+Math.Abs(p.B-q.B)>180&&++count>=12)return true;
        }
        return false;
    }
}

internal sealed partial class Desktop
{
    // After the model replies, re-read the same focused editor and the full
    // expected value. A visually similar replacement is not a match.
    internal async Task<bool> CheckEntryProof(EntryReview review,WindowContext owner){
        var proof=review.Proof;
        if(owner!=proof.Owner||AccessGate.Stuck(owner.Pid)||proof.Focus!=KeyFocus(owner.Window))return false;
        Guard(owner.Window);
        try{
            bool present=await Task.Run(()=>{
                var field=CheckElement(owner.Window,null);
                return proof.Matches(owner,field,proof.Focus)&&
                    ProbeEntry(field.RuntimeId,review.Literal,review.Literal.Length,true,insertion:proof.Native)==EntryStatus.Present&&
                    ProbeEntry(field.RuntimeId,null,0,false)==EntryStatus.Present;
            },stop).WaitAsync(TimeSpan.FromMilliseconds(800),stop);
            stop.ThrowIfCancellationRequested();
            Guard(owner.Window);
            return present&&owner.Valid&&proof.Focus==KeyFocus(owner.Window);
        }catch(Exception ex)when(ex is TimeoutException or Reobserve or ElementNotAvailableException or
            InvalidOperationException or COMException){return false;}
    }
}
