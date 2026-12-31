using System.Windows.Automation;

namespace DeskPilot;

internal sealed partial class Desktop
{
    // Retain only the digest and result position until review or a deliberate
    // next action. An answer draft, wait or new observation cannot clear it.
    internal WordProof? PendingInsertion{get;private set;}
    internal async Task ConfirmInsertion(WindowContext? owner,Point pointer){
        if(PendingInsertion is not {} proof)return;
        await ConfirmWord(proof,owner,pointer);
        stop.ThrowIfCancellationRequested();
    }
    internal void AfterInsertion(WordProof? reviewed){
        if(ReferenceEquals(PendingInsertion,reviewed))PendingInsertion=null;
    }

    // A single command at a collapsed caret in a nonempty field. The range
    // stays local to this dispatch. It never enters a retry or planner packet.
    internal sealed class InlineInsertion
    {
        readonly string id;
        readonly string command;
        int confirmed=-1;
        readonly bool plainPhrase;
        // Local to this insertion. A new command plans its own word groups.
        internal int? PreparedLetters;
        readonly bool document,browser,hints;
        WordRange? initial;
        internal bool Bound=>initial!=null;
        InlineInsertion(string id,string command,bool document,bool browser,bool hints){
            this.hints=hints;this.id=id;this.command=command;this.document=document;this.browser=browser;
            plainPhrase=command.Length<=160&&command[0]!=' '&&command[^1]!=' '&&
                command.Contains(' ')&&!command.Contains("  ")&&
                command.All(c=>c==' '||char.IsAsciiLetterLower(c));
        }
        internal static InlineInsertion? Plan(Field field,string command,bool document,bool restricted,bool browser=false,bool hints=false){
            if(restricted||field.Sensitive||field.Address||field.Link||field.Button||
               (!document&&(!field.Edit||!field.PlainEdit))||document&&!field.WritableDocument||
               string.IsNullOrEmpty(field.RuntimeId)||field.RuntimeId.StartsWith("window:",StringComparison.Ordinal)||
               command.Length is 0 or >=WordDocumentLimit||command.Any(char.IsControl))return null;
            return new(field.RuntimeId,command,document,browser,hints);
        }
        internal bool BusyTiming(string text,int at,SessionBehavior state)=>
            plainPhrase&&at>=3&&at==confirmed&&text==command&&at+1<text.Length&&
            state.CanTimeBusyReturn;
        internal bool WordBoundary(string text,int at,SessionBehavior state)=>
            plainPhrase&&at>=2&&at==confirmed&&text==command&&at+1<text.Length&&text[at]==' '&&
            state.Intent==AttentionTask.Transcribe&&
            (state.Load<4&&state.CanCoordinateInsertion||BusyTiming(text,at,state));
        internal bool Coordinated(string text,int at,SessionBehavior state)=>
            at>=2&&at==confirmed&&text==command&&at+1<text.Length&&
            char.IsAsciiLetterLower(text[at])&&char.IsAsciiLetterLower(text[at+1])&&state.CanCoordinateInsertion;

        // This receipt is eligible for one new view. The existing proof
        // checks the complete result without retaining a copy of the line.
        internal sealed class Receipt
        {
            readonly WordProof proof;
            readonly Frame before;
            readonly string reply;
            bool consumed;
            Receipt(WordProof proof,Frame before,string reply){
                this.proof=proof;this.before=before;this.reply=reply;
            }
            internal static Receipt? Bind(EntryScope.Request? request,VisualAction[] actions,WordProof? proof,
                WindowContext? owner,Frame? before,bool restricted){
                if(restricted||request is not {FocusedOnly:true,Reply:{} answer}||
                   actions is not [{Op:"type",Value:{} text}]||text!=request.Text||
                   proof==null||proof.Owner!=owner||before is not {Host:null}||
                   before.Handle!=proof.Owner.Window||before.Pid!=proof.Owner.Pid)return null;
                return new(proof,before,answer);
            }
            internal string? Review(WordProof? current,WindowContext? owner,Frame? fresh,byte[][] images,bool restricted){
                if(consumed)return null;
                consumed=true;
                return !restricted&&ReferenceEquals(proof,current)&&owner==proof.Owner&&
                    fresh is {Host:null}&&fresh.Handle==before.Handle&&fresh.Pid==before.Pid&&
                    fresh.Bounds==before.Bounds&&fresh.ImageSize==before.ImageSize&&
                    images.Length==1&&ReferenceEquals(images[0],fresh.Jpeg)&&
                    !ResultReview.SameFrame(before,fresh)?reply:null;
            }
        }
        internal WordProof Finish(WindowContext owner,nint focus){
            if(initial==null||focus==0||confirmed!=command.Length)
                throw new Handoff("The insertion could not be confirmed. Inspect the original field.");
            return new(owner,focus,id,initial,command);
        }
        internal EntryStatus? Check(string currentId,WordRange? current,string? expected,int count){
            confirmed=-1;
            if(id!=currentId||count<0||count>command.Length)return EntryStatus.Lost;
            if(initial==null){
                if(expected!=null||count!=0)return EntryStatus.Lost;
                // Empty fields and selected text have separate rules. Do not
                // reinterpret a replacement as an append or a fresh entry.
                if(current==null||current.Selected.Length!=0||current.Line.Length==0||
                   current.Line.Length>WordDocumentLimit-command.Length)return null;
                initial=current;
                return EntryStatus.Present;
            }
            if(current==null||expected!=command)return EntryStatus.Lost;
            var status=initial.Progress(current,expected,count);
            if(status==EntryStatus.Present)confirmed=count;
            return status;
        }
        internal static EntryStatus Arrived(string left,string right,string text,int count,string shown){
            if(shown==left+text[..count]+right)return EntryStatus.Present;
            for(int i=0;i<count;i++)if(shown==left+text[..i]+right)return EntryStatus.Pending;
            return EntryStatus.Mismatch;
        }
        internal EntryStatus? Inspect(AutomationElement node,string? expected,int count){
            confirmed=-1;
            var info=node.Current;
            if(!info.IsEnabled||info.IsPassword||info.ControlType!=(document?ControlType.Document:ControlType.Edit))
                return Bound?EntryStatus.Lost:null;
            var currentId=string.Join(".",node.GetRuntimeId()??[]);
            if(currentId!=id)return EntryStatus.Lost;
            // Bounded provider read. ReadRange checks value and text projection
            // agreement as well as the positions of both selection endpoints.
            bool fresh=browser&&!document&&!Bound&&expected==null&&count==0;
            WordRange? current;
            try{current=ReadRange(node,true,false,allowEmptyBrowser:fresh,allowHint:hints);}
            catch(Reobserve)when(hints&&browser&&initial!=null&&expected==command&&
                node.TryGetCurrentPattern(ValuePattern.Pattern,out _)){
                // Some pages report the cursor late. The box's own value is exact.
                var shown=((ValuePattern)node.GetCurrentPattern(ValuePattern.Pattern)).Current.Value;
                var status=Arrived(initial.Left,initial.Right,command,count,shown);
                if(status==EntryStatus.Present)confirmed=count;
                return status;
            }
            return Check(currentId,current,expected,count);
        }
    }
}
