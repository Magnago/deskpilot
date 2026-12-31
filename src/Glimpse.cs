using System.ComponentModel;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace DeskPilot;

// A coarse look at the page while it glides, about ten times quicker than a full picture.
// It is compared on this computer only. It is never stored, encoded or sent.
internal sealed class Glimpse(Rectangle area,byte[] points)
{
    const int Step=6;
    internal Rectangle Area=>area;
    // Leaves out the tab strip and address bar, where the status badge is drawn.
    internal static Glimpse? Take(Rectangle window){
        var area=Rectangle.Intersect(Rectangle.FromLTRB(window.Left,window.Top+window.Height*15/100,window.Right,window.Bottom-window.Height*4/100),
            SystemInformation.VirtualScreen);
        if(area.Width<120||area.Height<120)return null;
        try{
            using var image=new Bitmap(area.Width,area.Height,PixelFormat.Format32bppRgb);
            using(var g=Graphics.FromImage(image))g.CopyFromScreen(area.Location,Point.Empty,area.Size);
            var data=image.LockBits(new(Point.Empty,image.Size),ImageLockMode.ReadOnly,PixelFormat.Format32bppRgb);
            try{
                var points=new byte[(area.Height+Step-1)/Step*((area.Width+Step-1)/Step)];
                var row=new byte[area.Width*4];int n=0;
                for(int y=0;y<area.Height;y+=Step){
                    Marshal.Copy(data.Scan0+y*data.Stride,row,0,row.Length);
                    for(int x=0;x<area.Width;x+=Step)points[n++]=(byte)((row[x*4]+row[x*4+1]*2+row[x*4+2])/4);
                }
                return new(area,points);
            }finally{image.UnlockBits(data);}
        }catch(Exception e)when(e is Win32Exception or ExternalException or ArgumentException){return null;}
    }
    internal bool Same(Glimpse other){
        if(other.Area!=area)return false;
        int changed=0;
        for(int i=0;i<points.Length;i++)if(Math.Abs(points[i]-other.Points[i])>24)changed++;
        return changed<=points.Length*.003;
    }
    internal byte[] Points=>points;
    // True once the page has moved away from the first look and then stayed still.
    // Null when it cannot tell, so that the caller falls back to full pictures.
    internal async Task<bool?> Rest(Func<Glimpse?> look,Func<long> clock,CancellationToken stop,int quiet=70,int patience=320,int limit=900){
        long began=clock(),still=began;
        Glimpse last=this;
        while(clock()-began<limit){
            await Task.Delay(12,stop);
            if(look() is not {} next||next.Area!=area)return null;
            if(!next.Same(last)){still=clock();last=next;continue;}
            // Slow drift adds up even when no single step is visible.
            if(clock()-still>=quiet&&(!next.Same(this)||clock()-began>=patience))return true;
        }
        return false;
    }
}
