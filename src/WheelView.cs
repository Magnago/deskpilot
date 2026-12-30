using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;

namespace DeskPilot;

// Local to one reading gesture. These frames are never added to the
// planner packet, the session's reading history or a screen recording.
internal sealed class WheelView(Frame initial,Func<Task<Frame?>> sample,Func<bool> ready,Func<long>? clock=null,WheelTrail? trail=null)
{
    const string Stop="Uncertain scroll progress. Inspect the current view before continuing.";
    long Now()=>clock?.Invoke()??Environment.TickCount64;
    Frame previous=initial;
    int distance,largest;

    static bool Matches(Frame a,Frame b)=>a.Host==null&&b.Host==null&&a.Handle==b.Handle&&a.Pid==b.Pid&&
        a.Bounds==b.Bounds&&a.ImageSize==b.ImageSize;
    static byte[] Gray(Frame frame){
        using var stream=new MemoryStream(frame.Jpeg);
        using var image=new Bitmap(stream);
        if(image.Size!=frame.ImageSize)throw new StaleCapture("Reading image changed size.");
        var data=image.LockBits(new(Point.Empty,image.Size),ImageLockMode.ReadOnly,PixelFormat.Format24bppRgb);
        try{
            int w=image.Width,h=image.Height;
            var pixels=new byte[w*h];
            var row=new byte[3*w];
            for(int y=0;y<h;y++){
                Marshal.Copy(data.Scan0+y*data.Stride,row,0,row.Length);
                for(int x=0;x<w;x++){
                    int i=x*3;
                    pixels[y*w+x]=(byte)((row[i]+row[i+1]*2+row[i+2])/4);
                }
            }
            return pixels;
        }finally{image.UnlockBits(data);}
    }

    // Match the same horizontal edges across rows, in either direction.
    // Ignore unchanged chrome and demand a unique displacement across a
    // band of content. Repetitive lists and sparse views may be ambiguous.
    internal static int Shift(Frame before,Frame after,CancellationToken stop){
        stop.ThrowIfCancellationRequested();
        int w=before.ImageSize.Width,h=before.ImageSize.Height;
        if(!Matches(before,after)||w is <160 or >1280||h is <150 or >920||
           before.Jpeg.AsSpan().SequenceEqual(after.Jpeg))return 0;
        var a=Gray(before);
        var b=Gray(after);
        int reach=h*2/3;
        int[] votes=new int[2*reach+1];
        int[] first=new int[votes.Length],last=new int[votes.Length];
        int count=0;
        for(int y=4;y<h-4;y+=3){
            stop.ThrowIfCancellationRequested();
            for(int x=w/24;x<w-w/24-3;x+=Math.Max(3,w/180)){
                int i=y*w+x;
                int edge=a[i]-a[i+3];
                if(Math.Abs(edge)<68||Math.Abs(edge-(b[i]-b[i+3]))<45)continue;
                count++;
                for(int d=Math.Max(-reach,-y);d<=Math.Min(reach,h-1-y);d++){
                    int j=i+d*w;
                    if(Math.Abs(a[i]-b[j])>46||Math.Abs(a[i+3]-b[j+3])>46)continue;
                    int k=d+reach;
                    if(votes[k]++==0)first[k]=y;
                    last[k]=y;
                }
            }
        }
        if(count<40)return 0;
        int best=Array.IndexOf(votes,votes.Max());
        if(votes[best]<Math.Max(32,count*.40)||last[best]-first[best]<Math.Max(18,h/25))
            return ListShift(a,b,w,h,stop);
        for(int k=0;k<votes.Length;k++)
            if(Math.Abs(k-best)>3&&votes[k]>=votes[best]*.81)return ListShift(a,b,w,h,stop);
        return best-reach;
    }

    // Repeated labels can outvote distinctive numbers when a header
    // hides the top of a list. Compare only the overlapping rows, from
    // the higher row into the lower one. Require a strong, isolated peak
    // even when the best alternative would move in the opposite direction.
    static int ListShift(byte[] a,byte[] b,int w,int h,CancellationToken stop){
        int reach=h*2/3;
        var scores=new double[reach*2+1];
        foreach(int sign in new[]{1,-1}){
            var from=sign>0?a:b;
            var to=sign>0?b:a;
            int[] votes=new int[reach+1],counts=new int[h];
            int first=h;
            for(int y=5;y<h-4;y+=3){
                stop.ThrowIfCancellationRequested();
                for(int x=w/24;x<w-w/24-3;x+=Math.Max(3,w/180)){
                    int i=y*w+x;
                    int edge=from[i]-from[i+3];
                    if(Math.Abs(edge)<68||Math.Abs(edge-(to[i]-to[i+3]))<45)continue;
                    counts[y]++;
                    first=Math.Min(first,y);
                    int end=Math.Min(reach,h-1-y);
                    for(int d=1;d<=end;d++){
                        int j=i+d*w;
                        if(Math.Abs(from[i]-to[j])<=40&&Math.Abs(from[i+3]-to[j+3])<=40)votes[d]++;
                    }
                }
            }
            int n=0,last=0;
            for(int y=0;y<h-1;y++){
                if(counts[y]>0){n+=counts[y];last=y;}
                int d=h-1-y;
                if(d<=reach&&n>=60&&last-first>=h/10)scores[reach+d*sign]=(double)votes[d]/n;
            }
        }
        double peak=scores.Max();
        if(peak<.91)return 0;
        int best=Array.IndexOf(scores,peak);
        for(int k=0;k<scores.Length;k++)
            if(Math.Abs(k-best)>3&&scores[k]>peak-.10)return 0;
        return best-reach;
    }

    internal async Task<string?> Inspect(int direction,CancellationToken stop){
        stop.ThrowIfCancellationRequested();
        long started=Now();
        // A slow accessibility check may outlive a natural burst. Replan
        // from a new observation instead of sending a stale next notch.
        bool Current()=>ready()&&Now()-started<=450;
        string Abandon(){trail?.Clear();return Stop;}
        if(!Current())return Abandon();
        var a=await sample();
        stop.ThrowIfCancellationRequested();
        if(a==null||!Matches(previous,a)||!Current())return Abandon();
        var b=await sample();
        stop.ThrowIfCancellationRequested();
        if(b==null||!ResultReview.SameFrame(a,b)||!Current())return Abandon();
        var match=trail?.Observe(b,direction);
        if(match==WheelTrail.Match.Inspect)return "Check the current view before continuing the comparison.";
        if(match==WheelTrail.Match.Returning){
            // An exact return only relaxes the overlap stop for this
            // notch. The next one still requires a fresh stable match.
            previous=b;
            return Current()?null:Abandon();
        }
        int pixels=direction*Shift(previous,b,stop);
        if(!Current())return Abandon();
        if(pixels<4)return Stop;
        if(largest>0&&pixels<largest*.6)return Stop;
        previous=b;
        distance+=pixels;
        largest=Math.Max(largest,pixels);
        // Keep at least a quarter of a full view for overlap and fixed
        // window controls. Never count an internal frame as a read.
        if(distance+largest>b.ImageSize.Height*.75)
            return "Stopped after visible movement. Inspect the newly visible content.";
        return null;
    }
}
