using System.Runtime.InteropServices;
using System.Windows.Automation;
using System.Windows.Automation.Text;

namespace DeskPilot;

internal sealed partial class Desktop
{
    // This is a restriction on a future explicit plan, never permission to
    // type. It cannot outlive this request's Desktop or supply text to a model.
    PausedEdit? resumeBoundary;
    internal enum CaretState { Unfocused, Changed, Unknown, Elsewhere, AtEnd }

    static bool Intact(PausedEdit work,string value)=>work.Sent==0?value.Length==0:
        CompareEntry(work.Command,work.Sent,value) is Continuation.ExactPrefix or Continuation.Complete;
    static CaretState InspectCaret(PausedEdit work){
        try{
            var el=AutomationElement.FocusedElement;
            if(el==null||string.Join(".",el.GetRuntimeId()??[])!=work.Editor.RuntimeId)
                return CaretState.Unfocused;
            var info=el.Current;
            if(!work.Matches(info)||!info.IsEnabled)return CaretState.Changed;
            if(work.Insertion is {} guard){
                var result=guard.Position(el,work.Command,work.Sent);
                if(!el.Current.HasKeyboardFocus||!el.Current.IsEnabled||el.Current.IsPassword||
                   string.Join(".",AutomationElement.FocusedElement?.GetRuntimeId()??[])!=work.Editor.RuntimeId)
                    return CaretState.Changed;
                return result;
            }
            if(!el.TryGetCurrentPattern(ValuePattern.Pattern,out var value)||value is not ValuePattern text||
               text.Current.IsReadOnly||!Intact(work,text.Current.Value))
                return CaretState.Changed;
            // Empty edits may expose no text range at all. A focused,
            // writable empty value has exactly one possible insertion point.
            if(work.Sent==0)return el.Current.HasKeyboardFocus&&el.Current.IsEnabled&&
                !el.Current.IsPassword&&text.Current.Value.Length==0?CaretState.AtEnd:CaretState.Changed;
            if(!el.TryGetCurrentPattern(TextPattern.Pattern,out var raw)||raw is not TextPattern pattern)
                return CaretState.Unknown;
            var selection=pattern.GetSelection();
            if(selection.Length!=1)return CaretState.Unknown;
            var range=selection[0];
            var all=pattern.DocumentRange;
            if(all.GetText(work.Sent+1)!=work.Command[..work.Sent])return CaretState.Unknown;
            // Browsers can expose different UIA nodes for a caret at the
            // end of a text run and the end of its enclosing document.
            // Compare the actual ranges on both sides of the selection.
            var left=all.Clone();
            var right=all.Clone();
            left.MoveEndpointByRange(TextPatternRangeEndpoint.End,range,TextPatternRangeEndpoint.Start);
            right.MoveEndpointByRange(TextPatternRangeEndpoint.Start,range,TextPatternRangeEndpoint.End);
            bool end=range.GetText(1).Length==0&&right.GetText(1).Length==0&&left.GetText(work.Sent+1)==work.Command[..work.Sent];
            if(!el.Current.HasKeyboardFocus||!el.Current.IsEnabled||el.Current.IsPassword||
               string.Join(".",AutomationElement.FocusedElement?.GetRuntimeId()??[])!=work.Editor.RuntimeId||
               !Intact(work,text.Current.Value))
                return CaretState.Changed;
            return end?CaretState.AtEnd:CaretState.Elsewhere;
        }catch(Exception e)when(e is InvalidOperationException or ElementNotAvailableException or COMException){
            return CaretState.Unknown;
        }
    }

    async Task<CaretState> ResumeCaret(WindowContext ctx,PausedEdit work){
        if(ctx!=work.Owner||!ctx.Valid||AccessGate.Stuck(ctx.Pid))return CaretState.Changed;
        Guard(ctx.Window);
        var pointer=Cursor.Position;
        var focus=KeyFocus(ctx.Window);
        long begin=InteractionTiming.Now;
        try{
            var state=await Task.Run(()=>InspectCaret(work),stop).WaitAsync(TimeSpan.FromMilliseconds(400),stop);
            Guard(ctx.Window);
            if(pointer!=Cursor.Position)throw new OperatorIntervention("Pointer moved during caret verification.");
            return ctx.Valid&&KeyFocus(ctx.Window)==focus?state:CaretState.Changed;
        }catch(TimeoutException){return CaretState.Unknown;}
        finally{Metrics.Record("resume-check",begin);}
    }

    internal static bool FollowsPrefix(string command,int count,string? suffix)=>
        count>0&&count<command.Length&&!char.IsHighSurrogate(command[count-1])&&
        suffix!=null&&command.AsSpan(count).SequenceEqual(suffix);

    internal bool PlannedSuffix(VisualAction? next)=>next is {Op:"type"}&&
        resumeBoundary is {ExactAtReview:true} work&&FollowsPrefix(work.Command,work.Sent,next.Value);

    internal async Task<bool> RedundantEnd(WindowContext owner,VisualAction action,VisualAction? following){
        if(resumeBoundary is not {} work||action.Op!="key"||
           !string.Equals(action.Value,"end",StringComparison.OrdinalIgnoreCase)||
           following?.Op!="type"||!FollowsPrefix(work.Command,work.Sent,following.Value))return false;
        // Only omit a redundant End. Do not invent or repeat any input.
        return await ResumeCaret(owner,work)==CaretState.AtEnd;
    }

    async Task<WordRange?> GuardResumedText(WindowContext ctx,Field field,string value){
        if(resumeBoundary is not {} work)return null;
        bool suffix=work.Sent==0?value==work.Command:FollowsPrefix(work.Command,work.Sent,value);
        bool same=ctx==work.Owner&&work.Editor.RuntimeId==field.RuntimeId;
        if(!same&&!suffix&&value!=work.Command)return null;
        if(!same)throw new Reobserve("Wrong field for the interrupted entry. Inspect the original field before continuing.");
        if(!suffix&&work.Sent==0)throw new Reobserve("The original field cleared. Do not append a partial entry.");
        if(!suffix)throw new Reobserve("That would change the interrupted entry. Check the existing prefix and type only the exact remaining suffix.");
        var state=await ResumeCaret(ctx,work);
        if(state==CaretState.Elsewhere)throw new Reobserve("The caret is not after the retained prefix. Check the selection and use End before the suffix.");
        if(state!=CaretState.AtEnd)throw new Reobserve("The interrupted field, prefix or caret could not be confirmed. Do not type over it.");
        return new(work.Command[..work.Sent],"","");
    }
}
