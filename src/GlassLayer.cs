using System.Drawing.Imaging;
using System.Runtime.InteropServices;
namespace DeskPilot;

// Per-pixel alpha without a color key. Input passes through even the opaque parts.
internal abstract class GlassLayer:Form
{
    [StructLayout(LayoutKind.Sequential,Pack=1)]
    struct Blend{public byte Op,Flags,Alpha,Format;}
    [DllImport("user32.dll",SetLastError=true)] static extern bool UpdateLayeredWindow(
        nint window,nint screen,ref Point origin,ref Size size,nint dc,ref Point source,uint key,ref Blend blend,uint flags);
    [DllImport("gdi32.dll")] static extern nint CreateCompatibleDC(nint source);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(nint dc);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(nint obj);
    [DllImport("gdi32.dll")] static extern nint SelectObject(nint dc,nint bitmap);
    protected override bool ShowWithoutActivation=>true;
    protected override CreateParams CreateParams{
        get{var cp=base.CreateParams;cp.ExStyle|=0x08000000|0x80|0x20|0x80000;return cp;}
    }
    protected GlassLayer(){
        FormBorderStyle=FormBorderStyle.None;ShowInTaskbar=false;TopMost=true;
        StartPosition=FormStartPosition.Manual;AutoScaleMode=AutoScaleMode.None;
        Size=new Size(1,1);
    }
    protected void Present(Rectangle rect,Action<Graphics> render,byte alpha=255){
        if(IsDisposed||rect.Width<=0||rect.Height<=0)return;
        using var frame=new Bitmap(rect.Width,rect.Height,PixelFormat.Format32bppPArgb);
        using(var g=Graphics.FromImage(frame)){
            g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            render(g);
        }
        var dc=CreateCompatibleDC(0);
        if(dc==0)throw new InvalidOperationException("Unable to prepare a visual guide.");
        nint obj=0,prev=0;
        try{
            obj=frame.GetHbitmap(Color.FromArgb(0));
            prev=SelectObject(dc,obj);
            var origin=rect.Location;var size=rect.Size;var source=Point.Empty;
            var blend=new Blend{Alpha=alpha,Format=1};
            if(!UpdateLayeredWindow(Handle,0,ref origin,ref size,dc,ref source,0,ref blend,2))
                throw new InvalidOperationException("Unable to display the visual guide.");
        }finally{
            if(prev!=0)SelectObject(dc,prev);
            if(obj!=0)DeleteObject(obj);
            DeleteDC(dc);
        }
    }
}
