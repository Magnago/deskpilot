using System.Text.RegularExpressions;

namespace DeskPilot;

// A request outside this small grammar still
// goes through the normal planner. This never authorizes typing or navigation.
internal static class EntryScope
{
    const RegexOptions Options=RegexOptions.IgnoreCase|RegexOptions.CultureInvariant|RegexOptions.NonBacktracking;
    static readonly Regex Opening=new(
        @"^(?:(?:please|por favor) )?(?:copy|transcribe|type|enter|copie|transcreva|digite)" +
        @"(?: (?:exactly|only|just|verbatim|exatamente|apenas|somente))?" +
        @"(?: (?:the |a |o )?(?:words|line|text|phrase|following|texto|frase|linha))?$",Options);
    // Preparing a string alone is ambiguous. Require a field, an explicit
    // prohibition on submitting, and a closed acknowledgement as well.
    static readonly Regex Prepare=new(
        @"^(?:please |por favor )?(?:prepare|draft|stage) (?:(?:a|the) (?:query|search query|search term|subject|title|text|message)|(?:a|o) (?:busca|consulta|pesquisa|assunto|título|titulo|texto|mensagem))$",Options);
    static readonly Regex NoSubmit=new(
        @"^(?:(?:no|do not|never) (?:submit|send)(?: or (?:browse|navigate|press enter))?|(?:não|nao|sem) (?:enviar|envie)(?: nem (?:navegar|navegue|pressionar enter))?)$",Options);
    static readonly Regex Target=new(
        @"^(?:here|aqui|(?:into|in|to) (?:the |this )?(?:already )?(?:(?:focused|active|blank|empty|current|text|practice|input) )*(?:field|box|editor)" +
        @"|(?:no|na|neste|nesta) (?:campo|caixa|editor)(?: de texto)?(?: (?:em foco|ativo|ativa|atual|vazio|vazia|selecionado|selecionada))*)$",Options);
    // A prohibition on additional actions is not an additional action.
    static readonly Regex Constraint=new(
        @"^(?:just type|only type|without quotes|no quotes(?: or clicks)?|sem aspas(?: nem cliques)?|apenas digite|somente digite|" +
        @"(?:no|do not|never) (?:click|submit|send|press enter)|(?:não|nao|sem) (?:clique|clicar|envie|enviar|pressione enter))$",Options);
    static readonly Regex Receipt=new(
        @"^(?:(?:after (?:checking|verifying)(?: the result)?|depois de (?:conferir|verificar)(?: o resultado)?) )?" +
        @"(?:(?:check|verify) the (?:text|entry|result) and |(?:confira|verifique) (?:o texto|a entrada|o resultado) e )?" +
        @"(?:(?:answer|reply|say) (?:only )?(?:with )?|(?:responda|diga) (?:apenas |somente )?(?:com )?)" +
        @"(?<reply>ok|done|ready|finished|typed|pronto|feito|concluído|concluido|digitado)$",Options);

    internal static bool Matches(string? required,VisualAction[] plan)=>
        required==null||plan.Where(a=>a.Op=="type").ToArray() switch{
            []=>true,
            [{Value:{} value}]=>value==required,
            _=>false
        };

    internal static string? Literal(string goal)=>Parse(goal)?.Text;
    // A focused, no-submit transcription may only narrow the operations
    // allowed elsewhere. A conditional suffix still has its own guards.
    internal sealed record Request(string Text,string? Reply,bool FocusedOnly)
    {
        internal bool Allows(VisualAction[] plan,bool entered,bool returning)=>
            !FocusedOnly||FormReview.Passive(plan)||!entered&&
            plan is [{Op:"type",Value:{} value}]&&(returning||value==Text);
    }
    // A planner may answer after a rejected batch as if it had run. Ask
    // for a correction in context. A repeated premature receipt can
    // qualify for one last isolated decision before any dispatch.
    internal sealed class ReceiptGuard {
        internal const string Unconfirmed="The requested entry was not confirmed. Inspect the original field.";
        bool reminded;
        int refused,early;
        bool misplacedCaret,earlyReceipt,checkedRetry,reviewDue;
        // Only a rejected caret move followed by the exact requested text
        // can qualify. A refusal or an explanation never selects this path.
        internal void RejectedPlan(int round,bool attempted,VisualAction[] plan,Request? request){
            misplacedCaret=round==1&&!attempted&&request is {FocusedOnly:true,Reply:not null}&&
                plan is [{Op:"key",Value:"home" or "end"},{Op:"type",Value:{} literal}]&&literal==request.Text;
            Rejected(round,attempted);
        }
        internal string? BeforeReply(bool entered,bool attempted,int round,VisualAction reply,Request? request){
            bool receipt=request is {FocusedOnly:true,Reply:{} expected}&&
                reply is {Op:"done",Value:{} answer}&&
                string.Equals(answer.Trim().TrimEnd('.'),expected,StringComparison.OrdinalIgnoreCase);
            if(checkedRetry&&!entered&&!attempted&&round==3&&receipt){
                checkedRetry=false;
                reviewDue=true;
                early=round;
                return "Two replies arrived before any input. Verify the current view and the original request. No commands ran. Report an obstacle if the entry cannot be made safely.";
            }
            checkedRetry=false;
            string? cue=BeforeAnswer(entered,attempted,round);
            earlyReceipt=cue!=null&&misplacedCaret&&round==2&&receipt;
            return cue;
        }
        // Only the immediately following decision, with fresh local proof.
        // The planner's original conversation remains available for review.
        internal bool TakeReview(int round,bool unchanged,bool attempted,bool restricted){
            bool safe=unchanged&&!attempted&&!restricted&&refused==1;
            checkedRetry=earlyReceipt&&early==2&&round==3&&safe;
            earlyReceipt=false;
            if(!reviewDue)return false;
            reviewDue=false;
            if(!safe||early!=3||round!=4)throw new Handoff(Unconfirmed);
            return true;
        }
        internal void Rejected(int round,bool attempted){
            if(!attempted&&!reminded)refused=round;
        }
        // Only report events the executor observed. Never echo rejected text
        // or claim that a planner proposal changed the focused field.
        internal object? Feedback(bool checkedOrigin,bool attempted,bool restricted){
            if(!checkedOrigin||attempted||restricted||refused==0&&early==0)return null;
            return new{
                rejectedPlanAt=refused==0?(int?)null:refused,
                withheldReplyAt=early==0?(int?)null:early,
                typingAttempts=0,keysSent=0,originalFieldAndCaretUnchanged=true,
                result="The controller discarded the indicated decisions BEFORE execution. None of your earlier typing suggestions ran. The editor still matches the original observation. Make a fresh decision based on this view. If the destination is safe, the requested entry is still needed. Otherwise explain the obstacle."
            };
        }
        // The reply is conditional even after the model tried to answer early.
        internal object? Pending(Request? request,bool attempted,bool restricted)=>
            attempted||restricted||request is not {FocusedOnly:true,Reply:not null}?null:new{
                status=reminded?"Still pending. Earlier answer rejected. No keys were sent.":"Pending. No keys sent.",
                next="Check the current image. If the focused editor and current caret are safe, return the single type command below as a JSON array. Preserve all existing text. No other action. The requested answer is only for AFTER verification. If unsafe, report the obstacle.",
                command=new[]{new{op="type",value=request.Text}}
            };
        internal string? BeforeAnswer(bool entered,bool attempted,int round=0){
            if(entered)return null;
            if(attempted||reminded)throw new Handoff(Unconfirmed);
            reminded=true;early=round;
            return "No typing command has been executed. Check the focused field again. If safe, use only one type command with the exact requested text at the existing caret. Do not click, move the caret, erase or submit. Otherwise report the obstacle.";
        }
    }
    internal static Request? Parse(string goal){
        if(goal.Length is <5 or >640)return null;
        int start=goal.IndexOfAny(['\'','"','“','‘','«']);
        if(start<1)return null;
        char close=goal[start] switch{'“'=>'”','‘'=>'’','«'=>'»',var c=>c};
        int end=goal.IndexOf(close,start+1);
        if(end<0)return null;
        string text=goal[(start+1)..end];
        if(!EntryReview.Plain(text)||!InputRules.Literal(text))return null;
        string Clean(string part)=>Regex.Replace(part.Trim(),@"\s+"," ");
        string opening=Clean(goal[..start].TrimEnd(' ',':',','));
        bool prepare=Prepare.IsMatch(opening);
        if(!prepare&&!Opening.IsMatch(opening))return null;
        bool target=false,noSubmit=false,focused=false;
        string? reply=null;
        foreach(string part in goal[(end+1)..].Split(['.',',',';','!','\r','\n'],
            StringSplitOptions.TrimEntries|StringSplitOptions.RemoveEmptyEntries)){
            string clause=Clean(part);
            if(reply!=null)return null;
            var receipt=Receipt.Match(clause);
            if(receipt.Success){reply=receipt.Groups["reply"].Value;continue;}
            if(NoSubmit.IsMatch(clause)){noSubmit=true;continue;}
            if(Constraint.IsMatch(clause)){
                focused|=InputRules.Has(clause,"click|clicks|cliques|clique|clicar");
                continue;
            }
            foreach(string prefix in new[]{"without quotes ","sem aspas "})
                if(clause.StartsWith(prefix,StringComparison.OrdinalIgnoreCase))clause=clause[prefix.Length..];
            if(target||!Target.IsMatch(clause))return null;
            target=true;
            focused|=InputRules.Has(clause,"focused|em foco|here|aqui");
        }
        if(prepare&&(!target||!noSubmit||reply==null))return null;
        return new(text,reply,focused&&noSubmit&&reply!=null);
    }
}

// A prediction may be presented only once. The same editor and the read-only
// constraint must survive a request for another view, a wait or a correction.
internal sealed class EntryCheck(EntryReview binding)
{
    internal EntryReview Binding=>binding;
    int observations;
    long start;
    int transition;
    // This guard permits observation only. Count the first post-entry
    // observation against the hand transition, with no credit on later turns.
    internal void BeginTransition(long sentAt,int duration){
        if(observations!=0||transition!=0)throw new InvalidOperationException("Duplicate entry transition.");
        start=binding.Proof.DeliveredAt is {} delivered&&delivered<=sentAt?delivered:sentAt;
        transition=duration;
    }
    internal int Remaining(long now)=>observations==1?InputPacing.Remaining(0,transition,now-start):0;
    internal async Task Settle(CancellationToken stop){
        stop.ThrowIfCancellationRequested();
        int left=Remaining(Environment.TickCount64);
        if(left>0)await Task.Delay(left,stop);
        transition=0;
    }
    internal bool Begin(WindowContext? active){
        if(active!=binding.Proof.Owner||++observations>4)
            throw new Handoff("The original entry could not be confirmed. Check it without typing again.");
        return observations==1&&binding.Proposal!=null;
    }
    internal void RequirePassive(VisualAction[] actions){
        if(!FormReview.Passive(actions))
            throw new Handoff("No further input during text review. Inspect the existing entry.");
    }
}
