using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
namespace DeskPilot;

// The model chooses a public display name. It never provides a path,
// shortcut, protocol, command line, working directory, or process id.
internal sealed record AppSpec(string Name,string? Exe=null,string? Package=null,string? Family=null,bool IsBrowser=false,bool LocalEditor=false,string? RootClass=null)
{
    internal static string SystemFile(string file)=>Path.Combine(Environment.SystemDirectory,file);
    static string Windows(string file)=>Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),file);
    static string Program(string file){
        var a=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),file);
        var b=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),file);
        return File.Exists(a)||!File.Exists(b)?a:b;
    }
    static string Office(string file)=>Program(@"Microsoft Office\root\Office16\"+file+".exe");
    static IEnumerable<AppSpec> Catalog(){
        yield return new("Calculator",SystemFile("calc.exe"),Family:"Microsoft.WindowsCalculator");
        yield return new("Notepad",SystemFile("notepad.exe"),Family:"Microsoft.WindowsNotepad",LocalEditor:true);
        yield return new("Character Map",SystemFile("charmap.exe"));
        yield return new("File Explorer",Windows("explorer.exe"),RootClass:"CabinetWClass");
        yield return new("Settings",Windows(@"ImmersiveControlPanel\SystemSettings.exe"),
            "windows.immersivecontrolpanel_cw5n1h2txyewy!microsoft.windows.immersivecontrolpanel");
        yield return new("Paint",Package:"Microsoft.Paint_8wekyb3d8bbwe!App",Family:"Microsoft.Paint",LocalEditor:true);
        yield return new("Clock",Package:"Microsoft.WindowsAlarms_8wekyb3d8bbwe!App",Family:"Microsoft.WindowsAlarms");
        yield return new("Photos",Package:"Microsoft.Windows.Photos_8wekyb3d8bbwe!App",Family:"Microsoft.Windows.Photos");
        yield return new("Microsoft Store",Package:"Microsoft.WindowsStore_8wekyb3d8bbwe!App",Family:"Microsoft.WindowsStore");
        yield return new("Teams",Package:"MSTeams_8wekyb3d8bbwe!MSTeams",Family:"MSTeams");
        yield return new("Outlook",Package:"Microsoft.OutlookForWindows_8wekyb3d8bbwe!Microsoft.OutlookforWindows",Family:"Microsoft.OutlookForWindows");
        yield return new("Word",Office("WINWORD"),LocalEditor:true);
        yield return new("Excel",Office("EXCEL"),LocalEditor:true);
        yield return new("PowerPoint",Office("POWERPNT"),LocalEditor:true);
        yield return new("OneNote",Office("ONENOTE"));
        yield return new("Chrome",Program(@"Google\Chrome\Application\chrome.exe"),IsBrowser:true);
        yield return new("Edge",Program(@"Microsoft\Edge\Application\msedge.exe"),IsBrowser:true);
        yield return new("Firefox",Program(@"Mozilla Firefox\firefox.exe"),IsBrowser:true);
        yield return new("VLC",Program(@"VideoLAN\VLC\vlc.exe"));
        var blender=Program("Blender Foundation");
        if(Directory.Exists(blender)){
            var latest=Directory.EnumerateDirectories(blender,"Blender *").OrderDescending()
                .Select(d=>Path.Combine(d,"blender.exe")).FirstOrDefault(File.Exists);
            if(latest!=null)yield return new("Blender",latest);
        }
    }
    public static readonly AppSpec[] All=Catalog().ToArray();
    public static AppSpec? ByName(string? name)=>All.SingleOrDefault(a=>a.Name.Equals(name,StringComparison.OrdinalIgnoreCase));
    public bool MatchesPath(string? path){
        if(string.IsNullOrWhiteSpace(path))return false;
        if(Exe!=null&&string.Equals(path,Exe,StringComparison.OrdinalIgnoreCase))return true;
        if(Family==null)return false;
        var folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"WindowsApps",Family+"_");
        if(!path.StartsWith(folder,StringComparison.OrdinalIgnoreCase))return false;
        var package=path[folder.Length..].Split('\\')[0];
        return package.EndsWith("__8wekyb3d8bbwe",StringComparison.OrdinalIgnoreCase)&&
            !path.Contains("..")&&path.EndsWith(".exe",StringComparison.OrdinalIgnoreCase);
    }
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode)]
    static extern int GetPackagesByPackageFamily(string family,ref uint count,nint names,ref uint length,nint buffer);
    // Only offer what this computer has. A missing program should never cost a decision.
    internal bool Installed{get{
        if(Package==null)return File.Exists(Exe);
        uint count=0,length=0;
        GetPackagesByPackageFamily(Package.Split('!')[0],ref count,0,ref length,0);
        return count>0;
    }}
    public void Start(){
        if(!All.Any(spec=>ReferenceEquals(spec,this)))throw new InvalidOperationException("Unknown application.");
        if(Package!=null){
            var activator=(IActivation)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("45BA127D-10A8-46EA-8AB7-56EA9078943C"),true)!)!;
            try{
                if(activator.ActivateApplication(Package,null,0,out _)<0)
                    throw new InvalidOperationException(Name+" is unavailable. Check that the app is installed.");
            }finally{Marshal.FinalReleaseComObject(activator);}
        }else{
            if(!File.Exists(Exe))throw new InvalidOperationException(Name+" was not found in its standard installation folder.");
            var start=new ProcessStartInfo(Exe){UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(Exe)!};
            Process.Start(start)?.Dispose();
        }
    }
    [ComImport,Guid("2e941141-7f97-4756-ba1d-9decde894a3d"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IActivation{
        [PreserveSig]int ActivateApplication([MarshalAs(UnmanagedType.LPWStr)]string id,
            [MarshalAs(UnmanagedType.LPWStr)]string? args,uint options,out uint pid);
    }
}
internal sealed partial class Desktop
{
    [DllImport("user32.dll")] static extern bool EnumChildWindows(nint parent,WindowVisitor visitor,nint data);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetClassName(nint hwnd,StringBuilder name,int max);
    static string ClassOf(nint hwnd){
        var b=new StringBuilder(256);GetClassName(hwnd,b,b.Capacity);return b.ToString();
    }
    [DllImport("kernel32.dll")]
    static extern Microsoft.Win32.SafeHandles.SafeProcessHandle OpenProcess(uint access,bool inherit,uint pid);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode)]
    static extern bool QueryFullProcessImageName(Microsoft.Win32.SafeHandles.SafeProcessHandle process,
        uint flags,StringBuilder name,ref int length);
    internal static string? ImagePath(uint id){
        if(id==0)return null;
        // PROCESS_QUERY_LIMITED_INFORMATION reads the image path without
        // walking a browser's loaded modules. Do not cache PID ownership.
        using var handle=OpenProcess(0x1000,false,id);
        if(handle.IsInvalid)return null;
        int size=1024;
        var path=new StringBuilder(size);
        return QueryFullProcessImageName(handle,0,path,ref size)?path.ToString():null;
    }
    internal static bool Owns(AppSpec app,nint hwnd){
        if(hwnd==0||!IsWindowVisible(hwnd)||IsIconic(hwnd))return false;
        if(app.RootClass!=null&&ClassOf(hwnd)!=app.RootClass)return false;
        static string? PathOf(nint h){
            GetWindowThreadProcessId(h,out var id);
            var path=ImagePath(id);
            return GetWindowThreadProcessId(h,out var current)!=0&&current==id?path:null;
        }
        var path=PathOf(hwnd);
        if(app.MatchesPath(path))return true;
        if(!string.Equals(path,AppSpec.SystemFile("ApplicationFrameHost.exe"),StringComparison.OrdinalIgnoreCase))return false;
        bool found=false;
        EnumChildWindows(hwnd,(child,_)=>{
            if(IsWindowVisible(child)&&app.MatchesPath(PathOf(child)))found=true;
            return !found;
        },0);
        return found;
    }
    internal bool NewWindow{get;private set;}
    public async Task<nint> OpenApp(AppSpec app,nint owner,bool observationOnly=false){
        stop.ThrowIfCancellationRequested();
        if(!InFront(owner))throw new InvalidOperationException("Return to DeskPilot before launching an application.");
        var old=new HashSet<nint>();
        EnumWindows((h,_)=>{if(IsWindowVisible(h))old.Add(h);return true;},0);
        stop.ThrowIfCancellationRequested();
        app.Start();
        var launched=Environment.TickCount64;
        // Another window can surface by itself while a program starts. Only the user's own input counts.
        // With a shared mouse, moving it means nothing. Only wait until a click elsewhere is over.
        bool Interrupted()=>SharedMouse.Live is {} mouse?!mouse.Settled(450):QuietFor()+250<Environment.TickCount64-launched;
        for(int i=0;i<110;i++){
            if(pace!=Pace.Robot||i>0)await Task.Delay(120,stop);
            var foreground=Front();
            if(Owns(app,foreground)){
                // A passive request still checks focus, window identity and live controls
                // again before dispatch and after the response.
                if(pace!=Pace.Robot)await Task.Delay(observationOnly?240:460,stop);
                if(InFront(foreground)&&Owns(app,foreground)){
                    NewWindow=!old.Contains(foreground);
                    return foreground;
                }
            }else if((foreground==owner||!Interrupted())&&i%5==3){
                nint fresh=0;
                EnumWindows((h,_)=>{
                    // Skip windows that are not on screen yet or that still wait for their frame.
                    if(!old.Contains(h)&&Owns(app,h)&&ClassOf(h)!="Windows.UI.Core.CoreWindow"&&
                       !(DwmGetWindowAttribute(h,14,out var cloaked,4)==0&&cloaked!=0))fresh=h;
                    return fresh==0;
                },0);
                if(fresh!=0&&!stop.IsCancellationRequested){
                    Raise(fresh);launched=Environment.TickCount64;
                }
            }else if(SharedMouse.Live==null&&foreground!=0&&foreground!=owner&&old.Contains(foreground)&&Interrupted()){
                throw new OperatorIntervention("Focus changed during launch.");
            }
        }
        throw new Reobserve("Could not verify the window for "+app.Name+". Check whether it is already open.");
    }
}
