using System.Runtime.InteropServices;
namespace DeskPilot;

// Menus, dropdown lists and floating toolbars are separate borderless windows owned by
// the task window. They are part of what the user sees, so they belong in the same view.
internal sealed partial class Desktop
{
    [DllImport("user32.dll",EntryPoint="GetWindowLongPtrW")] static extern nint WindowLong(nint hwnd,int index);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(nint hwnd,int attribute,out int value,int size);
    internal static bool FloatingStyle(string kind,long style,long extended)=>
        kind=="#32768"||(style&0x80000000L)!=0&&(style&0x00C00000L)!=0x00C00000L&&
        (extended&0x08000080L)!=0&&(extended&0x20)==0&&
        !kind.StartsWith("tooltips_class",StringComparison.OrdinalIgnoreCase)&&
        kind is not ("MSO_BORDEREFFECT_WINDOW_CLASS" or "SysShadow" or "OfficeTooltip" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd");
    static bool Floating(nint h)=>h!=0&&IsWindowVisible(h)&&
        FloatingStyle(ClassOf(h),WindowLong(h,-16),WindowLong(h,-20))&&
        !(DwmGetWindowAttribute(h,14,out var cloaked,4)==0&&cloaked!=0);
    // The window that a menu, or a submenu of that menu, was opened from.
    static nint MainOf(nint h){
        for(int i=0;i<6&&Floating(h);i++){
            var owner=GetWindow(h,4);
            if(owner==0)break;
            h=owner;
        }
        return h;
    }
    internal static bool IsPopup(nint h,nint main)=>h!=main&&main!=0&&Floating(h)&&
        (MainOf(h)==main||ClassOf(h)=="#32768"&&GetWindowThreadProcessId(h,out _)==GetWindowThreadProcessId(main,out _));
    // Back to front, so that a submenu is drawn over its parent.
    internal static List<(nint Window,Rectangle Area)> Popups(nint main){
        var found=new List<(nint,Rectangle)>();
        EnumWindows((h,_)=>{
            if(!IsWindowVisible(h)||!IsPopup(h,main))return true;
            var area=Rectangle.Intersect(Frame.Rect(h),SystemInformation.VirtualScreen);
            if(area.Width>=16&&area.Height>=16)found.Add((h,area));
            return true;
        },0);
        found.Reverse();
        return found;
    }
    // The point belongs to the task window or to a menu it opened.
    static bool Hits(nint main,Point p){
        var root=GetAncestor(WindowFromPoint(p),2);
        return root==main||IsPopup(root,main);
    }
    static readonly HashSet<string> MenuKeys=new(StringComparer.OrdinalIgnoreCase){"enter","up","down","left","right","home","end","tab","shift+tab","space"};
}
