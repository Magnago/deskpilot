using System.Runtime.InteropServices;
using System.Windows.Automation;

namespace DeskPilot;

internal sealed partial class Desktop
{
    // A single interrupted dispatch, private to this request. Keep the typed
    // command locally to restrict recovery. Never copy it into scene memory,
    // logs or model hints. No guessed suffix and no implicit keyboard input.
    sealed class PausedEdit(WindowContext owner,Field editor,string command,int sent,Point pointer,NativeInsertion? insertion=null)
    {
        internal readonly WindowContext Owner=owner;
        internal readonly Field Editor=editor;
        internal readonly string Command=command;
        internal readonly int Sent=sent;
        internal readonly Point Pointer=pointer;
        internal readonly NativeInsertion? Insertion=insertion;
        internal bool ExactAtReview;
        internal bool Matches(System.Windows.Automation.AutomationElement.AutomationElementInformation info)=>
            !info.IsPassword&&!info.IsOffscreen&&
            info.ControlType==(Insertion?.Document==true?ControlType.Document:ControlType.Edit)&&
            info.BoundingRectangle==Editor.Area&&
            HashCode.Combine(info.ControlType.Id,info.Name??"",info.AutomationId,info.BoundingRectangle)==Editor.Identity;
    }
    PausedEdit? pausedEdit;
    internal enum Continuation { Unknown, Disabled, Different, Cleared, Shorter, Additional, ExactPrefix, Complete }

    internal static Continuation CompareEntry(string command,int sent,string actual){
        if(sent<=0||sent>command.Length||char.IsHighSurrogate(command[sent-1]))return Continuation.Different;
        if(actual.Length==0)return Continuation.Cleared;
        if(char.IsHighSurrogate(actual[^1]))return Continuation.Different;
        var prefix=command.AsSpan(0,sent);
        if(actual.Length!=sent){
            if(prefix.StartsWith(actual.AsSpan(),StringComparison.Ordinal))return Continuation.Shorter;
            if(actual.AsSpan().StartsWith(prefix,StringComparison.Ordinal))return Continuation.Additional;
            return Continuation.Different;
        }
        if(!prefix.SequenceEqual(actual.AsSpan()))return Continuation.Different;
        return sent==command.Length?Continuation.Complete:Continuation.ExactPrefix;
    }
    static Continuation InspectPaused(PausedEdit work,Point point,out int retained,bool inspectDisabled=false){
        retained=0;
        try{
            var element=AutomationElement.FromPoint(new System.Windows.Point(point.X,point.Y));
            if(element==null||string.Join(".",element.GetRuntimeId()??[])!=work.Editor.RuntimeId)
                return Continuation.Unknown;
            var info=element.Current;
            if(!work.Matches(info))return Continuation.Unknown;
            if(!info.IsEnabled){
                // Read only the original nonsensitive edit. Some applications
                // do not expose disabled values. Those keep the normal wait.
                try{
                    if(inspectDisabled&&element.TryGetCurrentPattern(ValuePattern.Pattern,out var paused)&&
                       paused is ValuePattern inactive&&CompareEntry(work.Command,work.Sent,inactive.Current.Value)==Continuation.ExactPrefix)
                        retained=work.Sent;
                }catch(Exception ex)when(ex is InvalidOperationException or COMException){
                    return Continuation.Disabled;
                }
                return Continuation.Disabled;
            }
            if(work.Insertion!=null)return work.Insertion.Review(element,work.Command,work.Sent,out retained);
            if(!element.TryGetCurrentPattern(ValuePattern.Pattern,out var raw)||raw is not ValuePattern value||
               value.Current.IsReadOnly)return Continuation.Unknown;
            var actual=value.Current.Value;
            retained=actual.Length;
            return CompareEntry(work.Command,work.Sent,actual);
        }catch(Exception e)when(e is InvalidOperationException or ElementNotAvailableException or COMException){
            return Continuation.Unknown;
        }
    }
    internal static string ReturnAdvice(string command,int sent,CaretState position){
        string route=position switch{
            CaretState.AtEnd=>"The field retained focus and the caret is at its end. If visually confirmed, type just the missing suffix directly.",
            CaretState.Elsewhere=>"The field is focused but the insertion point changed. Check the selection, use End and type just the missing suffix.",
            _=>"Recheck the field visually. Restore focus if needed, check the insertion point and type just the missing suffix. Use End if uncertain."
        };
        return $"The same field is enabled with exactly the first {sent} units intact. "+
            (command[sent]==' '?"The missing suffix starts with a space. ":"")+
            route+" Verify the entire entry.";
    }
    long? conditionalDeadline;
    internal bool AwaitingEditor=>conditionalDeadline.HasValue;
    internal async Task<string?> ReviewPausedEntry(WindowContext ctx,bool early=false){
        var work=pausedEdit;pausedEdit=null;
        if(work==null)return null;
        conditionalDeadline=null;
        return await InspectEntry(ctx,work,Environment.TickCount64+3000,early&&Web(ctx)&&
            !work.Editor.Address&&!work.Editor.Sensitive&&work.Sent>0&&work.Sent<work.Command.Length);
    }
    async Task<string?> InspectEntry(WindowContext ctx,PausedEdit work,long deadline,bool early){

        // Even an unreadable or changed field cannot grant a fresh entry.
        resumeBoundary=work;
        if(work.Owner!=ctx||!ctx.Valid)return null;
        var region=work.Editor.Area;
        if(region.IsEmpty||!double.IsFinite(region.Width+region.Height)||region.Width<5||region.Height<5)return null;
        var p=new Point((int)(region.Left+region.Width/2),(int)(region.Top+region.Height/2));
        bool Same(){
            Guard(ctx.Window);
            if(Cursor.Position!=work.Pointer)throw new OperatorIntervention("Pointer moved during the entry pause.");
            return ctx.Valid&&Hits(ctx.Window,p)&&!AccessGate.Stuck(ctx.Pid);
        }
        long start=InteractionTiming.Now;
        try{
            int delay=pace==Pace.Robot?16:70;
            while(Same()){
                Continuation status;
                int retained;
                try{
                    var result=await Task.Run(()=>{
                        var state=InspectPaused(work,p,out var count,early);
                        return (state,count);
                    },stop).WaitAsync(TimeSpan.FromMilliseconds(280),stop);
                    status=result.state;
                    retained=result.count;
                }catch(TimeoutException){return null;}
                if(!Same())return null;
                switch(status){
                    case Continuation.Complete:
                        return "The same editor contains the complete requested entry. Verify visually. Do not type it again.";
                    case Continuation.Cleared:
                        resumeBoundary=new(work.Owner,work.Editor,work.Command,0,work.Pointer,work.Insertion);
                        return "The previously empty editor is empty again. Inspect validation or navigation first. Do not append the suffix.";
                    case Continuation.Shorter:
                        resumeBoundary=new(work.Owner,work.Editor,work.Command,retained,work.Pointer,work.Insertion);
                        return $"Only a shorter prefix remains. The first {retained} units match. "+
                            (work.Command[retained]==' '?"The missing suffix starts with a space. ":"")+
                            "Recheck the boundary and any length limit. If still correct, preserve the existing prefix and enter only the missing suffix. Verify the whole result.";
                    case Continuation.Additional:
                        return "There is extra content after the sent prefix. Inspect for autocomplete or another edit. Preserve it unless the request authorizes a change.";
                    case Continuation.Different:
                        return "The current editor value differs from the dispatched prefix. Inspect the new content. Do not append or replace blindly.";
                    case Continuation.ExactPrefix:
                        work.ExactAtReview=true;
                        var position=await ResumeCaret(ctx,work);
                        return ReturnAdvice(work.Command,work.Sent,position);
                    case Continuation.Disabled:
                        if(early&&retained==work.Sent){
                            conditionalDeadline=deadline;
                            return $"The original field was temporarily disabled with exactly {retained} sent units intact. "+
                                (work.Command[retained]==' '?"The missing suffix starts with a space. ":"")+
                                "Inspect this partial entry now. The executor waits for the same field to unlock and rechecks it before any input. "+
                                "If the entry matches, plan only click inside that field, key End, then type exactly the missing suffix. "+
                                "Do not submit. If uncertain use see.";
                        }
                        if(Environment.TickCount64+delay>deadline)return "The original field is still disabled. Inspect its status before any action.";
                        await Task.Delay(delay,stop);
                        if(pace!=Pace.Robot)delay=Math.Min(180,delay+35);
                        break;
                    default:return null;
                }
            }
            return null;
        }finally{Metrics.Record("entry-pause",start);}
    }
}
