using System.Runtime.InteropServices;
namespace DeskPilot;

// Draws the smooth outline and shadow behind the bar. A window region can only cut
// hard pixel edges, so the bar sits just inside this layer and shares its color.
internal sealed class Backplate:GlassLayer
{
    [DllImport("user32.dll")] static extern bool SetWindowPos(nint window,nint after,int x,int y,int w,int h,uint flags);
    [DllImport("user32.dll",EntryPoint="GetWindowLongPtrW")] static extern nint WindowLong(nint window,int index);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(nint window);
    [DllImport("user32.dll")] static extern bool IsIconic(nint window);
    const uint Quiet=0x10|0x400,KeepBounds=3;
    (Size Size,float Radius,bool Lit,bool Light,bool Glass) drawn;
    readonly Frost frost=new();
    bool shown;
    internal const int Side=22,Above=14,Below=30;
    internal static Rectangle Around(Rectangle bar,float scale)=>Rectangle.FromLTRB(
        bar.Left-(int)(Side*scale),bar.Top-(int)(Above*scale),bar.Right+(int)(Side*scale),bar.Bottom+(int)(Below*scale));
    internal void Follow(nint bar,Rectangle bounds,float radius,float scale,bool lit){
        if(!IsWindowVisible(bar)||IsIconic(bar)){Conceal();return;}
        var area=Around(bounds,scale);
        var next=(bounds.Size,radius,lit,Look.Light,Look.Glass);
        if(next!=drawn||!shown){
            Present(area,g=>Stretch(g,area.Size,Tile(radius,scale,lit),Corners(radius,scale)));
            drawn=next;
        }
        bool top=((long)WindowLong(bar,-20)&8)!=0;
        if(((long)WindowLong(Handle,-20)&8)!=0!=top)SetWindowPos(Handle,top?-1:-2,0,0,0,0,KeepBounds|Quiet);
        SetWindowPos(Handle,bar,area.X,area.Y,0,0,1|Quiet|0x40);
        frost.Follow(Handle,bounds,radius);
        shown=true;
    }
    // Only the corners differ between sizes, so one small drawing serves every frame.
    Bitmap? tile;
    (float,float,bool,bool,bool) tileKey;
    Bitmap Tile(float radius,float scale,bool lit){
        if(tile!=null&&tileKey==(radius,scale,lit,Look.Light,Look.Glass))return tile;
        int core=2*(int)Math.Ceiling(radius)+2;
        var bar=new Rectangle((int)(Side*scale),(int)(Above*scale),core+2*(int)(Below*scale),core+2*(int)(Below*scale));
        var next=new Bitmap(Around(bar,scale).Width,Around(bar,scale).Height,System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
        using(var g=Graphics.FromImage(next))Draw(g,bar,radius,scale,lit,Look.Glass?0:1);
        tile?.Dispose();tile=next;tileKey=(radius,scale,lit,Look.Light,Look.Glass);
        return next;
    }
    // Shadow plus curve on each side. The shadow is deeper below than above.
    static Padding Corners(float radius,float scale){
        int curve=(int)Math.Ceiling(radius),side=(int)(Side*scale)+curve;
        return new(side,(int)(Above*scale)+curve,side,(int)(Below*scale)+curve);
    }
    internal static void Stretch(Graphics g,Size size,Bitmap tile,Padding keep){
        g.CompositingMode=System.Drawing.Drawing2D.CompositingMode.SourceCopy;
        g.InterpolationMode=System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
        g.PixelOffsetMode=System.Drawing.Drawing2D.PixelOffsetMode.Half;
        // A bar smaller than the drawing keeps its ends and drops the middle.
        int[] Cuts(int to,int from,int a,int b){int over=Math.Max(0,a+b-to);a-=over/2;b-=over-over/2;return [0,a,to-b,to,0,a,from-b,from];}
        var x=Cuts(size.Width,tile.Width,keep.Left,keep.Right);var y=Cuts(size.Height,tile.Height,keep.Top,keep.Bottom);
        static int Middle(int[] cut)=>cut[6]>cut[5]?(cut[5]+cut[6])/2:cut[5]-1;
        for(int i=0;i<3;i++)for(int j=0;j<3;j++){
            var to=Rectangle.FromLTRB(x[i],y[j],x[i+1],y[j+1]);
            var from=Rectangle.FromLTRB(x[i+4],y[j+4],x[i+5],y[j+5]);
            if(to.Width<=0||to.Height<=0)continue;
            // Repeat one line from the middle, where the shadow is straight.
            if(from.Width<=0||i==1)from=new(Middle(x),from.Y,1,from.Height);
            if(from.Height<=0||j==1)from=new(from.X,Middle(y),from.Width,1);
            g.DrawImage(tile,to,from,GraphicsUnit.Pixel);
        }
    }
    protected override void Dispose(bool disposing){
        if(disposing){tile?.Dispose();frost.Dispose();}
        base.Dispose(disposing);
    }
    internal void Conceal(){
        if(shown&&IsHandleCreated)SetWindowPos(Handle,0,0,0,0,0,KeepBounds|Quiet|4|0x80);
        shown=false;frost.Conceal();
    }
    internal static void Draw(Graphics g,RectangleF bar,float radius,float scale,bool lit,double body=1){
        g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        for(int i=11;i>=0;i--){
            float grow=i*1.8f*scale;
            var soft=RectangleF.Inflate(bar,grow-3*scale,grow-3*scale);soft.Offset(0,7*scale);
            Flight.Fill(g,soft,radius+grow,Color.FromArgb(3+(11-i)/2,8,8,24));
        }
        if(body<1)Hollow(g,bar,radius);
        var edge=lit?Look.Pick(0x7d74b8,0xa99cf0):Look.Pick(0x45455c,0xcfcbe2);
        var inner=RectangleF.Inflate(bar,-scale,-scale);
        // The outline is a ring, so nothing of it shows through the glass.
        using(var ring=Flight.Round(bar,radius))using(var hole=Flight.Round(inner,radius-scale))using(var ink=new SolidBrush(edge)){
            ring.AddPath(hole,false);g.FillPath(ink,ring);
        }
        if(body>0)Flight.Fill(g,inner,radius-scale,Color.FromArgb((int)Math.Round(255*body),Flight.Shell));
    }
    // Clears the shadow from under a see-through surface.
    internal static void Hollow(Graphics g,RectangleF box,float radius){
        var mode=g.CompositingMode;
        g.CompositingMode=System.Drawing.Drawing2D.CompositingMode.SourceCopy;
        Flight.Fill(g,box,radius,Color.Transparent);
        g.CompositingMode=mode;
    }
}
