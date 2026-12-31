using System.Runtime.InteropServices;

namespace DeskPilot;

// The bar while DeskPilot works: the same shape in the same place, with what it is doing
// instead of the request. Separate from the input form so the target keeps keyboard focus
// and every pixel under it remains clickable, including the browser's tab strip.
internal sealed class WorkingBadge:GlassLayer
{
    [DllImport("user32.dll")] static extern bool SetWindowPos(nint window,nint after,int x,int y,int w,int h,uint flags);
    const uint NoActivate=0x10,ShowLayer=0x40,HideLayer=0x80,KeepBounds=3;
    internal WorkingBadge(){TopMost=false;} // SetWindowPos below uses SWP_NOACTIVATE.
    string? last;
    Rectangle bounds;
    readonly Frost frost=new();
    internal bool Showing=>last!=null;
    internal static int Dots(long ms)=>1+(int)(ms/400%3);
    internal static string Caption(long ms)=>"Working"+new string('.',Dots(ms));

    // face is where the bar rests between tasks.
    internal void UpdateView(Rectangle face,int dpi,long ms,string? waiting=null,string activity="Working",string? estimate=null){
        float scale=dpi/96f;
        var next=Backplate.Around(face,scale);
        string label=(waiting??activity+Dots(ms)+estimate)+(Look.Light?"/":"")+(Look.Glass?"~":"");
        if(label==last&&next==bounds)return;
        bool show=!Showing||bounds!=next;
        Present(next,g=>{
            var bar=new Rectangle(face.X-next.X,face.Y-next.Y,face.Width,face.Height);
            Draw(g,bar,scale,waiting,Dots(ms),activity,estimate,Look.Body);
        });
        // Explicit SWP_NOACTIVATE even on the first display of a new handle.
        if(show&&!SetWindowPos(Handle,-1,0,0,0,0,KeepBounds|NoActivate|ShowLayer))
            throw new InvalidOperationException("Cannot display the working indicator.");
        if(show)frost.Follow(Handle,face,face.Height/2f);
        last=label;bounds=next;
        SharedMouse.Live?.Button(face);
    }
    public void Dismiss(){
        if(Showing&&IsHandleCreated)SetWindowPos(Handle,0,0,0,0,0,KeepBounds|NoActivate|HideLayer|4);
        last=null;frost.Conceal();
        SharedMouse.Live?.Button(Rectangle.Empty);
    }
    internal static void Draw(Graphics g,Rectangle bar,float scale,string? waiting,int dots,string activity="Working",string? estimate=null,double body=1){
        Backplate.Draw(g,bar,bar.Height/2f,scale,true,body);
        var state=g.Save();
        g.TranslateTransform(bar.X,bar.Y);g.ScaleTransform(scale,scale);
        g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAlias;
        float width=bar.Width/scale,height=bar.Height/scale,mid=height/2;
        Flight.Plane(g,new(14,10.5f,21,21));
        using var ink=new SolidBrush(Flight.Ink);
        using var soft=new SolidBrush(Flight.Dim);
        using var face=new Font("Segoe UI",15.3f,FontStyle.Regular,GraphicsUnit.Pixel);
        using var small=new Font("Segoe UI",11.5f,FontStyle.Regular,GraphicsUnit.Pixel);
        using var line=new StringFormat(StringFormat.GenericTypographic){LineAlignment=StringAlignment.Center,
            FormatFlags=StringFormatFlags.NoWrap,Trimming=StringTrimming.EllipsisCharacter};
        float right=width-14;
        if(waiting==null){
            var key=new RectangleF(right-34,mid-10.5f,34,21);
            Flight.Fill(g,key,7,Flight.Active);
            using var center=new StringFormat(line){Alignment=StringAlignment.Center};
            using var lilac=new SolidBrush(Flight.Violet);
            g.DrawString("Esc",small,lilac,key,center);
            right=key.X-10;
        }
        if(estimate!=null&&waiting==null){
            estimate=estimate.Replace(" left","");
            float room=g.MeasureString(estimate,small,PointF.Empty,line).Width+1;
            g.DrawString(estimate,small,soft,new RectangleF(right-room,0,room+2,height),line);
            right-=room+8;
        }
        var label=waiting??activity;
        float wide=Math.Min(g.MeasureString(label,face,PointF.Empty,line).Width+1,right-44);
        g.DrawString(label,face,ink,new RectangleF(44,0,wide+1,height-1),line);
        // Three dots in a wave, only where the words leave room.
        if(waiting==null&&44+wide+24<=right)for(int i=0;i<3;i++){
            using var dot=new SolidBrush(Color.FromArgb(i==dots-1?255:95,Flight.Violet));
            g.FillEllipse(dot,44+wide+6+i*6.5f,mid+2.2f,3.4f,3.4f);
        }
        g.Restore(state);
    }
    protected override void Dispose(bool disposing){
        if(disposing)frost.Dispose();
        base.Dispose(disposing);
    }
}
