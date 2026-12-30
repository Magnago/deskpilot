namespace DeskPilot;

// Scoped to a single bound move. No text, clipboard data or field IDs.
// Delivery is recorded from native command-key events, including uncertain
// sends. A modifier by itself does not mean the document could have changed.
internal sealed class CutReceipt
{
    enum Step { None, CutSent, Removed, PasteSent, Inserted }
    Step step;
    internal void Dispatched(ushort key){
        if(key==88)step=Step.CutSent;
        if(key==86)step=Step.PasteSent;
    }
    internal void Confirmed(ushort key){
        if(key==88&&step==Step.CutSent)step=Step.Removed;
        if(key==86&&step==Step.PasteSent)step=Step.Inserted;
    }
    internal void Reviewed(){
        if(step==Step.Inserted)step=Step.None;
    }
    internal string? Notice=>step switch{
        Step.CutSent=>"Ctrl+X may have removed text. Inspect the source before giving a new instruction.",
        Step.Removed=>"The cut was confirmed. No paste was sent. Inspect the source and destination before continuing. The clipboard may have changed.",
        Step.PasteSent=>"The cut was confirmed. The paste may have reached the destination. Inspect both fields before doing anything else.",
        Step.Inserted=>"The paste matched the cut text at insertion. The final review was interrupted. Inspect both fields and do not repeat the paste.",
        _=>null
    };
}
