using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace DeskPilot;

// Measures how far content moved between two local views of the same window, so a
// reading step that skipped lines can be taken back. Unclear pictures give no answer.
internal static class ScrollShift
{
    const int Columns=32;
    internal readonly record struct Moved(int Shift,int Band);
    static float[,] Rows(Frame frame,out int height){
        using var stream=new MemoryStream(frame.Jpeg);
        using var source=new Bitmap(stream);
        int width=source.Width;height=source.Height;
        var data=source.LockBits(new(0,0,width,height),ImageLockMode.ReadOnly,PixelFormat.Format24bppRgb);
        try{
            var rows=new float[height,Columns];
            var line=new byte[Math.Abs(data.Stride)];
            for(int y=0;y<height;y++){
                Marshal.Copy(data.Scan0+y*data.Stride,line,0,line.Length);
                for(int c=0;c<Columns;c++){
                    int from=c*width/Columns,to=Math.Max(from+1,(c+1)*width/Columns),sum=0;
                    for(int x=from;x<to;x++)sum+=line[x*3]+line[x*3+1]*2+line[x*3+2];
                    rows[y,c]=sum/(4f*(to-from));
                }
            }
            return rows;
        }finally{source.UnlockBits(data);}
    }
    const int Soft=2;
    static float[,] Soften(float[,] rows,int height){
        var soft=new float[height,Columns];
        for(int y=Soft;y<height-Soft;y++)for(int c=0;c<Columns;c++){
            float sum=0;
            for(int i=-Soft;i<=Soft;i++)sum+=rows[y+i,c];
            soft[y,c]=sum/(2*Soft+1);
        }
        return soft;
    }
    // Shift is in image pixels, positive when the page advanced downwards.
    // expected is the usual distance for the ticks sent. It only narrows an unclear match.
    internal static Moved? Measure(Frame before,Frame after,double expected=0,bool section=false){
        if(before.ImageSize!=after.ImageSize||before.Bounds!=after.Bounds)return null;
        var a=Rows(before,out int height);var b=Rows(after,out int other);
        if(height!=other)return null;
        // Toolbars, fixed headers and side panels do not move. Leave them out.
        bool Differs(int y,int c)=>Math.Abs(a[y,c]-b[y,c])>6;
        var changed=new int[Columns];
        for(int y=0;y<height;y++)for(int c=0;c<Columns;c++)if(Differs(y,c))changed[c]++;
        // A named section may move a sparse list with wide blank gutters.
        // This variant can only end local observation, never request input.
        int[] columns=[..Enumerable.Range(0,Columns).Where(c=>changed[c]>height/(section?50:12))];
        if(columns.Length<3)return null;
        // A moving scroll bar must not count as moving text beside a fixed header.
        bool[] active=[..Enumerable.Range(0,height).Select(y=>columns.Any(c=>Differs(y,c)))];
        int top=0,bottom=0;
        for(int y=0,start=-1,end=-1;y<=height;y++){
            if(y<height&&active[y]){if(start<0)start=y;end=y;}
            else if(start>=0&&(y==height||y-end>height/(section?5:12))){
                if(end-start>bottom-top){top=start;bottom=end+1;}
                start=-1;
            }
        }
        int band=bottom-top,least=section?Math.Max(35,height/6):Math.Max(20,band/25);
        if(band<height/4)return null;
        // Captures are resized, so text can land between two rows. Compare softened rows.
        a=Soften(a,height);b=Soften(b,height);
        top+=Soft;bottom-=Soft;
        var costs=new List<(int Shift,double Cost)>();
        for(int shift=3;shift<=band-least-2*Soft;shift++){
            double cost=0,texture=0;
            int rows=bottom-top-shift,step=Math.Max(1,rows/140),used=0;
            for(int y=top;y<top+rows;y+=step){
                foreach(int c in columns){
                    cost+=Math.Abs(a[y+shift,c]-b[y,c]);
                    if(y+1<height)texture+=Math.Abs(b[y+1,c]-b[y,c]);
                }
                used++;
            }
            if(used<8||texture/(used*columns.Length)<.8)continue;
            costs.Add((shift,cost/(used*columns.Length)));
        }
        return Best(costs) is {} clear?new(clear,band):
            expected>0&&Best([..costs.Where(x=>Math.Abs(x.Shift-expected)<=expected*.07)]) is {} near?new(near,band):null;
    }
    static int? Best(List<(int Shift,double Cost)> costs){
        if(costs.Count<20)return null;
        var best=costs.MinBy(x=>x.Cost);
        double usual=costs.Select(x=>x.Cost).Order().ElementAt(costs.Count/2);
        // Repeated rows match at several distances. Then the real one is unknown.
        double rival=costs.Where(x=>Math.Abs(x.Shift-best.Shift)>5).Select(x=>x.Cost).DefaultIfEmpty(double.MaxValue).Min();
        return best.Cost<5&&best.Cost<usual*.35&&rival>best.Cost*1.6+.6?best.Shift:null;
    }
    // Ticks to scroll back when less than 8% of the previous view is still visible.
    internal static int Back(Moved moved,int ticks){
        if(moved.Shift<=0||ticks<2)return 0;
        int kept=moved.Band-moved.Shift;
        if(kept>=moved.Band*.08)return 0;
        return Math.Clamp((int)Math.Ceiling((moved.Band*.12-kept)*ticks/moved.Shift),1,2);
    }
}
