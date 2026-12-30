using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Range=DeskPilot.Desktop.WordRange;

namespace DeskPilot;

internal sealed partial class Transfer
{
    // Keep only the length and digest of a verified source selection between
    // shortcuts. Never open the clipboard to retrieve a payload. No values,
    // positions or hashes are exposed to the planner or the session log.
    internal sealed class TextSignature
    {
        internal int Length{get;}
        readonly byte[] digest;
        internal TextSignature(string value){
            Length=value.Length;
            digest=SHA256.HashData(MemoryMarshal.AsBytes(value.AsSpan()));
        }
        internal bool Matches(ReadOnlySpan<char> value)=>value.Length==Length&&
            CryptographicOperations.FixedTimeEquals(digest,SHA256.HashData(MemoryMarshal.AsBytes(value)));
    }
    TextSignature? selection;
    internal bool HasTextSource=>selection!=null;
    internal void ForgetCopy(){copied=default;selection=null;}

    internal sealed class TextStep
    {
        readonly Transfer transfer;
        readonly string key;
        readonly Range before;
        readonly TextSignature payload;
        bool checkedBefore,finished;
        internal TextReview.Result? Result{get;private set;}

        internal TextStep(Transfer transfer,string key,Range before,TextSignature payload){
            this.transfer=transfer;
            this.key=key;
            this.before=before;
            this.payload=payload;
        }

        // Called inside the chord, before C/X/V, after any modifier lead.
        internal void Before(Range? current){
            if(checkedBefore||finished||current!=before||key=="ctrl+v"&&payload!=transfer.selection)
                throw new Handoff("Text or selection changed before the shortcut. No command sent.");
            checkedBefore=true;
        }
        bool Expected(Range range){
            if(key=="ctrl+c")return range==before;
            if(range.ValueTail!=before.ValueTail||range.Selected.Length!=0||range.Right!=before.Right)return false;
            if(key=="ctrl+x")return range.Left==before.Left;
            return range.Left.StartsWith(before.Left,StringComparison.Ordinal)&&
                payload.Matches(range.Left.AsSpan(before.Left.Length));
        }

        // Only an unchanged pre-command range may still be waiting for a
        // result. An altered neighbor, moved caret or unexpected insertion
        // must stop here, even if another update might later hide it.
        internal async Task<string> Confirm(Func<Task<Range?>> read,Action ready,CancellationToken stop){
            bool ok=false;
            void Check(){
                stop.ThrowIfCancellationRequested();
                ready();
                transfer.CheckCopy();
                stop.ThrowIfCancellationRequested();
            }
            try{
                if(!checkedBefore||finished||key=="ctrl+v"&&payload!=transfer.selection)
                    throw new Handoff("The original transfer is no longer confirmed.");
                finished=true;
                long until=Environment.TickCount64+600;
                while(true){
                    Check();
                    var range=await read();
                    Check();
                    if(range==null)throw new Handoff("Cannot read the result. Check both fields. No retry sent.");
                    if(Expected(range)){
                        if(key!="ctrl+v")transfer.selection=payload;
                        Result=new(key,payload,range);
                        ok=true;
                        return key switch{
                            "ctrl+c"=>"Source selection and clipboard ownership checked. Check the destination after pasting.",
                            "ctrl+x"=>"Selected text removed. Both sides and caret checked. Confirm the destination after pasting.",
                            _=>"Pasted text matches the source selection. Surrounding text and caret checked. Check formatting separately."
                        };
                    }
                    if(range!=before||Environment.TickCount64>=until)
                        throw new Handoff("Text transfer unconfirmed. Inspect both fields and neighboring text. No retry sent.");
                    await Task.Delay(10,stop);
                }
            }finally{if(!ok)transfer.ForgetCopy();}
        }
    }

    internal TextStep? PrepareText(string key,Range? before){
        if(before==null)return null;
        if(key=="ctrl+v"){
            if(selection==null)return null;
            CheckCopy();
            if(before.Left.Length+selection.Length+before.Right.Length>Desktop.WordDocumentLimit)
                throw new Handoff("The resulting field would exceed the verification limit. No paste sent.");
            return new(this,key,before,selection);
        }
        if(key is not ("ctrl+c" or "ctrl+x")||before.Selected.Length==0||before.Selected.Contains('\ufffc'))
            return null;
        return new(this,key,before,new TextSignature(before.Selected));
    }
}

internal sealed partial class Desktop
{
    internal string? TextTransferNote{get;private set;}

    // Run while Ctrl is held, before the final source read. Never focus
    // the destination or inspect the system clipboard to do this check.
    async Task CheckBeforeCut(WindowContext owner,TransferPlan plan){
        long began=InteractionTiming.Now;
        var at=plan.CutPoint;
        void Ready(){
            stop.ThrowIfCancellationRequested();
            if(owner!=plan.Owner||!owner.Valid||Hidden.Length!=0||AccessGate.Stuck(owner.Pid)||
               !Hits(owner.Window,at)||Popups(owner.Window).Count!=0)
                throw new Handoff("Destination unavailable before Ctrl+X. Nothing was cut.");
        }
        Ready();
        try{
            await Task.Run(()=>plan.RecheckCut(owner,at,
                System.Windows.Automation.AutomationElement.FromPoint(new(at.X,at.Y))),stop)
                .WaitAsync(TimeSpan.FromMilliseconds(160),stop);
            Ready();
        }catch(Exception e)when(e is TimeoutException or COMException or
            System.Windows.Automation.ElementNotAvailableException or InvalidOperationException){
            throw new Handoff("Could not recheck the destination. Nothing was cut.");
        }finally{Metrics.Record("pre-cut-target",began);}
    }
    async Task TextShortcut(WindowContext ctx,Field field,nint focus,string key,Action ready,TransferPlan? plan){
        bool copy=key!="ctrl+v";
        var h=ctx.Window;
        var point=Cursor.Position;
        bool checkedMode=human?.Behavior!=null||pace==Pace.Robot;
        bool inspect=checkedMode&&WordField(field)&&(field.PlainEdit||field.WritableDocument)&&
            (copy||Transfers.HasTextSource)&&!InSheet(h,focus);
        async Task<WordRange?> Read(int timeout){
            try{
                return await Task.Run(()=>ReadSelection(field.RuntimeId,true,key=="ctrl+c"),stop)
                    .WaitAsync(TimeSpan.FromMilliseconds(timeout),stop);
            }catch(TimeoutException){throw new Handoff("Text verification timed out. Inspect the source and destination.");}
        }
        void Check(){
            ready();
            CheckPointer(point);
            if(Cursor.Position!=point)throw new OperatorIntervention("Pointer moved during transfer.");
        }
        var prior=copy?Transfers.BeginCopy():default;
        if(!copy)Transfers.CheckCopy();
        bool success=false;
        try{
            var initial=inspect?await Read(400):null;
            plan?.RequireShortcut(ctx,focus,field,key,initial);
            var step=Transfers.PrepareText(key,initial);
            if(plan!=null&&step==null)throw new Handoff("Transfer evidence unavailable. Inspect the original fields.");
            Check();
            async Task VerifyTarget(){
                // Chord owns Ctrl and checks modifier, focus and pointer
                // again immediately after this callback.
                if(key=="ctrl+x"&&plan!=null)await CheckBeforeCut(ctx,plan);
                step!.Before(await Read(160));
                if(!ctx.Valid||KeyFocus(h)!=focus||Cursor.Position!=point||Popups(h).Count!=0)
                    throw new Handoff("The field changed before the clipboard command.");
            }
            await Chord(h,Chords.All[key],focus,
                checkedMode&&Web(ctx)&&field is {Edit:true,Address:false}?field.RuntimeId:null,
                copy?()=>Transfers.BeforeCopy(prior):Transfers.CheckCopy,
                step==null?null:VerifyTarget);
            if(copy){
                long began=InteractionTiming.Now;
                try{await Transfers.AwaitCopy(prior,ctx.Pid,Check,stop);}
                finally{Metrics.Record("clipboard-confirmation",began);}
            }
            if(step!=null){
                long began=InteractionTiming.Now;
                try{
                    TextTransferNote=await step.Confirm(()=>Read(400),Check,stop);
                    if(step.Result!=null&&field.PlainEdit)LastTransferSite=new(ctx,field,focus,step.Result);
                }
                finally{Metrics.Record("text-transfer-check",began);}
            }else TextTransferNote=copy
                ?"Clipboard ownership checked. Selection contents not independently verified."
                :"Paste shortcut sent. Inspect destination and surrounding content before reporting success.";
            success=true;
        }catch(Exception ex)when(ex is Reobserve||ex is InteractionChangedException and not OperatorIntervention){
            throw new Handoff("Transfer interrupted. Check both fields before continuing. No retry sent.");
        }finally{
            if(!success)Transfers.ForgetCopy();
        }
    }
}
