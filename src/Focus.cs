using System.Runtime.InteropServices;
namespace DeskPilot;
internal sealed partial class Workspace
{
    nint previousWindow,mouseOrigin,lastActive,foregroundHook;
    // Reuse a session only for a follow-up from the bar. If the user just
    // left a different, ineligible window, never redirect to an older one.
    internal static (WindowContext? Focus,bool Reuse) RequestContext(bool resume,bool automatic,
        WindowContext? manualSelection,nint previous,Func<nint,WindowContext?> identify){
        if(resume)return (null,true);
        if(!automatic)return (manualSelection,false);
        return previous==0?(null,true):(identify(previous),false);
    }
    // An owned dialog (for example Estimate time) is not a new target.
    bool InternalWindow(nint window)=>window!=0&&(window==Handle||Control.FromHandle(window)?.FindForm() is {} form&&form.Owner==this);

    delegate void ForegroundEvent(nint hook,uint kind,nint window,int obj,int child,uint thread,uint time);
    ForegroundEvent? onFocus;
    [DllImport("user32.dll")] static extern nint SetWinEventHook(uint low,uint high,nint module,ForegroundEvent callback,uint pid,uint tid,uint flags);
    [DllImport("user32.dll")] static extern bool UnhookWinEvent(nint hook);
    // WM_ACTIVATE can omit the previous HWND across input queues (e.g. packaged apps).
    // Keep one volatile handle, never a list of titles, pixels or input events.
    void TrackFocus(bool enabled){
        if(foregroundHook!=0){UnhookWinEvent(foregroundHook);foregroundHook=0;}
        lastActive=previousWindow=mouseOrigin=0;
        if(!enabled)return;
        lastActive=Desktop.Foreground();
        onFocus??=(_,_,hwnd,_,_,_,_)=>{
            if(!IsHandleCreated||IsDisposed||!autoContext.Checked||lastActive==hwnd)return;
            if(hwnd!=Handle&&InternalWindow(hwnd))return;
            // The taskbar and the hidden icons are only the way to the bar.
            if(background.Checked&&Background.IsTray(hwnd))return;
            if(hwnd==Handle&&running==null&&lastActive!=0&&!InternalWindow(lastActive))previousWindow=lastActive;
            if(hwnd!=Handle&&running==null)previousWindow=0;
            lastActive=hwnd;
        };
        foregroundHook=SetWinEventHook(3,3,0,onFocus,0,0,0);
    }
    // Windows sometimes brings the bar forward without reporting it. The last window
    // reported before that is then the one the operator came from.
    nint Origin()=>previousWindow!=0?previousWindow:chat?.HasWindow!=true&&autoContext.Checked&&lastActive!=0&&
        !InternalWindow(lastActive)&&Desktop.Front()==Handle?lastActive:0;
    // WM_MOUSEACTIVATE precedes the focus change on a click. For keyboard
    // activation, WM_ACTIVATE supplies the previously active top-level window.
    void ObserveActivation(Message m){
        if(m.Msg==0x21&&autoContext.Checked)mouseOrigin=Desktop.Foreground();
        if(m.Msg!=6)return;
        if(((long)m.WParam&0xffff)!=0){
            if(running==null&&autoContext.Checked){
                var prior=m.LParam!=0?m.LParam:mouseOrigin!=0&&mouseOrigin!=Handle?mouseOrigin:lastActive;
                if(background.Checked&&Background.IsTray(prior))prior=lastActive;
                if(prior!=0&&!InternalWindow(prior))previousWindow=prior;
            }
        }
        mouseOrigin=0;
    }
}
