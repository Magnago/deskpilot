namespace DeskPilot;

internal sealed partial class Desktop
{
    // Valid for one fresh, focused, no-submit request. Keep identity and
    // a digest only. The observation never grants permission to type.
    internal sealed class FocusCheckpoint
    {
        internal const string Changed="The original field, text or caret changed while planning. Inspect it before continuing.";
        readonly WordProof snapshot;
        readonly Field editor;
        FocusCheckpoint(WindowContext owner,nint focus,Field field,WordRange current){
            snapshot=new(owner,focus,field.RuntimeId,current,"");
            editor=field with{Text=null};
        }
        internal static bool Supports(Field field)=>WordField(field)&&!field.Button&&
            (field.PlainEdit||field.WritableDocument)&&!field.Area.IsEmpty;
        internal static FocusCheckpoint? Bind(WindowContext owner,nint focus,Field field,WordRange? current){
            if(focus==0||!Supports(field)||current is not {Selected.Length:0}||
               current.Line.Length>WordDocumentLimit)return null;
            return new(owner,focus,field,current);
        }
        internal void Require(WindowContext owner,nint focus,Field field,WordRange? current){
            if(owner!=snapshot.Owner||focus!=snapshot.Focus||editor!=(field with{Text=null})||
               !snapshot.Matches(current))throw new Handoff(Changed);
        }
    }

    FocusCheckpoint? entryOrigin;
    internal async Task<bool> ObserveOrigin(WindowContext owner,Point pointer,bool first){
        if(!first&&entryOrigin==null)return false;
        var start=InteractionTiming.Now;
        var focus=KeyFocus(owner.Window);
        void Ready(){
            stop.ThrowIfCancellationRequested();
            Guard(owner.Window);
            CheckPointer(pointer);
            if(!owner.Valid||focus!=KeyFocus(owner.Window)||AccessGate.Stuck(owner.Pid)||Hidden.Length!=0)
                throw new Handoff(FocusCheckpoint.Changed);
        }
        try{
            Ready();
            if(focus==0||InSheet(owner.Window,focus)){
                if(entryOrigin!=null)throw new Handoff(FocusCheckpoint.Changed);
                return false;
            }
            var field=await Target(owner);
            Ready();
            if(!FocusCheckpoint.Supports(field)){
                if(entryOrigin!=null)throw new Handoff(FocusCheckpoint.Changed);
                return false;
            }
            var current=await Task.Run(()=>ReadSelection(field.RuntimeId,true),stop)
                .WaitAsync(TimeSpan.FromMilliseconds(800),stop);
            Ready();
            if(entryOrigin==null)entryOrigin=FocusCheckpoint.Bind(owner,focus,field,current);
            else entryOrigin.Require(owner,focus,field,current);
            return entryOrigin!=null;
        }catch(Exception ex)when(ex is TimeoutException or Reobserve){
            throw new Handoff(FocusCheckpoint.Changed);
        }finally{Metrics.Record("entry-origin",start);}
    }
}
