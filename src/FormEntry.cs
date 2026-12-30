using System.Runtime.InteropServices;
using System.Windows.Automation;

namespace DeskPilot;

internal sealed partial class Desktop
{
    // Exists only for a single explicit click / type / click batch. The
    // executor never chooses a destination or generates a follow-up action.
    internal sealed record FormAnchor(string Id,int Identity,System.Windows.Rect Area);
    internal sealed record FormEntry(WindowContext Owner,FormAnchor Editor,FormAnchor Button,string Literal)
    {
        internal Action? OnFinalCommit{get;set;}
        // Only the successful final press can supply this local comparison frame.
        internal Frame? BeforePress{get;set;}
        // Timing only. Set on release after both anchors and the landing
        // were checked. Never authorizes a press or bypasses focus checks.
        internal int ApproachMs{get;set;}
    }

    // A batch without a proposal can have other work left. Keep the
    // submitted control identities across wait, see and planner retries,
    // without retaining either the typed value or the comparison frame.
    internal sealed record FormPress(WindowContext Owner,FormAnchor Editor,FormAnchor Button){
        internal bool Repeats(WindowContext current,Field field,VisualAction action){
            if(Owner!=current)return false;
            // Missing accessibility identity is not evidence of a new control.
            bool unknown=field.RuntimeId.Length==0||field.RuntimeId.StartsWith("window:",StringComparison.Ordinal);
            bool button=unknown||field.RuntimeId==Button.Id||field.Button&&field.Identity==Button.Identity&&field.Area==Button.Area;
            if(action.Op is "click" or "doubleClick")return button;
            if(action.Op!="key")return false;
            return action.Value?.ToLowerInvariant() switch{
                "enter" or "ctrl+enter"=>button||field.RuntimeId==Editor.Id,
                "space"=>button,
                _=>false
            };
        }
    }
    internal FormPress? LastFormPress{get;set;}
    void RefuseRepeat(WindowContext owner,Field target,VisualAction action){
        if(LastFormPress?.Repeats(owner,target,action)==true)
            throw new Handoff("This form button may already have been pressed. No repeat sent. Inspect the current result.");
    }

    internal static bool FormSequence(VisualAction[] actions)=>actions is [
        {Op:"click",ReadAhead:false},{Op:"type",Value:{Length:>0 and <=64} text},
        {Op:"click",ReadAhead:false}]&&!text.Any(char.IsControl);

    static bool SameAnchor(FormAnchor anchor,Field field)=>field.RuntimeId==anchor.Id&&
        field.Identity==anchor.Identity&&field.Area==anchor.Area&&!field.Sensitive;

    static bool ReadForm(FormEntry form,bool filled){
        try{
            var node=AutomationElement.FocusedElement;
            if(node==null||string.Join(".",node.GetRuntimeId()??[])!=form.Editor.Id)return false;
            var info=node.Current;
            if(!info.HasKeyboardFocus||!info.IsEnabled||info.IsPassword||info.IsOffscreen||
               info.ControlType!=ControlType.Edit||info.BoundingRectangle!=form.Editor.Area||
               HashCode.Combine(info.ControlType.Id,info.Name??"",info.AutomationId,info.BoundingRectangle)!=form.Editor.Identity||
               !node.TryGetCurrentPattern(ValuePattern.Pattern,out var raw)||raw is not ValuePattern value||
               value.Current.IsReadOnly)return false;
            if(value.Current.Value!=(filled?form.Literal:""))return false;
            return node.Current.HasKeyboardFocus&&node.Current.IsEnabled&&!node.Current.IsPassword&&
                string.Join(".",AutomationElement.FocusedElement?.GetRuntimeId()??[])==form.Editor.Id;
        }catch(Exception ex)when(ex is InvalidOperationException or COMException or ElementNotAvailableException){
            return false;
        }
    }

    internal async Task<FormEntry?> BindForm(WindowContext ctx,Frame frame,VisualAction[] plan){
        if(!Web(ctx)||!FormSequence(plan)||resumeBoundary!=null||!ctx.Valid||AccessGate.Stuck(ctx.Pid)||
           !plan[0].Fits(frame)||!plan[2].Fits(frame))return null;
        var start=Cursor.Position;
        var a=Locate(frame,plan[0].X!.Value,plan[0].Y!.Value);
        var b=Locate(frame,plan[2].X!.Value,plan[2].Y!.Value);
        Guard(ctx.Window);
        if(!Hits(ctx.Window,a)||!Hits(ctx.Window,b))return null;
        var editor=await Target(ctx,a);
        var button=await Target(ctx,b);
        Guard(ctx.Window);CheckPointer(start);
        if(!ctx.Valid||!editor.PlainEdit||!button.Button||editor.RuntimeId.Length==0||
           button.RuntimeId.Length==0||editor.RuntimeId==button.RuntimeId||
           !editor.Area.Contains(a.X,a.Y)||!button.Area.Contains(b.X,b.Y))return null;
        return new(ctx,new(editor.RuntimeId,editor.Identity,editor.Area),
            new(button.RuntimeId,button.Identity,button.Area),plan[1].Value!);
    }

    async Task VerifyForm(WindowContext ctx,FormEntry form,bool filled){
        var start=InteractionTiming.Now;
        Guard(ctx.Window);
        var pointer=Cursor.Position;
        bool valid=false;
        if(ctx==form.Owner&&ctx.Valid&&!AccessGate.Stuck(ctx.Pid)&&Popups(ctx.Window).Count==0){
            try{
                valid=await Task.Run(()=>ReadForm(form,filled),stop).WaitAsync(TimeSpan.FromMilliseconds(320),stop);
            }catch(TimeoutException){valid=false;}
        }
        Guard(ctx.Window);CheckPointer(pointer);
        if(!valid||!ctx.Valid)throw new Reobserve(filled?
            "The typed value or its field changed. No follow-up click sent. Inspect the form without repeating text.":
            "Cannot verify the original blank editor. No text sent. Inspect the current field.");
        Metrics.Record(filled?"form-readback":"form-empty",start);
    }
}
