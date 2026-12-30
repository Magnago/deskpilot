namespace DeskPilot;

internal sealed partial class Desktop
{
    // Private to the paused request like PausedEdit. Hold the proposed
    // literal only to reject a different suffix. No editor value, image,
    // pointer, command or editor identity goes into behavioral memory.
    internal sealed class WriteLimit(WindowContext owner,Field? editor,int sent,NativeInsertion? insertion,string? command)
    {
        internal WindowContext Owner{get;}=owner;
        internal Field? Editor{get;}=editor;
        internal int Sent{get;}=sent;
        internal NativeInsertion? Insertion{get;}=insertion;
        internal string? Command{get;}=command;
        internal bool Applies(WindowContext? current,string? required)=>
            current==Owner&&Editor!=null&&Command!=null&&(required==null||required==Command)&&
            Sent>0&&Sent<=Command.Length&&!char.IsHighSurrogate(Command[Sent-1]);
        internal bool Allows(WindowContext? current,string? required,VisualAction[] actions)=>
            FormReview.Passive(actions)||Applies(current,required)&&actions is [{Op:"type",Value:{} suffix}]&&
                FollowsPrefix(Command!,Sent,suffix);
    }

    WriteAttempt? attempt;
    internal sealed class WriteAttempt:IDisposable
    {
        readonly Desktop controller;
        readonly WindowContext owner;
        readonly ushort commandKey;
        readonly Action<WriteLimit> interrupted;
        internal CutReceipt? Cut{get;init;}
        Field? editor;
        string? literal;
        NativeInsertion? insertion;
        int sent,retained;
        bool armed,unknown,closed;
        int? correctionStart;
        // While the caret is moving or the extra key is present, the
        // dispatch count is not evidence of a prefix that may be resumed.
        internal void BeginCorrection()=>correctionStart=sent;
        internal void FinishCorrection(int verified){
            if(correctionStart is not {} start)throw new InvalidOperationException();
            sent=start+verified;
            correctionStart=null;
        }
        internal bool Recovered{get;private set;}

        internal WriteAttempt(Desktop controller,WindowContext owner,ushort commandKey,Action<WriteLimit> interrupted){
            this.controller=controller;this.owner=owner;this.commandKey=commandKey;this.interrupted=interrupted;
            armed=commandKey!=0;
        }
        // Arm after selection and preflight shortcuts. Existing fields may
        // resume only if the entire value is now exactly the dispatched prefix.
        internal void Arm(Field field,bool exact,string command,int prefix,NativeInsertion? native){
            armed=true;
            if(!exact||!EntryReview.Plain(command)||!InputRules.Literal(command)||
                controller.requestLiteral!=null&&controller.requestLiteral!=command||
                field is not {PlainEdit:true,Edit:true,Sensitive:false,Address:false,Link:false}||
                field.RuntimeId.Length==0||field.RuntimeId.StartsWith("window:",StringComparison.Ordinal))return;
            literal=command;
            retained=prefix;
            editor=field with{Text=null};
            insertion=native;
        }
        internal void Sent(ReadOnlySpan<Input> events,bool uncertain=false){
            if(!armed||closed)return;
            foreach(var e in events){
                if(e.Kind!=1||(e.KeyFlags&2)!=0)continue;
                if(commandKey!=0){
                    if(e.Key!=commandKey||(e.KeyFlags&4)!=0)continue;
                    Cut?.Dispatched(commandKey);
                }else if((e.KeyFlags&4)==0&&e.Key is 16 or 17 or 18 or >=160 and <=165)continue;
                if(uncertain)unknown=true;
                else sent++;
            }
        }
        internal void ConfirmSuffix()=>Recovered=true;
        WriteLimit Limit()=>unknown||correctionStart.HasValue?new(owner,null,0,null,null):
            new(owner,editor,retained+sent,insertion,literal);
        internal WriteLimit? Complete(){
            closed=true;
            controller.attempt=null;
            return editor!=null&&sent>0&&!unknown&&controller.requestLiteral!=null?Limit():null;
        }
        public void Dispose(){
            if(closed)return;
            Complete();
            if(!unknown&&sent==0)return;
            interrupted(Limit());
        }
    }

    string? requestLiteral;
    internal string? RestrictLiteral(string request)=>requestLiteral=EntryScope.Literal(request);
    internal WriteAttempt? TrackWrite(WindowContext owner,VisualAction action,Action<WriteLimit> interrupted,CutReceipt? cut=null){
        if(!action.MayEdit)return null;
        if(attempt!=null)throw new InvalidOperationException("Previous entry still active.");
        return attempt=new(this,owner,action.ChangeKey,interrupted){Cut=cut};
    }

    internal async Task<string> CheckPausedWrite(WindowContext? owner,WriteLimit limit){
        if(!limit.Applies(owner,requestLiteral))
            throw new Handoff("An interrupted edit or transfer cannot be safely replayed. Inspect the result and give a new instruction.");
        var command=limit.Command!;
        var boundary=new PausedEdit(owner!,limit.Editor!,command,limit.Sent,Cursor.Position,limit.Insertion);
        var status=await ResumeCaret(owner!,boundary);
        if(status!=CaretState.AtEnd)throw new Handoff("The original field, prefix and caret could not be confirmed. No further input sent.");
        if(limit.Sent==command.Length)
            return "The original field already contains the complete entry. Verify the result without sending input again.";
        boundary.ExactAtReview=true;
        resumeBoundary=boundary;
        return ReturnAdvice(command,limit.Sent,status);
    }
}
