using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace DeskPilot;

// A planner may flag an incidental clock. It cannot pick coordinates,
// conceal pixels from a subsequent decision or authorize any operation.
internal static class ReviewClock
{
    internal const string Guidance="Only for this read-only review, if a clearly labelled, isolated wall clock showing HH:mm:ss is visible AND irrelevant to every claim and the goal, you may return [{\"op\":\"verified\",\"incidentalClock\":true}]. Otherwise follow ordinary verification. Never use this for a time question, timer, schedule, timestamp, or status.";
    internal static bool Eligible(string goal,string? draft,bool readOnly,int executed,bool full){
        if(!readOnly||executed!=0||!full||string.IsNullOrWhiteSpace(draft))return false;
        return NonTemporal(goal,draft);
    }
    internal static bool NonTemporal(string goal,string? draft){
        const string temporal=@"\b(clock\w*|time\w*|date\w*|hour\w*|minute\w*|second\w*|countdown|duration|schedule\w*|deadline\w*|rel[oó]gio\w*|hora\w*|hor[aá]rio\w*|data\w*|minuto\w*|segundo\w*|tempo\w*|cron[oô]metro\w*|dura[cç][aã]o|prazo\w*)\b|\d\s*:\s*\d";
        try{
            var normalized=(goal+"\n"+draft).Normalize(System.Text.NormalizationForm.FormKC);
            normalized=Regex.Replace(normalized,@"\p{Cf}","");
            return !Regex.IsMatch(normalized,temporal,RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
        }catch(ArgumentException){return false;}
    }

    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32)]
    [DllImport("DeskCapture.dll",ExactSpelling=true)]
    static extern int ReadClock(nint data,int width,int height,out Bounds bounds);
    [StructLayout(LayoutKind.Sequential)]
    struct Bounds {public int Left,Top,Right,Bottom;}

    // JPEG chroma subsampling can change nearby blocks. Bound the entire
    // difference, including those pixels. Never classify by percentage.
    internal static Rectangle Difference(Bitmap a,Bitmap b,out Rectangle ink){
        ink=Rectangle.Empty;
        var all=new Rectangle(Point.Empty,a.Size);
        var x=a.LockBits(all,ImageLockMode.ReadOnly,PixelFormat.Format24bppRgb);
        try{
            var y=b.LockBits(all,ImageLockMode.ReadOnly,PixelFormat.Format24bppRgb);
            try{
                int left=a.Width,top=a.Height,right=-1,bottom=-1;
                byte[] row=new byte[a.Width*3],next=new byte[row.Length];
                for(int j=0;j<a.Height;j++){
                    Marshal.Copy(x.Scan0+j*x.Stride,row,0,row.Length);
                    Marshal.Copy(y.Scan0+j*y.Stride,next,0,next.Length);
                    if(row.AsSpan().SequenceEqual(next))continue;
                    top=Math.Min(top,j);bottom=j;
                    for(int i=0;i<row.Length;i++)if(row[i]!=next[i]){
                        left=Math.Min(left,i/3);right=Math.Max(right,i/3);
                        if(Math.Abs(row[i]-next[i])>48){
                            var pixel=new Rectangle(i/3,j,1,1);
                            ink=ink.IsEmpty?pixel:Rectangle.Union(ink,pixel);
                        }
                    }
                    if(right-left>=64||bottom-top>=64)return Rectangle.Empty;
                }
                return right<0?Rectangle.Empty:Rectangle.FromLTRB(left,top,right+1,bottom+1);
            }finally{b.UnlockBits(y);}
        }finally{a.UnlockBits(x);}
    }

    static (int Seconds,Rectangle Area) Clock(Bitmap image,Rectangle crop,double factor){
        using var enlarged=new Bitmap((int)(crop.Width*factor),(int)(crop.Height*factor),PixelFormat.Format32bppArgb);
        using(var g=Graphics.FromImage(enlarged)){
            g.InterpolationMode=System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
            g.DrawImage(image,new Rectangle(Point.Empty,enlarged.Size),crop,GraphicsUnit.Pixel);
        }
        var data=enlarged.LockBits(new(Point.Empty,enlarged.Size),ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
        try{
            if(data.Stride!=enlarged.Width*4)return (-1,Rectangle.Empty);
            int seconds=ReadClock(data.Scan0,enlarged.Width,enlarged.Height,out var b);
            if(seconds<0)return (-1,Rectangle.Empty);
            return (seconds,Rectangle.FromLTRB(crop.Left+(int)(b.Left/factor),crop.Top+(int)(b.Top/factor),
                crop.Left+(int)Math.Ceiling(b.Right/factor),crop.Top+(int)Math.Ceiling(b.Bottom/factor)));
        }finally{enlarged.UnlockBits(data);}
    }

    internal static bool Matches(Frame shown,Frame fresh,double elapsedSeconds){
        if(shown.Host!=null||fresh.Host!=null||shown.Bounds!=fresh.Bounds||shown.ImageSize!=fresh.ImageSize||
           shown.Handle!=fresh.Handle||shown.Pid!=fresh.Pid||elapsedSeconds is <0 or >12||
           !double.IsFinite(elapsedSeconds)||shown.Jpeg.AsSpan().SequenceEqual(fresh.Jpeg))return false;
        using var s=new MemoryStream(shown.Jpeg);
        using var t=new MemoryStream(fresh.Jpeg);
        using var a=new Bitmap(s);
        using var b=new Bitmap(t);
        if(a.Size!=shown.ImageSize||b.Size!=a.Size||a.Width<360||a.Height<240)return false;
        var delta=Difference(a,b,out var ink);
        if(ink.IsEmpty||delta.IsEmpty||delta.Bottom>a.Height/5&&delta.Top<a.Height*4/5)return false;
        var crop=Rectangle.Intersect(new(Point.Empty,a.Size),Rectangle.FromLTRB(
            delta.Left-290,delta.Top-26,delta.Right+70,delta.Bottom+26));
        var x=Clock(a,crop,1);
        var y=Clock(b,crop,1);
        foreach(double scale in new[]{.85,1.3}){
            if(x.Seconds>=0&&y.Seconds>=0)break;
            x=Clock(a,crop,scale);
            y=Clock(b,crop,scale);
        }
        if(x.Seconds<0||y.Seconds<0||x.Seconds/60!=y.Seconds/60||
           y.Seconds<=x.Seconds||Math.Abs(y.Seconds-x.Seconds-elapsedSeconds)>1.05)return false;
        if(x.Area.Width is <32 or >170||x.Area.Height is <7 or >42||
           Math.Abs(x.Area.Left-y.Area.Left)>2||Math.Abs(x.Area.Top-y.Area.Top)>2||
           Math.Abs(x.Area.Bottom-y.Area.Bottom)>2||Math.Abs(x.Area.Right-y.Area.Right)>3)return false;
        // Permit only changes in blocks intersecting the seconds digits.
        var seconds=Rectangle.Union(x.Area,y.Area);
        int end=seconds.Right;
        seconds.Width=(seconds.Width+3)/4;
        seconds.X=end-seconds.Width;
        var blocks=Rectangle.FromLTRB((seconds.Left/16)*16-1,(seconds.Top/16)*16-1,
            ((seconds.Right+15)/16)*16+1,((seconds.Bottom+15)/16)*16+1);
        seconds.Inflate(2,2);
        return seconds.Contains(ink)&&blocks.Contains(delta);
    }

    static readonly SemaphoreSlim single=new(1);
    internal static async Task<bool> Check(Frame shown,Frame fresh,double elapsedSeconds,CancellationToken ct){
        ct.ThrowIfCancellationRequested();
        if(!single.Wait(0))return false;
        var task=Task.Run(()=>{
            try{return Matches(shown,fresh,elapsedSeconds);}
            catch(Exception){return false;} // Missing OCR, unavailable engine or undecodable image.
            finally{single.Release();}
        });
        try{return await task.WaitAsync(TimeSpan.FromMilliseconds(750),ct);}
        catch(TimeoutException){return false;}
    }
}
