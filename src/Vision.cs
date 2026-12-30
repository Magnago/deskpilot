using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text.Json;
namespace DeskPilot;

// A stale observation must invalidate the entire plan. Never retry a click or keystroke here.
internal sealed class StaleCapture(string message):Exception(message);
internal sealed record Frame(nint Handle, uint Pid, Rectangle Bounds,Size ImageSize,byte[] Jpeg)
{
    // Set when an open menu is part of the view: the task window without that menu.
    internal Rectangle? Host{get;init;}
    [DllImport("user32.dll")] static extern bool GetWindowRect(nint hwnd,out RECT rect);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(nint hwnd,out uint pid);
    [DllImport("user32.dll")] static extern bool PrintWindow(nint hwnd,nint dc,uint flags);
    [DllImport("user32.dll")] static extern bool IsIconic(nint hwnd);
    [StructLayout(LayoutKind.Sequential)] struct RECT{public int Left,Top,Right,Bottom;}
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(nint window,int attribute,out RECT r,int size);
    internal static Rectangle VisibleDocument(nint hwnd,Rectangle area){
        // Native window captures can omit the non-client resize border.
        // Use a single on-screen intersection for the UIA scan, video and
        // still-frame coordinate system. Never enlarge the page rectangle.
        if(DwmGetWindowAttribute(hwnd,9,out var r,Marshal.SizeOf<RECT>())!=0)return area;
        return Rectangle.Intersect(area,Rectangle.FromLTRB(r.Left,r.Top,r.Right,r.Bottom));
    }
    internal static Rectangle Rect(nint hwnd){
        if(!GetWindowRect(hwnd,out var r))return Rectangle.Empty;
        return Rectangle.FromLTRB(r.Left,r.Top,r.Right,r.Bottom);
    }
    public bool SameWindow(){
        GetWindowThreadProcessId(Handle,out var pid);
        return pid==Pid&&Desktop.InFront(Handle)&&!IsIconic(Handle)&&Rect(Handle)==(Host??Bounds);
    }
    internal static void ValidateSnapshot(nint expected,uint pid,Rectangle bounds,nint foreground,uint owner,
        Rectangle actual,bool minimized){
        if(expected==0||foreground!=expected||owner!=pid||minimized||actual!=bounds)
            throw new StaleCapture("Window changed during capture. Discarded the frame.");
    }
    public static Frame Capture(WindowContext expected,Rectangle? area=null,Rectangle[]? hidden=null)=>
        Snapshot(expected,area,hidden,null).View;

    // A requested image and the evidence used to validate it must come from
    // the same print. Only the reduced JPEG view may enter the planner.
    internal static (Frame View,byte[]? Pixels,Rectangle Region) Snapshot(WindowContext expected,Rectangle? area,
        Rectangle[]? hidden,Rectangle? selection,string? captureGoal=null,CancellationToken stop=default){
        var hwnd=expected.Window;
        if(!Desktop.InFront(hwnd)||!expected.Alive)throw new StaleCapture("View changed before capture.");
        var bounds=Rect(hwnd);
        if(bounds.Width<80||bounds.Height<80||!Screen.AllScreens.Any(s=>s.Bounds.IntersectsWith(bounds)))
            throw new StaleCapture("Waiting for visible window bounds.");
        if(bounds.Width>7680||bounds.Height>4320)throw new Handoff("Window too large to capture.");
        var menus=Desktop.Popups(hwnd);
        var view=menus.Aggregate(bounds,(all,m)=>Rectangle.Union(all,m.Area));
        if(view.Width>7680||view.Height>4320){view=bounds;menus=[];}
        var page=area??view;
        if(!view.Contains(page))throw new StaleCapture("The selected area moved.");
        var original=Print(hwnd,bounds.Size)??throw new StaleCapture("Window could not provide a frame.");
        using var release=new Holder(()=>original.Dispose());
        if(menus.Count>0){
            var whole=new Bitmap(view.Width,view.Height,PixelFormat.Format24bppRgb);
            using(var g=Graphics.FromImage(whole)){
                g.Clear(Color.DimGray);
                g.DrawImageUnscaled(original,bounds.Left-view.Left,bounds.Top-view.Top);
                foreach(var (menu,_) in menus){
                    var at=Rect(menu);
                    using var shown=at.Width is >0 and <=3840&&at.Height is >0 and <=2160?Print(menu,at.Size):null;
                    if(shown==null||Inked(shown) is not {Width:>0} ink)continue;
                    g.DrawImage(shown,new Rectangle(at.Left+ink.X-view.Left,at.Top+ink.Y-view.Top,ink.Width,ink.Height),ink,GraphicsUnit.Pixel);
                }
            }
            original.Dispose();original=whole;
        }
        if(hidden is {Length:>0})using(var g=Graphics.FromImage(original))foreach(var box in hidden){
            var r=box;r.Offset(-view.Left,-view.Top);
            g.FillRectangle(Brushes.DimGray,r);
        }
        var crop=page;crop.Offset(-view.Left,-view.Top);
        using var part=area.HasValue?original.Clone(crop,original.PixelFormat):null;
        var result=Encode(part??original,hwnd,expected.Pid,page)with{Host=menus.Count>0?bounds:null};
        byte[]? pixels=null;
        var chosen=selection??Rectangle.Empty;
        if(selection is {} region){
            if(area!=null||menus.Count>0||!bounds.Contains(region)||region.Width<=0||region.Height<=0)
                throw new StaleCapture("Selection is outside the original document.");
            if(captureGoal!=null&&hidden!=null)
                chosen=CaptureEdges.Refine(original,bounds,region,hidden,captureGoal,stop);
            region.Offset(-bounds.X,-bounds.Y);
            using var exact=original.Clone(region,original.PixelFormat);
            using var buffer=new MemoryStream();
            exact.Save(buffer,ImageFormat.Png);
            pixels=buffer.ToArray();
        }
        GetWindowThreadProcessId(hwnd,out var owner);
        ValidateSnapshot(hwnd,expected.Pid,bounds,Desktop.InFront(hwnd)?hwnd:0,owner,Rect(hwnd),IsIconic(hwnd));
        return (result,pixels,chosen);
    }
    sealed class Holder(Action end):IDisposable{public void Dispose()=>end();}
    static Bitmap? Print(nint hwnd,Size size){
        var image=new Bitmap(size.Width,size.Height,PixelFormat.Format24bppRgb);
        bool ok;
        using(var g=Graphics.FromImage(image)){
            var dc=g.GetHdc();
            try{ok=PrintWindow(hwnd,dc,2);}finally{g.ReleaseHdc(dc);}
        }
        if(ok)return image;
        image.Dispose();return null;
    }
    // Transparent shadows around modern menus print as solid black edges.
    internal static Rectangle Inked(Bitmap image){
        bool Row(int y){for(int x=0;x<image.Width;x+=3)if((image.GetPixel(x,y).ToArgb()&0xffffff)!=0)return true;return false;}
        bool Column(int x){for(int y=0;y<image.Height;y+=3)if((image.GetPixel(x,y).ToArgb()&0xffffff)!=0)return true;return false;}
        int top=0,bottom=image.Height-1,left=0,right=image.Width-1;
        while(top<=bottom&&!Row(top))top++;
        while(bottom>top&&!Row(bottom))bottom--;
        if(top>bottom)return Rectangle.Empty;
        while(left<right&&!Column(left))left++;
        while(right>left&&!Column(right))right--;
        return Rectangle.FromLTRB(left,top,right+1,bottom+1);
    }
    public static Frame Encode(Bitmap original,nint hwnd,uint pid,Rectangle bounds){
        var factor=Math.Min(1,Math.Min(1280d/original.Width,920d/original.Height));
        using var small=new Bitmap((int)Math.Round(original.Width*factor),(int)Math.Round(original.Height*factor),PixelFormat.Format24bppRgb);
        using(var g=Graphics.FromImage(small)){
            g.InterpolationMode=InterpolationMode.HighQualityBicubic;
            g.DrawImage(original,0,0,small.Width,small.Height);
        }
        using var buffer=new MemoryStream();
        small.Save(buffer,ImageFormat.Jpeg);
        return new(hwnd,pid,bounds,small.Size,buffer.ToArray());
    }

    public static bool Similar(byte[] previous,byte[] current,Rectangle? box=null,double maxChanged=.08){
        if(box==null&&previous.AsSpan().SequenceEqual(current))return true;
        using var a=new Bitmap(new MemoryStream(previous));using var b=new Bitmap(new MemoryStream(current));
        if(a.Size!=b.Size)return false;
        var rect=Rectangle.Intersect(new Rectangle(Point.Empty,a.Size),box??new Rectangle(Point.Empty,a.Size));
        int delta=0,count=0;
        for(int y=rect.Top;y<rect.Bottom;y+=Math.Max(1,rect.Height/65))
            for(int x=rect.Left;x<rect.Right;x+=Math.Max(1,rect.Width/90)){
                var p=a.GetPixel(x,y);var q=b.GetPixel(x,y);count++;
                if(Math.Abs(p.R-q.R)+Math.Abs(p.G-q.G)+Math.Abs(p.B-q.B)>90)delta++;
            }
        return count>0 && delta<=count*maxChanged;
    }
}
