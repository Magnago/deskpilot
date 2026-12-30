using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace DeskPilot;

// A restriction for one explicit word substitution, never a source of input.
// More complex instructions still use the existing planner and edge checks.
internal sealed record WordRequest(string Source,string Replacement,int Occurrence)
{
    const RegexOptions Options=RegexOptions.IgnoreCase|RegexOptions.CultureInvariant|RegexOptions.NonBacktracking;
    static readonly Regex English=new(
        @"\A(?:please[ ,]+)?replace (?:only |just )?(?:the )?(?:(?<rank>first|second|third|last) occurrence of (?:the word )?|word )(?<before>\S+) with (?<after>\S+?)(?:[.,;] (?:keep|preserve) the rest(?: unchanged)?)?[.!]?\z",Options);
    static readonly Regex Portuguese=new(
        @"\A(?:por favor[ ,]+)?(?:troque|substitua|substituir) (?:apenas |somente |só )?(?:a )?(?:(?<rank>primeira|segunda|terceira|última|ultima) ocorr[eê]ncia (?:de |da palavra )|palavra )(?<before>\S+) por (?<after>\S+?)(?:[.,;] (?:mantenha|preserve) o resto(?: inalterado)?)?[.!]?\z",Options);
    static string? Literal(string value){
        if(value.Length>=3&&(value[0],value[^1]) is ('"','"') or ('\'','\'') or ('“','”') or ('‘','’') or ('«','»'))
            value=value[1..^1];
        return Desktop.Word(value)?value:null;
    }
    internal static WordRequest? Parse(string request){
        if(request.Length>512||request.Contains('\n')||request.Contains('\r'))return null;
        var text=string.Join(' ',request.Split(' ',StringSplitOptions.RemoveEmptyEntries));
        var match=English.Match(text);
        if(!match.Success)match=Portuguese.Match(text);
        if(!match.Success||Literal(match.Groups["before"].Value) is not {} source||
            Literal(match.Groups["after"].Value) is not {} target||source==target)return null;
        int number=match.Groups["rank"].Value.ToLowerInvariant() switch{
            "first" or "primeira"=>1,"second" or "segunda"=>2,"third" or "terceira"=>3,
            "last" or "última" or "ultima"=>-1,_=>0
        };
        return new(source,target,number);
    }

    // Use only the two literals in the user's instruction. Never quote the
    // contents of the editor, its selection or the rest of the document.
    internal string? Receipt(string request){
        if(Parse(request)!=this)return null;
        bool pt=Portuguese.IsMatch(string.Join(' ',request.Split(' ',StringSplitOptions.RemoveEmptyEntries)));
        var part=Occurrence switch{
            1=>pt?"a primeira ocorrência de ":"the first occurrence of ",
            2=>pt?"a segunda ocorrência de ":"the second occurrence of ",
            3=>pt?"a terceira ocorrência de ":"the third occurrence of ",
            -1=>pt?"a última ocorrência de ":"the last occurrence of ",
            _=>""
        };
        return pt?$"Substituí {part}“{Source}” por “{Replacement}”.":$"Replaced {part}“{Source}” with “{Replacement}”.";
    }

    internal bool MatchesInput(string? value)=>value==Replacement||value==Replacement+" ";
    internal bool Allows(VisualAction[] plan,bool submitted){
        if(FormReview.Passive(plan))return true;
        if(submitted)return false;
        for(int i=0;i<plan.Length;i++){
            var action=plan[i];
            if(action.Op=="type")return i==plan.Length-1&&MatchesInput(action.Value);
            if(action.Op=="key"){
                if(action.Value?.ToLowerInvariant() is not ("left" or "right" or "up" or "down" or "home" or "end"
                    or "ctrl+home" or "ctrl+end" or "ctrl+left" or "ctrl+right" or "shift+left" or "shift+right"
                    or "shift+home" or "shift+end" or "ctrl+shift+left" or "ctrl+shift+right"))return false;
            }else if(action.Op is not ("click" or "doubleClick" or "move" or "scroll" or "drag" or "zoom" or "see" or "wait"))return false;
        }
        return true;
    }
    // Canonical equivalence is used only for finding the requested source.
    // The UIA range, replacement and both surrounding strings remain exact.
    internal const string Unconfirmed="The word replacement could not be confirmed. Check the current selection and specify the exact occurrence if needed.";
    internal bool MatchesSelection(Desktop.WordRange range)=>Mismatch(range)==null&&range.TrimCount()==0;
    // Return a direction, never an offset, text snippet or ready-made action.
    internal string? Mismatch(Desktop.WordRange range){
        string source=Source.Normalize(NormalizationForm.FormC);
        string left,selected,right;
        try{
            left=range.Left.Normalize(NormalizationForm.FormC);
            selected=range.Selected.Normalize(NormalizationForm.FormC);
            right=range.Right.Normalize(NormalizationForm.FormC);
        }catch(ArgumentException){return "Unreadable text boundaries. No edit sent.";}
        string line=left+selected+right;
        int count=0,target=-1;
        for(int at=0;(at=line.IndexOf(source,at,StringComparison.Ordinal))>=0;at+=source.Length){
            if(!Desktop.WordRange.Whole(line.AsSpan(0,at),source,line.AsSpan(at+source.Length)))continue;
            count++;
            if(Occurrence<=0||count==Occurrence)target=at;
        }
        if(target<0)return "The requested whole-word occurrence is missing here. No edit sent.";
        if(Occurrence==0&&count!=1)return "Multiple whole-word matches. Ask which occurrence to change. No edit sent.";
        if(target==left.Length&&selected==source)return null;
        string where=target<left.Length?"earlier in this field":
            target>left.Length?"later in this field":"at this position with different selection boundaries";
        return "No edit sent. The requested standalone word is "+where+
            ". Exclude compound fragments and parts of grouped numbers. Inspect again and adjust the selection before typing.";
    }
}

internal sealed partial class Desktop
{
    // Private to this pending answer. Revalidate the native range after
    // inference, including content outside the visible viewport. No text
    // from the editor or digest is shared with the model or session hints.
    internal sealed class WordProof(WindowContext owner,nint focus,string id,WordRange before,string replacement)
    {
        readonly WordRequest? bound;
        internal WordProof(WindowContext owner,nint focus,string id,WordRange before,string replacement,WordRequest request)
            :this(owner,focus,id,before,replacement){
            if(focus!=0&&id.Length!=0&&replacement==request.Replacement&&request.MatchesSelection(before))bound=request;
        }
        // Call only on the first new observation after ConfirmWord re-read the
        // entire field. A receipt is a candidate for review, never an action.
        internal string? Review(string request,WindowContext? active,Frame? fresh,byte[][] images,bool restricted)=>
            !restricted&&active==owner&&fresh is {Host:null}&&fresh.Handle==owner.Window&&fresh.Pid==owner.Pid&&
            images.Length==1&&ReferenceEquals(images[0],fresh.Jpeg)?bound?.Receipt(request):null;
        internal WindowContext Owner=>owner;
        internal nint Focus=>focus;
        internal string Id=>id;
        readonly int caret=before.Left.Length+replacement.Length;
        readonly string tail=before.ValueTail;
        readonly byte[] digest=Hash(before.Left+replacement+before.Right);
        static byte[] Hash(string text)=>SHA256.HashData(MemoryMarshal.AsBytes(text.AsSpan()));
        internal bool Matches(WordRange? current)=>current!=null&&current.Selected.Length==0&&
            current.Left.Length==caret&&current.ValueTail==tail&&
            digest.AsSpan().SequenceEqual(Hash(current.Line));
    }
    internal WordProof? WordResult{get;private set;}
    internal static bool WordField(Field? target)=>target is {Edit:true,Address:false,Sensitive:false,Link:false,Button:false}
        &&target.RuntimeId.Length>0&&!target.RuntimeId.StartsWith("window:",StringComparison.Ordinal);
    internal static bool WordDrag(Field? source,Field? destination,WordRange? selected)=>
        WordField(source)&&WordField(destination)&&source!.RuntimeId==destination!.RuntimeId&&
        source.Identity==destination.Identity&&source.Area==destination.Area&&selected is {Selected.Length:0};
    // One editor per request. A second field may contain the same text.
    internal sealed class WordTarget
    {
        string? id;
        internal void Require(Field? field){
            if(!WordField(field))throw new Reobserve("Select in a verified document or text field only.");
            id??=field!.RuntimeId;
            if(id!=field!.RuntimeId)throw new Handoff("The selected word belongs to another field. Check the original editor.");
        }
    }
    readonly WordTarget wordTarget=new();
    async Task GuardWordPointer(VisualAction action,Field? source,Field? destination){
        wordTarget.Require(source);
        if(action.Op!="drag")return;
        // A drag begun on highlighted text can move the existing selection.
        // Check a collapsed caret in the same focused editor before gripping.
        WordRange? selected;
        try{
            selected=await Task.Run(()=>ReadSelection(source!.RuntimeId),stop).WaitAsync(TimeSpan.FromMilliseconds(500),stop);
        }catch(TimeoutException){throw new Reobserve("Cannot check the existing selection. No drag sent.");}
        if(!WordDrag(source,destination,selected))
            throw new Reobserve("Click to collapse the old selection before dragging within that field.");
    }
    internal async Task ConfirmWord(WordProof proof,WindowContext? owner,Point pointer){
        void Check(){
            if(owner!=proof.Owner||!proof.Owner.Valid||AccessGate.Stuck(proof.Owner.Pid)||
               KeyFocus(proof.Owner.Window)!=proof.Focus||Hidden.Length!=0)
                throw new Handoff("The edited field changed during review. Inspect the edit before continuing.");
            Guard(proof.Owner.Window);
            CheckPointer(pointer);
        }
        Check();
        try{
            var result=await Task.Run(()=>ReadSelection(proof.Id),stop).WaitAsync(TimeSpan.FromMilliseconds(800),stop);
            Check();
            if(!proof.Matches(result))throw new Handoff("Text or caret changed after typing. Check the original field.");
        }catch(Exception e)when(e is TimeoutException or Reobserve){
            throw new Handoff("Unable to verify the edit in its original field. Inspect the current text.");
        }
    }
}
