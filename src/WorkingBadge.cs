using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace DeskPilot;

// Separate from the input form so the target keeps keyboard focus and every
// pixel under the badge remains clickable, including the browser's tab strip.
internal sealed class WorkingBadge:GlassLayer
{
    [DllImport("user32.dll")] static extern bool SetWindowPos(nint window,nint after,int x,int y,int w,int h,uint flags);
    const uint NoActivate=0x10,ShowLayer=0x40,HideLayer=0x80,KeepBounds=3;
    internal WorkingBadge(){TopMost=false;} // SetWindowPos below uses SWP_NOACTIVATE.
    string? last;
    Rectangle bounds;
    internal bool Showing=>last!=null;
    // The drawn shape, without its shadow.
    internal static Rectangle Face(Rectangle view)=>Rectangle.FromLTRB(view.Left+view.Width*6/194,view.Top+view.Height*5/54,view.Right-view.Width*6/194,view.Bottom-view.Height*9/54);
    internal static int Dots(long ms)=>1+(int)(ms/400%3);
    internal static string Caption(long ms)=>"Working"+new string('.',Dots(ms));

    internal void UpdateView(Rectangle work,int dpi,long ms,string? waiting=null,string activity="Working",string? estimate=null){
        int D(int n)=>(int)Math.Round(n*dpi/96d);
        var next=Workspace.DockBounds(work,new Size(D(waiting==null&&estimate==null?194:238),D(54)),D(12));
        string label=waiting??activity+Dots(ms)+estimate;
        if(label==last&&next==bounds)return;
        bool show=!Showing||bounds!=next;
        Present(next,g=>Draw(g,next.Size,waiting,Dots(ms),activity,estimate));
        // Explicit SWP_NOACTIVATE even on the first display of a new handle.
        if(show&&!SetWindowPos(Handle,-1,0,0,0,0,KeepBounds|NoActivate|ShowLayer))
            throw new InvalidOperationException("Cannot display the working indicator.");
        last=label;bounds=next;
        SharedMouse.Live?.Button(Face(next));
    }
    public void Dismiss(){
        if(Showing&&IsHandleCreated)SetWindowPos(Handle,0,0,0,0,0,KeepBounds|NoActivate|HideLayer|4);
        last=null;
        SharedMouse.Live?.Button(Rectangle.Empty);
    }
    internal static void Draw(Graphics g,Size size,string? waiting,int dots,string activity="Working",string? estimate=null){
        var state=g.Save();
        float width=waiting==null&&estimate==null?194:238;
        g.ScaleTransform(size.Width/width,size.Height/54f);
        g.SmoothingMode=SmoothingMode.AntiAlias;
        g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        for(int i=5;i>0;i--)Flight.Fill(g,new(6-i,8-i,width-12+i*2,40+i*2),20+i,Color.FromArgb(10,12,12,30));
        using var outline=Flight.Round(new(6,5,width-12,40),20);
        using var fill=new LinearGradientBrush(new RectangleF(6,5,width-12,40),Color.FromArgb(223,44,40,67),Color.FromArgb(215,21,22,33),8f);
        using var edge=new Pen(Color.FromArgb(145,Flight.Violet),1f);
        g.FillPath(fill,outline);g.DrawPath(edge,outline);
        Flight.Plane(g,new(19,14,22,22));
        using var ink=new SolidBrush(Flight.Ink);
        using var lilac=new SolidBrush(Flight.Violet);
        using var face=new Font("Segoe UI Semibold",13,FontStyle.Regular,GraphicsUnit.Pixel);
        using var name=new Font("Segoe UI",9,FontStyle.Bold,GraphicsUnit.Pixel);
        using var nameInk=new SolidBrush(Color.FromArgb(215,207,249));
        using var center=new StringFormat{LineAlignment=StringAlignment.Center,FormatFlags=StringFormatFlags.NoWrap};
        g.DrawString(estimate==null?"DESKPILOT ROBOT":"DESKPILOT   /   "+estimate,name,nameInk,new RectangleF(46,8,width-58,14),center);
        g.DrawString(waiting??activity,face,ink,new RectangleF(46,19,width-(estimate!=null?121:58),21),center);
        if(waiting==null){
            for(int i=0;i<dots;i++)g.FillEllipse(lilac,width-75+5*i,32,2.6f,2.6f);
            using var small=new Font("Segoe UI",11,FontStyle.Regular,GraphicsUnit.Pixel);
            using var soft=new SolidBrush(Color.FromArgb(221,219,244));
            using var rim=new Pen(Color.FromArgb(93,Flight.Soft));
            using var key=Flight.Round(new(width-55,15,33,20),6);
            g.DrawPath(rim,key);
            center.Alignment=StringAlignment.Center;
            g.DrawString("Esc",small,soft,new RectangleF(width-55,14,33,21),center);
        }
        g.Restore(state);
    }
}
