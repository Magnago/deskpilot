using System.Runtime.InteropServices;
using System.Windows.Automation;
using Range=DeskPilot.Desktop.WordRange;

namespace DeskPilot;

// One post-transfer review in the original window. A proposal is only
// wording for the planner to check. It never authorizes a shortcut.
internal sealed class TextReview
{
    internal const string Offer="Only if this entire request is one plain text transfer between visible fields, include a short provisional reply in the user's language in proposal on the last ctrl+v key. Do not quote either field. Only for a single batch of ctrl+c or ctrl+x, one click to change fields, optionally home, end or ctrl+a, then ctrl+v. Omit for further actions, uncertain targets or formatting.";
    internal const string ReviewWithoutDraft="Check both visible fields against the request and transfer receipts. Return done with the observed result or explain uncertainty. Observe only. Never repeat the transfer.";
    internal string Guidance(string? draft)=>draft==null?ReviewWithoutDraft:Review;
    internal const string Review="Check both visible fields and all parts of the goal against the new view and checked transfer receipts. Verify the provisional reply only if correct. Otherwise explain uncertainty using done. Observe only. Never repeat the transfer.";
    internal static bool Eligible(string goal,bool restricted)=>!restricted&&goal.Length<=512&&
        InputRules.Has(goal,@"copy|cut|copie|recorte|copiar|recortar")&&
        InputRules.Has(goal,@"select(ed|ion)|selecionad[oa]s?|seleção")&&
        InputRules.Has(goal,@"paste|cole|colar|ctrl\+v")&&
        !InputRules.Observe(goal)&&!InputRules.NoScreen(goal)&&
        !InputRules.Has(goal,@"(?:and|then|also|e|depois|também)\s+(?:then\s+)?(?:send|submit|press(?!\s+(?:shift\s*\+\s*)?tab\b)|save|open|type|copy|cut|click|format|write|translate|envie|clique|pressione(?!\s+(?:shift\s*\+\s*)?tab\b)|salve|abra|digite|copie|recorte|formate|traduza)\w*|file|folder|screenshot|image|arquivo|pasta|imagem");

    internal static bool Batch(VisualAction[] actions){
        static bool Key(VisualAction a,params string[] keys)=>a.Op=="key"&&keys.Contains(a.Value?.ToLowerInvariant());
        return actions.Length is 3 or 4&&Key(actions[0],"ctrl+c","ctrl+x")&&
            (actions[1] is {Op:"click",ReadAhead:false}||Key(actions[1],"tab","shift+tab"))&&
            (actions.Length==3||Key(actions[2],"end","home","ctrl+a"))&&Key(actions[^1],"ctrl+v");
    }

    // No clipboard data, UIA references or readable field text are saved.
    internal sealed class Result(string key,Transfer.TextSignature payload,Range value)
    {
        internal readonly string Key=key;
        internal readonly Transfer.TextSignature Payload=payload;
        readonly Transfer.TextSignature text=new(value.Line);
        readonly string tail=value.ValueTail;
        readonly int caret=value.Left.Length;
        internal bool MatchesSource(string? current)=>current!=null&&current.Length==text.Length+tail.Length&&
            current.EndsWith(tail,StringComparison.Ordinal)&&text.Matches(current.AsSpan(0,text.Length));
        internal bool MatchesDestination(Range? current)=>current!=null&&current.Selected.Length==0&&
            current.Left.Length==caret&&current.ValueTail==tail&&text.Matches(current.Line);
    }
    internal sealed record Site(WindowContext Owner,Desktop.Field Field,nint Focus,Result Evidence)
    {
        internal bool Visible(Frame view){
            var a=Field.Area;
            return Focus!=0&&Desktop.WordField(Field)&&Field.PlainEdit&&Field.Text==null&&
                !a.IsEmpty&&a.Width>=4&&a.Height>=4&&a.Left>=view.Bounds.Left&&a.Top>=view.Bounds.Top&&
                a.Right<=view.Bounds.Right&&a.Bottom<=view.Bounds.Bottom;
        }
    }
    internal readonly Site Source,Destination;
    readonly string? proposal;
    readonly Frame before;
    TextReview(Site source,Site destination,Frame initial,string? reply){
        Source=source;Destination=destination;before=initial;proposal=reply;
    }
    internal static TextReview? Bind(VisualAction[] plan,string? proposal,Site? source,Site? target,Frame? before,bool restricted){
        // A missing draft means the planner must supply wording later. All
        // evidence and review requirements apply even without that draft.
        if(restricted||proposal!=null&&string.IsNullOrWhiteSpace(proposal)||!Batch(plan)||before is not {Host:null}||
           source==null||target==null||source.Owner!=target.Owner||source.Owner.Window!=before.Handle||
           source.Owner.Pid!=before.Pid||!source.Visible(before)||!target.Visible(before)||
           source.Field.RuntimeId==target.Field.RuntimeId||source.Field.Area.IntersectsWith(target.Field.Area)||
           source.Evidence.Key!=plan[0].Value?.ToLowerInvariant()||target.Evidence.Key!="ctrl+v"||
           source.Evidence.Payload!=target.Evidence.Payload)return null;
        return new(source,target,before,proposal);
    }
    internal string? Draft(WindowContext? owner,Frame? shown,byte[][] images,bool restricted)=>
        !restricted&&owner==Source.Owner&&shown is {Host:null}&&shown.Handle==before.Handle&&shown.Pid==before.Pid&&
        shown.Bounds==before.Bounds&&shown.ImageSize==before.ImageSize&&images.Length==1&&images[0]==shown.Jpeg&&
        !ResultReview.SameFrame(before,shown)&&!InputPacing.EmptyViewport(shown)?proposal:null;

    internal void Require(string? source,Range? destination){
        if(!Source.Evidence.MatchesSource(source)||!Destination.Evidence.MatchesDestination(destination))
            throw new Handoff("The transferred text, surrounding content or caret changed. Inspect both fields. No retry sent.");
    }
    internal async Task<Frame> CheckView(Func<Task> read,Func<Task<Frame>> capture,Frame shown,CancellationToken stop){
        stop.ThrowIfCancellationRequested();
        await read();
        stop.ThrowIfCancellationRequested();
        var fresh=await capture();
        stop.ThrowIfCancellationRequested();
        if(!ResultReview.SameFrame(shown,fresh))throw new Handoff("The transfer view changed. Check both fields.");
        await read();
        stop.ThrowIfCancellationRequested();
        return fresh;
    }
}

internal sealed partial class Desktop
{
    internal TextReview.Site? LastTransferSite{get;private set;}
    internal static string? ReadTransferSource(AutomationElement node,Field expected){
        var info=node.Current;
        if(info.IsPassword||!info.IsEnabled||info.ControlType!=ControlType.Edit||
           string.Join(".",node.GetRuntimeId()??[])!=expected.RuntimeId||info.BoundingRectangle!=expected.Area||
           HashCode.Combine(info.ControlType.Id,info.Name??"",info.AutomationId,info.BoundingRectangle)!=expected.Identity||
           !node.TryGetCurrentPattern(ValuePattern.Pattern,out var raw)||raw is not ValuePattern value)return null;
        return value.Current.Value;
    }
    internal async Task ConfirmTransfer(TextReview proof,WindowContext? owner,Point pointer){
        void GuardTransfer(){
            stop.ThrowIfCancellationRequested();
            if(owner!=proof.Source.Owner||!proof.Source.Owner.Valid||Hidden.Length!=0||AccessGate.Stuck(owner.Pid)||
               KeyFocus(owner.Window)!=proof.Destination.Focus)
                throw new Handoff("The transfer window or focus changed. Inspect both fields.");
            Guard(owner.Window);
            CheckPointer(pointer);
            Transfers.CheckCopy();
        }
        GuardTransfer();
        try{
            await Task.Run(()=>{
                var source=proof.Source.Field;
                var box=source.Area;
                var node=AutomationElement.FromPoint(new(box.Left+box.Width/2,box.Top+box.Height/2));
                if(node==null||node.Current.IsOffscreen||CheckElement(proof.Source.Owner.Window,null)!=proof.Destination.Field)
                    throw new Handoff("The transfer fields changed. Inspect the current result.");
                proof.Require(ReadTransferSource(node,source),ReadSelection(proof.Destination.Field.RuntimeId,true));
            },stop).WaitAsync(TimeSpan.FromMilliseconds(600),stop);
        }catch(Exception ex)when(ex is COMException or ElementNotAvailableException or InvalidOperationException or TimeoutException or Reobserve){
            throw new Handoff("Cannot confirm the two transfer fields. Inspect the result without pasting again.");
        }
        GuardTransfer();
    }
}
