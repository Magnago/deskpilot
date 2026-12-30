using System.Drawing.Drawing2D;
using System.Numerics;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace DeskPilot;

// Twelve coarse regions. Retain mean color and threshold masks, never the JPEG or
// individual sample values. These descriptors guide attention only.
internal readonly record struct SceneTile(int R,int G,int B,ulong Dark,ulong Light)
{
    internal int Difference(SceneTile other){
        int color=Math.Max(Math.Abs(R-other.R),Math.Max(Math.Abs(G-other.G),Math.Abs(B-other.B)));
        int structure=BitOperations.PopCount((Dark^other.Dark)|(Light^other.Light));
        // Ignore small compression changes and tiny moving details.
        return Math.Max(color>=10?color:0,structure>=6?structure*2:0);
    }
}

internal sealed class SceneMap
{
    readonly SceneTile[] tiles=new SceneTile[12];
    // For the most recent view of each window only. A one-character
    // difference can disappear entirely in the layout thumbnail. Do not
    // retain pixels, text, per-glyph hashes or these values in learned scenes.
    static int[] RegionKeys(Bitmap image){
        const int width=256,height=192;
        using var reduced=new Bitmap(width,height,PixelFormat.Format24bppRgb);
        using(var g=Graphics.FromImage(reduced)){
            g.InterpolationMode=InterpolationMode.HighQualityBilinear;
            g.PixelOffsetMode=PixelOffsetMode.Half;
            g.DrawImage(image,0,0,width,height);
        }
        var pixels=reduced.LockBits(new(0,0,width,height),ImageLockMode.ReadOnly,PixelFormat.Format24bppRgb);
        try{
            var hashes=new HashCode[12];
            var row=new byte[width*3];
            for(int y=0;y<height;y++){
                Marshal.Copy(pixels.Scan0+y*pixels.Stride,row,0,row.Length);
                for(int x=0;x<4;x++)hashes[4*(y/64)+x].AddBytes(row.AsSpan(x*192,192));
            }
            return Array.ConvertAll(hashes,h=>h.ToHashCode());
        }finally{reduced.UnlockBits(pixels);}
    }
    internal SceneMap(Frame frame):this(frame,out _,false){}
    internal SceneMap(Frame frame,out int[] regions,bool compare=true){
        using var data=new MemoryStream(frame.Jpeg);
        using var image=new Bitmap(data);
        regions=compare?RegionKeys(image):[];
        using var small=new Bitmap(32,24);
        using(var g=Graphics.FromImage(small)){
            g.InterpolationMode=InterpolationMode.HighQualityBilinear;
            g.PixelOffsetMode=PixelOffsetMode.Half;
            g.DrawImage(image,0,0,32,24);
        }
        Span<int> brightness=stackalloc int[64];
        for(int i=0;i<12;i++){
            int r=0,b=0,green=0;
            for(int p=0;p<64;p++){
                var c=small.GetPixel(i%4*8+p%8,i/4*8+p/8);
                r+=c.R;green+=c.G;b+=c.B;
                brightness[p]=(c.R+2*c.G+c.B)/4;
            }
            int mean=(r+2*green+b)/256;
            ulong dark=0,light=0;
            for(int p=0;p<64;p++){
                if(brightness[p]<mean-12)dark|=1UL<<p;
                if(brightness[p]>mean+12)light|=1UL<<p;
            }
            tiles[i]=new(r/64,green/64,b/64,dark,light);
        }
    }
    internal bool Matches(SceneMap other){
        for(int i=0;i<tiles.Length;i++)if(tiles[i].Difference(other.tiles[i])!=0)return false;
        return true;
    }
    internal int[] Changes(SceneMap previous)=>[..Enumerable.Range(0,12)
        .Select(i=>(zone:i+1,delta:tiles[i].Difference(previous.tiles[i])))
        .Where(pair=>pair.delta>0).OrderByDescending(pair=>pair.delta).Select(pair=>pair.zone)];
}
