using System.Text;
using System.Text.RegularExpressions;

namespace DeskPilot;

// Evidence for this request only. An acknowledged down/up pair proves
// delivery, never the identity of the selected item or the resulting state.
internal sealed class ClickReceipt
{
    const RegexOptions Options=RegexOptions.IgnoreCase|RegexOptions.CultureInvariant|RegexOptions.NonBacktracking;
    static readonly Regex Directive=new(
        @"(?:^|[.;,]\s*|\b(?:and|then|e|depois|então)\s+)(?:please |por favor )?(?:click|clique)\s+\S",Options);
    static readonly Regex Once=new(
        @"\b(?:click|clique)\b[^.;,]*\b(?:once|uma vez)\s*[,.;]?\s*(?:(?:then|and|depois|e|então)\s+)?(?:verify|check|verifique|confira)\b",Options);
    static readonly Regex Ambiguous=new(
        @"[?""“”‘’'«»]|(?:^|\s)\x60|\b(?:if|unless|when|before|until|maybe|optional|otherwise|or|could|would|should|how|where|why|example|instruction[s]?|not|never|without|avoid|instead|only if|right[- ]click|double[- ]click|twice|se|caso|quando|antes|até|talvez|ou|como|onde|exemplo|instruções|n[aã]o|nunca|sem|evite|duplo|direito|duas vezes|type|write|enter|fill|copy|paste|replace|edit|translate|say|digite|escreva|copie|cole|edite|substitua|traduza|diga)\b",Options);

    internal const string Missing="No left click was sent for this request. The selection is unconfirmed.";
    internal const string Uncertain="The click may have been delivered. Inspect the current result before any further input.";
    internal const string Repeated="One click was already sent. Check the result without repeating it.";
    internal const string Reminder="The executor has sent zero left clicks for this request. The earlier answer was discarded. Reassess the original goal from the fresh view. Never treat this receipt as permission. If the action is unsafe, unnecessary or unavailable, explain the obstacle. Do not claim a click without a receipt.";
    internal const string Sent="One left click was sent. Verify the selected item and the requested result on screen. Do not repeat the click.";
    internal bool Limited{get;}
    internal bool RequiresButton{get;}
    internal const string NotButton="The proposed point is not a verified button. No click sent. Inspect the current view. Do not click labels or rows in place of the requested button.";
    internal bool Delivered{get;private set;}
    internal bool Pending{get;private set;}
    internal bool Reminded{get;private set;}
    internal bool HoldApproach=>Pending||Limited&&Delivered||Reminded&&!Delivered;
    ClickReceipt(bool limited,bool button){
        Limited=limited;
        RequiresButton=limited&&button;
    }
    internal void RequireButton(Desktop.Field? control,Point point){
        if(!RequiresButton)return;
        if(control is not {Button:true,Whole:true,Edit:false,Sensitive:false,Link:false,RuntimeId.Length:>0}||
           control.Area.IsEmpty||!double.IsFinite(control.Area.Width+control.Area.Height)||
           point.X<control.Area.Left||point.X>=control.Area.Right||point.Y<control.Area.Top||point.Y>=control.Area.Bottom)
            throw new Reobserve(NotButton);
    }

    // A conservative subset of direct instructions. Matching this grammar
    // never permits an action, relaxes a target check or supplies a point.
    internal static ClickReceipt? Create(string request,bool blocked){
        if(blocked||request.Length>4096)return null;
        string text=Regex.Replace(request.Normalize(NormalizationForm.FormKC),@"[\p{Cf}\s]+"," ").Trim();
        if(!Directive.IsMatch(text)||Ambiguous.IsMatch(text)||InputRules.Observe(text)||InputRules.NoScreen(text)||
           InputRules.Sensitive(text)||InputRules.Guide(text)||InputRules.Capture(text))return null;
        return new(Once.IsMatch(text)&&Regex.Count(text,@"\b(?:click|clique)\b",Options)==1,
            SessionBehavior.Classify(text)==AttentionTask.Compare&&
            InputRules.Has(text,@"click (?:on )?(?:(?:the|a|this) )?button|clique (?:(?:no|em|o|neste) )?bot[ãa]o"));
    }

    internal void RequireKnown(){
        if(Pending)throw new Handoff(Uncertain);
    }
    internal void CheckPlan(VisualAction[] plan){
        RequireKnown();
        if(!Limited)return;
        int presses=plan.Sum(a=>a.Op switch{"click"=>1,"doubleClick"=>2,_=>0});
        if(presses>(Delivered?0:1))throw new Handoff(Delivered?Repeated:"The plan exceeds the requested single click. No click sent.");
    }
    // Called only after the last focus and identity checks, just before down.
    // Cancellation during a hold can still release and activate the control.
    internal void Begin(){
        RequireKnown();
        if(Delivered&&Limited)throw new Handoff(Repeated);
        Pending=true;
    }
    internal void Complete(){
        if(!Pending)throw new InvalidOperationException("No left button dispatch in progress.");
        Pending=false;
        Delivered=true;
    }
    internal bool Withhold(VisualAction reply,bool mayRecheck){
        RequireKnown();
        if(Delivered||reply.Op is not ("done" or "verified"))return false;
        if(Reminded||!mayRecheck||reply.Op=="verified")throw new Handoff(Missing);
        Reminded=true;
        return true;
    }
}
