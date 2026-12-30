using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace DeskPilot;

// A requested rectangular card may have a one- or two-pixel strip of
// background after mapping a reduced planner image to the native window.
// Prove the complete boundary on the protected native print. Only shrink.
internal static class CaptureEdges
{
    const int Outside=3,Limit=3,Inside=5;
    static bool Eligible(string goal)=>
        InputRules.Has(goal,@"card|tile|panel|cart[aã]o|painel|bloco")&&
        !InputRules.Has(goal,@"margin\w*|marge\w*|padding|border\w*|borda\w*|edge\w*|outline|frame|background|fundo|moldura|contorno|entorno|arredores|surround\w*|shadow\w*|sombra\w*|pixel\w*|px|coordinates?|coordenadas?|selection|sele[cç][aã]o|window|janela|full screen|tela inteira|\d+\s*[x×]\s*\d+");

    // A browser can draw a straight side between two physical pixels.
    // Keep *all* the partly covered pixels. A differently colored rule
    // is not an edge. Require the same mix in each color channel, using
    // the highest-contrast channel to estimate fractional coverage.
    static int Channel(int color,int shift)=>(color>>shift)&255;
    static bool MatchesMix(int color,int background,int fill,double coverage){
        for(int shift=0;shift<=16;shift+=8){
            int start=Channel(background,shift);
            double expected=start+coverage*(Channel(fill,shift)-start);
            if(Math.Abs(Channel(color,shift)-expected)>1.5)return false;
        }
        return true;
    }
    // Adjacent raster tiles can round the same blend a channel step
    // apart. Only allow this on a retained fractional strip. Pixels
    // discarded from the selection must still be exactly background.
    static bool SameEdge(int color,int sample,int background,int fill,double coverage){
        if(color==sample)return true;
        if(sample==fill||color==background||color==fill)return false;
        for(int shift=0;shift<=16;shift+=8)
            if(Math.Abs(Channel(color,shift)-Channel(sample,shift))>1)return false;
        return MatchesMix(color,background,fill,coverage);
    }
    static double Coverage(int edge,int background,int fill){
        if(edge==fill)return 1;
        int best=0,delta=0;
        for(int shift=0;shift<=16;shift+=8){
            int distance=Channel(fill,shift)-Channel(background,shift);
            if(Math.Abs(distance)>Math.Abs(delta)){best=shift;delta=distance;}
        }
        if(Math.Abs(delta)<48)return 0;
        double fraction=(Channel(edge,best)-Channel(background,best))/(double)delta;
        return fraction is >=.035 and <=.965&&MatchesMix(edge,background,fill,fraction)?fraction:0;
    }

    internal static Rectangle Refine(Bitmap image,Rectangle window,Rectangle proposal,Rectangle[] hidden,
        string goal,CancellationToken ct){
        ct.ThrowIfCancellationRequested();
        if(proposal.Width<64||proposal.Height<48||window.Size!=image.Size||!Eligible(goal))return proposal;
        var box=Rectangle.Inflate(proposal,Outside,Outside);
        if(!window.Contains(box)||hidden.Any(box.IntersectsWith))return proposal;
        box.Offset(-window.Left,-window.Top);
        // The primary capture is 24-bit RGB. Keep alpha-bearing source
        // formats out of this path instead of silently flattening them.
        if(image.PixelFormat!=PixelFormat.Format24bppRgb)return proposal;
        var bits=image.LockBits(box,ImageLockMode.ReadOnly,PixelFormat.Format24bppRgb);
        try{
            int w=box.Width,h=box.Height;
            int Pixel(int x,int y){
                nint p=bits.Scan0+y*bits.Stride+3*x;
                return Marshal.ReadByte(p)|(Marshal.ReadByte(p,1)<<8)|(Marshal.ReadByte(p,2)<<16);
            }
            int surround=Pixel(0,0);
            int Offset(int x,int y,int dx,int dy){
                for(int n=0;n<=Limit;n++)
                    if(Pixel(x+n*dx,y+n*dy)!=surround)return n;
                return -1;
            }
            int l=Offset(Outside,h/2,1,0),r=Offset(w-Outside-1,h/2,-1,0),
                t=Offset(w/2,Outside,0,1),b=Offset(w/2,h-Outside-1,0,-1);
            if(l<0||t<0||r<0||b<0||l+t+r+b==0)return proposal;
            int left=Outside+l,right=w-Outside-r,top=Outside+t,bottom=h-Outside-b;
            int fill=Pixel(left+1,top+1);
            bool distinct=false;
            for(int shift=0;shift<=16;shift+=8)
                distinct|=Math.Abs(((fill>>shift)&255)-((surround>>shift)&255))>=12;
            if(!distinct)return proposal;

            int x1=Pixel(left,h/2),x2=Pixel(right-1,h/2);
            int y1=Pixel(w/2,top),y2=Pixel(w/2,bottom-1);
            double west=Coverage(x1,surround,fill),east=Coverage(x2,surround,fill);
            double north=Coverage(y1,surround,fill),south=Coverage(y2,surround,fill);
            if(west==0||east==0||north==0||south==0)return proposal;
            // A single rule or uniform contrasting outline is ambiguous.
            // Require at least two distinct sides. Adjacent sides have
            // to agree on the coverage of their shared corner below.
            int sides=(x1!=fill?1:0)+(x2!=fill?1:0)+(y1!=fill?1:0)+(y2!=fill?1:0);
            if(sides==1||sides==4&&x1==x2&&x2==y1&&y1==y2)return proposal;

            // Inspect every pixel along each straight side and the entire
            // outside band. A renderer may rasterize a corner by area
            // or by the lesser of its two side coverages. All corners
            // must be consistent with at least one common model.
            bool areaPossible=true,minimumPossible=true;
            for(int y=0;y<h;y++){
                if((y&31)==0)ct.ThrowIfCancellationRequested();
                bool core=y>=top+Inside&&y<bottom-Inside;
                for(int x=0;x<w;x++){
                    if(core&&x==left+Inside)x=right-Inside;
                    bool inner=y>=top&&y<bottom&&x>=left&&x<right;
                    int color=Pixel(x,y);
                    if(!inner){
                        if(color!=surround)return proposal;
                        continue;
                    }
                    int horizontal=x==left?x1:x==right-1?x2:fill;
                    int vertical=y==top?y1:y==bottom-1?y2:fill;
                    if(horizontal!=fill&&vertical!=fill){
                        double across=x==left?west:east,down=y==top?north:south;
                        areaPossible&=MatchesMix(color,surround,fill,across*down);
                        minimumPossible&=SameEdge(color,across<=down?horizontal:vertical,
                            surround,fill,Math.Min(across,down));
                        if(color==surround||!areaPossible&&!minimumPossible)return proposal;
                    }else if(horizontal!=fill){
                        if(!SameEdge(color,horizontal,surround,fill,x==left?west:east))return proposal;
                    }else if(vertical!=fill){
                        if(!SameEdge(color,vertical,surround,fill,y==top?north:south))return proposal;
                    }else if(color!=fill)return proposal;
                }
            }
            return Rectangle.FromLTRB(proposal.Left+l,proposal.Top+t,proposal.Right-r,proposal.Bottom-b);
        }finally{image.UnlockBits(bits);}
    }

    internal static Bitmap Extract(Bitmap selection,Rectangle proposed,Rectangle chosen){
        if(selection.Size!=proposed.Size||!proposed.Contains(chosen)||chosen.Width<5||chosen.Height<5)
            throw new Reobserve("Screenshot bounds changed before delivery.");
        chosen.Offset(-proposed.X,-proposed.Y);
        return selection.Clone(chosen,selection.PixelFormat);
    }

    // Compare the entire proposed area, including any discarded margin.
    internal static void Confirm(Rectangle chosen,byte[] before,Rectangle latest,byte[] after){
        if(chosen!=latest||!before.AsSpan().SequenceEqual(after))
            throw new Reobserve("The selection or its boundary changed. No screenshot copied.");
    }
}
