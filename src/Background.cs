using System.Runtime.InteropServices;
using System.Text;
namespace DeskPilot;

// Background mode puts away DeskPilot's own windows while it works. The icon by the clock
// always stays, normally under Windows' hidden icons, and opens DeskPilot again. The mouse,
// the typing and the apps being used remain on screen as in any other run.
internal static class Background
{
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetClassName(nint window,StringBuilder name,int size);
    [DllImport("user32.dll")] static extern nint WindowFromPoint(Point p);
    [DllImport("user32.dll")] static extern nint GetAncestor(nint window,uint kind);
    static volatile bool active;
    // True only during a run in this mode.
    internal static bool Active{get=>active;set=>active=value;}

    internal static bool TrayClass(string name)=>name is "Shell_TrayWnd" or "Shell_SecondaryTrayWnd" or
        "NotifyIconOverflowWindow" or "TopLevelWindowForOverflowXamlIsland";
    internal static bool IsTray(nint window){
        if(window==0)return false;
        var name=new StringBuilder(64);
        return GetClassName(window,name,name.Capacity)>0&&TrayClass(name.ToString());
    }
    internal static bool OnTray(Point p)=>WindowFromPoint(p) is var h&&h!=0&&IsTray(GetAncestor(h,2));
    // Somebody opening the hidden icons needs a moment to choose one. Do not pull the page
    // in front of them meanwhile.
    internal static async Task TrayClosed(CancellationToken stop,int longest=8000){
        long until=Environment.TickCount64+longest;
        while(Environment.TickCount64<until&&IsTray(Desktop.Front()))await Task.Delay(60,stop);
    }
}

internal sealed partial class Workspace
{
    readonly FlightSwitch background=new("Background mode"){Checked=false};
    readonly Label backgroundInfo=new(){Text="Hides while it works. Open it from the hidden icons.",ForeColor=Flight.Soft,
        BackColor=Flight.Base,TextAlign=ContentAlignment.MiddleLeft,Font=Flight.Face(9),AutoEllipsis=true};
    readonly NotifyIcon tray=new();
    // quiet: this run shows nothing. stowed: the bar is put away, during a run or after it.
    bool quiet,stowed;
    internal bool Stowed=>stowed;
    (string Heading,string Text)? kept;
    void SetupBackground(){
        tray.Icon=appIcon;tray.Text="DeskPilot";
        var menu=new ContextMenuStrip();
        menu.Items.Add("Open DeskPilot",null,(_,_)=>Reveal());
        menu.Items.Add("Quit",null,(_,_)=>Close());
        tray.ContextMenuStrip=menu;
        tray.MouseClick+=(_,e)=>{if(e.Button==MouseButtons.Left)Reveal();};
        background.CheckedChanged+=(_,_)=>tray.Visible=background.Checked;
        FormClosed+=(_,_)=>{tray.Visible=false;tray.Dispose();menu.Dispose();};
    }
    // A hidden window has no taskbar button and keeps its shortcuts.
    void Stow(){
        if(stowed||IsDisposed||!tray.Visible)return;
        stowed=true;
        HideNote();working.Dismiss();plate.Conceal();Hide();
    }
    // Opening DeskPilot during a task pauses it, as a click on the bar does.
    internal void Reveal(){
        if(IsDisposed)return;
        stowed=quiet=false;
        if(running!=null)PauseWork();
        Tuck(false);
        if(!Visible)Show();
        Front();ArrangeView();SyncPlate();input.Focus();
        if(running==null&&kept is {} last){
            kept=null;unread=false;
            Announce(last.Heading,last.Text);
        }
        _=KeepFront();
    }
    // The hidden icons close a moment after the click, and Windows then returns to the window
    // that was in front before them.
    async Task KeepFront(){
        nint before=0;
        for(int i=0;i<12;i++){
            await Task.Delay(60);
            if(IsDisposed||stowed||!Visible||WindowState==FormWindowState.Minimized||Desktop.ButtonHeld())return;
            var now=Desktop.Front();
            if(now==Handle){before=0;continue;}
            // Only once for each window that comes back by itself.
            if(now==before&&!Background.IsTray(now))return;
            before=now;
            Front();input.Focus();
        }
    }
}
