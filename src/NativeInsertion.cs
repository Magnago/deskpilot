using System.Windows.Automation;
using System.Windows.Automation.Text;

namespace DeskPilot;
internal sealed partial class Desktop
{
    // Retain only provider identity and the paragraph convention for this
    // command, including a verified return. Never keep the UIA node or text.
    internal sealed class NativeInsertion(bool document)
    {
        internal bool Document=>document;
        internal static int Total(string command,int retained,int dispatched){
            if(retained<0||dispatched<=0||retained>command.Length-dispatched||
                retained>0&&char.IsHighSurrogate(command[retained-1])||
                char.IsHighSurrogate(command[retained+dispatched-1]))
                throw new Handoff("Incomplete character or uncertain text delivery. Inspect the partial entry.");
            return retained+dispatched;
        }
        string? id,tail;
        internal bool Bound=>tail!=null;
        bool Compatible(AutomationElement node){
            var info=node.Current;
            return !info.IsPassword&&info.IsEnabled&&
                info.ControlType==(document?ControlType.Document:ControlType.Edit)&&
                (id==null||id==string.Join(".",node.GetRuntimeId()??[]));
        }
        // A literal started in an empty field. Compare the insertion endpoints
        // directly, without materializing two additional document ranges.
        // Verify both independent projections on every call.
        (string Text,bool End)? Read(AutomationElement node){
            if(!Bound||!Compatible(node)||
               !node.TryGetCurrentPattern(TextPattern.Pattern,out var raw)||raw is not TextPattern pattern||
               !node.TryGetCurrentPattern(ValuePattern.Pattern,out var data)||data is not ValuePattern value||
               value.Current.IsReadOnly)return null;
            var selections=pattern.GetSelection();
            if(selections.Length!=1)return null;
            var range=selections[0];
            var all=pattern.DocumentRange;
            string line=all.GetText(WordDocumentLimit+1);
            if(line.Length>WordDocumentLimit)return null;
            bool end=range.CompareEndpoints(TextPatternRangeEndpoint.Start,all,TextPatternRangeEndpoint.End)==0&&
                range.CompareEndpoints(TextPatternRangeEndpoint.End,all,TextPatternRangeEndpoint.End)==0&&
                range.GetText(1).Length==0;
            if(value.Current.Value!=line+tail)return null;
            return (line,end);
        }
        internal EntryStatus? Inspect(AutomationElement node,string? expected,int count){
            if(Bound){
                if(expected==null||count<0||count>expected.Length||Read(node) is not {} current)
                    return EntryStatus.Lost;
                return current.End?EntryProgress(expected,count,current.Text):EntryStatus.Mismatch;
            }
            if(!Compatible(node)||expected!=null||count!=0)return EntryStatus.Lost;
            try{
                if(!node.TryGetCurrentPattern(TextPattern.Pattern,out var raw)||raw is not TextPattern pattern||
                    pattern.DocumentRange.GetText(1).Length!=0)return null;
                var initial=ReadWord(node);
                if(initial==null)return null;
                if(initial.Line.Length!=0)return EntryStatus.Mismatch;
                id=string.Join(".",node.GetRuntimeId()??[]);
                if(id.Length==0)return EntryStatus.Lost;
                tail=initial.ValueTail;
                return EntryStatus.Empty;
            }catch(Reobserve){return EntryStatus.Lost;}
        }
        internal Continuation Review(AutomationElement node,string command,int sent,out int retained){
            retained=0;
            if(Read(node) is not {} current)return Continuation.Unknown;
            retained=current.Text.Length;
            return CompareEntry(command,sent,current.Text);
        }
        internal CaretState Position(AutomationElement node,string command,int sent){
            if(sent<0||sent>command.Length||Read(node) is not {} current||
               !current.Text.AsSpan().SequenceEqual(command.AsSpan(0,sent)))return CaretState.Changed;
            return current.End?CaretState.AtEnd:CaretState.Elsewhere;
        }
    }
}
