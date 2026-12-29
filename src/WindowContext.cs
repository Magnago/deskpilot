using System.Text;
using System.Text.RegularExpressions;

namespace DeskPilot;

// Only the immediately preceding top-level window. No desktop inventory,
// title text, file names, screenshots or handles go to the planner.
internal sealed record WindowContext(nint Window,uint Pid,uint ThreadId,int TitleStamp,AppSpec? App)
{
    public string Hint=>App?.Name??"Windows app";
    public bool Valid=>Desktop.IsContextCurrent(this);
    // Pages retitle themselves while loading. Same live window, any caption.
    // Pixels and focus are checked separately before input.
    public bool Alive=>Desktop.IsContextCurrent(this,anyTitle:true);
    internal static bool Protected(string exe,string title,string kind){
        // Only the test program may drive its own fixture window.
        if(exe.Equals("DeskPilot.Tests",StringComparison.OrdinalIgnoreCase)&&AppDomain.CurrentDomain.FriendlyName=="DeskPilot.Tests")return false;
        if(kind is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd" or "Windows.UI.Core.CoreWindow" or "ConsoleWindowClass")return true;
        if(Regex.IsMatch(exe,@"(?i)^(?:cmd|bash|wsl|conhost|windowsterminal|powershell.*|pwsh|regedit|mmc|consent|taskmgr|mintty|wezterm.*|terminal|wt|code|devenv|rundll32|keepass.*|1password|bitwarden|lastpass|dashlane|credentialuibroker|logonui|lockapp|mstsc|msrdc|anydesk|teamviewer|claude|codex|deskpilot.*|searchhost|startmenuexperiencehost|shellexperiencehost|securityhealth.*)$"))return true;
        // Ordinary page titles contain words such as run, payment or log in.
        // Password fields are checked separately before any image is shared.
        return Regex.IsMatch(title,
            @"(?i)^(?:run|executar)$|\b(?:command prompt|windows powershell|passwords?|passcode|security code|credential manager|private key|verification code|senha|código de segurança|credenciais)\b");
    }
}

internal sealed partial class Desktop
{
    static string WindowCaption(nint h){
        var caption=new StringBuilder(1024);
        GetWindowText(h,caption,caption.Capacity);
        return caption.ToString();
    }
    internal static WindowContext? IdentifyContext(nint h){
        if(h==0)return null;
        // Foreground events in packaged applications may identify a nested CoreWindow.
        var root=GetAncestor(h,2);
        if(root==0||!IsWindowVisible(root)||IsIconic(root))return null;
        h=root;
        uint thread=GetWindowThreadProcessId(h,out var pid);
        if(thread==0||pid==Environment.ProcessId&&!AppDomain.CurrentDomain.FriendlyName.StartsWith("DeskPilot.Tests",StringComparison.Ordinal)||ImagePath(pid) is not {} path)return null;
        string title=WindowCaption(h),kind=ClassOf(h);
        if(WindowContext.Protected(Path.GetFileNameWithoutExtension(path),title,kind))return null;
        var app=AppSpec.All.FirstOrDefault(a=>a.MatchesPath(path)&&Owns(a,h));
        if(app==null&&path.Equals(AppSpec.SystemFile("ApplicationFrameHost.exe"),StringComparison.OrdinalIgnoreCase))
            app=AppSpec.All.FirstOrDefault(a=>a.Family!=null&&Owns(a,h));
        var context=new WindowContext(h,pid,thread,title.GetHashCode(),app);
        return context.Valid?context:null;
    }
    internal static bool IsContextCurrent(WindowContext target,bool anyTitle=false){
        var h=target.Window;
        return h!=0&&IsWindowVisible(h)&&!IsIconic(h)&&GetAncestor(h,2)==h&&
            GetWindowThreadProcessId(h,out uint pid)==target.ThreadId&&pid==target.Pid&&
            (anyTitle||WindowCaption(h).GetHashCode()==target.TitleStamp)&&(target.App==null||Owns(target.App,h));
    }
}
