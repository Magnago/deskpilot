using System.Drawing.Drawing2D;
using System.Globalization;
namespace DeskPilot;

internal record Cue(Rectangle Target, string Message, string Title="DESKPILOT",bool Animate=false,string Shape="box",Rectangle[]? Also=null,Color? Background=null);

internal sealed class Callout : GlassLayer
{
    readonly System.Windows.Forms.Timer writer=new(){Interval=23};
    Cue? cue;
    int shown;
    int[] breaks=[];
    Rectangle screen;
    readonly Font titleFont=new("Segoe UI Semibold",13,FontStyle.Regular,GraphicsUnit.Pixel);
    readonly Font bodyFont=new("Segoe UI",16,FontStyle.Regular,GraphicsUnit.Pixel);
    public Callout(){
        writer.Tick+=(_,_)=>{
            shown=Math.Min(shown+Math.Max(2,(breaks.Length+35)/36),breaks.Length);
            if(shown>=breaks.Length)writer.Stop();
            RefreshLayer();
        };
    }
    public void Set(Cue next){
        if(IsDisposed)return;
        if(InvokeRequired){BeginInvoke(()=>Set(next));return;}
        screen=Screen.FromRectangle(next.Target).WorkingArea;
        var r=next.Target;r.Offset(-screen.X,-screen.Y);
        cue=next with{Target=r,Also=next.Also?.Select(a=>{a.Offset(-screen.X,-screen.Y);return a;}).ToArray()};
        breaks=StringInfo.ParseCombiningCharacters(next.Message);
        shown=next.Animate?0:breaks.Length;
        if(next.Animate)writer.Start();else writer.Stop();
        if(!Visible)Show();
        RefreshLayer();
    }
    internal static Rectangle Place(Rectangle target,Size screen,Size size){
        int margin=12;
        var available=new Rectangle(margin,margin,screen.Width-2*margin,screen.Height-2*margin);
        int midX=target.Left+target.Width/2-size.Width/2,midY=target.Top+target.Height/2-size.Height/2;
        Point[] choices=[new(target.Right+86,midY),new(target.Left-size.Width-86,midY),new(midX,target.Bottom+76),new(midX,target.Top-size.Height-76)];
        return choices.Select(p=>new Rectangle(
            Math.Clamp(p.X,margin,Math.Max(margin,available.Right-size.Width)),
            Math.Clamp(p.Y,margin,Math.Max(margin,available.Bottom-size.Height)),size.Width,size.Height))
            .OrderBy(r=>{var intersection=Rectangle.Intersect(Rectangle.Inflate(target,30,30),r);return intersection.Width*intersection.Height;}).First();
    }
    internal (Cue? cue,int count) Snapshot() => (cue,shown);
    internal void Clear(){
        if(cue==null||IsDisposed)return;
        writer.Stop();cue=null;Hide();
    }
    sealed record LayoutInfo(Rectangle Card,Rectangle[] Marks,Rectangle PaintArea,float Scale);
    LayoutInfo LayoutFor(Graphics g,Cue item,Size size,float scale){
        int D(int x)=>(int)Math.Round(x*scale);
        int width=Math.Min(size.Width-28,D(Math.Clamp((int)g.MeasureString(item.Message,bodyFont).Width+43,246,350)));
        int height=Math.Min(size.Height-28,D(57+(int)Math.Ceiling(g.MeasureString(item.Message,bodyFont,(int)(width/scale)-34).Height)));
        var marks=new[]{item.Target}.Concat(item.Also??[]).Select(m=>Rectangle.Inflate(m,D(5),D(5))).ToArray();
        var card=marks.Select(m=>Place(m,size,new Size(width,height))).OrderBy(c=>marks.Count(m=>c.IntersectsWith(m))).First();
        var area=marks.Aggregate(card,Rectangle.Union);
        area.Inflate(D(35),D(35));
        return new(card,marks,Rectangle.Intersect(area,new Rectangle(Point.Empty,size)),scale);
    }
    void RefreshLayer(){
        if(cue is not {} item)return;
        using var measure=new Bitmap(1,1);
        using var g=Graphics.FromImage(measure);
        var layout=LayoutFor(g,item,screen.Size,DeviceDpi/96f);
        var region=layout.PaintArea;
        region.Offset(screen.Location);
        Present(region,canvas=>{
            canvas.TranslateTransform(-layout.PaintArea.Left,-layout.PaintArea.Top);
            DrawGuide(canvas,item,screen.Size,shown,layout);
        });
    }
    internal void Render(Graphics g,Cue item,Size screen,int count=int.MaxValue){
        DrawGuide(g,item,screen,count,LayoutFor(g,item,screen,1));
    }
    static string Caption(string title){
        var label=title.Split('/').Last().Trim();
        if(label=="DESKPILOT")return "DeskPilot";
        if(label.StartsWith("GUIDE"))return label.Contains("ESC")?"Guide    ·    Esc to hide":"Guide";
        return label switch{"WEB"=>"Browser","WRITE" or "TYPE"=>"Typing","CLICK"=>"Click","UP" or "DOWN"=>"Scroll",
            "DRAG"=>"Drag",_=>label};
    }
    void DrawGuide(Graphics g,Cue item,Size size,int count,LayoutInfo layout){
        var save=g.Save();
        float scale=layout.Scale;
        g.ScaleTransform(scale,scale);
        g.SmoothingMode=SmoothingMode.AntiAlias;
        g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        RectangleF Local(Rectangle r)=>new(r.X/scale,r.Y/scale,r.Width/scale,r.Height/scale);
        var card=Local(layout.Card);
        var target=Local(layout.Marks[0]);
        using var shadow=new Pen(Color.FromArgb(140,26,22,63),5){StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round};
        using var ink=new Pen(item.Background??Flight.Hex(0xa390ff),2.8f){StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round};
        using var wash=new SolidBrush(Color.FromArgb(43,132,111,255));
        using var accent=new SolidBrush(Flight.Violet);
        using var light=new SolidBrush(Flight.Ink);
        for(int i=0;i<layout.Marks.Length;i++){
            var mark=Local(layout.Marks[i]);
            using var path=new GraphicsPath();
            if(item.Shape=="circle")path.AddEllipse(mark);
            else if(item.Shape=="underline"){
                using var hi=Flight.Round(new(mark.Left,mark.Top+mark.Height*.36f,mark.Width,mark.Height*.64f),4);
                g.FillPath(wash,hi);
                path.AddLine(mark.Left,mark.Bottom,mark.Right,mark.Bottom);
            }else{
                using var box=Flight.Round(mark,10);path.AddPath(box,false);
            }
            if(item.Shape!="underline")g.FillPath(wash,path);
            g.DrawPath(shadow,path);g.DrawPath(ink,path);
            if(layout.Marks.Length>1){
                var badge=new RectangleF(Math.Clamp(mark.Left-15,1,size.Width/scale-28),Math.Clamp(mark.Top-14,1,size.Height/scale-28),26,26);
                g.FillEllipse(accent,badge);g.DrawEllipse(shadow,badge);
                using var center=new StringFormat{Alignment=StringAlignment.Center,LineAlignment=StringAlignment.Center};
                g.DrawString((i+1).ToString(),titleFont,Brushes.Black,badge,center);
            }
        }
        var from=new PointF(card.Left+card.Width/2,card.Top+card.Height/2);
        var tip=new PointF(Math.Clamp(from.X,target.Left,target.Right),Math.Clamp(from.Y,target.Top,target.Bottom));
        if(item.Shape=="underline")tip.Y=target.Bottom;
        if(!card.Contains(tip)&&!target.IntersectsWith(card)){
            float dx=tip.X-from.X,dy=tip.Y-from.Y,len=MathF.Sqrt(dx*dx+dy*dy);
            float ux=dx/len,uy=dy/len;
            PointF At(float distance,float side=0)=>new(tip.X-distance*ux-side*uy,tip.Y-distance*uy+side*ux);
            using var path=new GraphicsPath();
            path.AddBezier(from,At(len*.55f,-14),At(31,-5),At(8));
            path.StartFigure();path.AddLines(new[]{At(20,-9),At(8),At(22,5)});
            g.DrawPath(shadow,path);g.DrawPath(ink,path);
        }
        for(int i=12;i>=1;i-=2)Flight.Fill(g,new(card.X-i,card.Y-i+4,card.Width+2*i,card.Height+2*i),16+i,Color.FromArgb(11,10,8,34));
        using var shell=Flight.Round(card,16);
        using var bg=new LinearGradientBrush(card,item.Background??Flight.Hex(0x29283b),item.Background??Flight.Shell,35);
        using var edge=new Pen(Flight.Hex(0x777198),1.2f);
        g.FillPath(bg,shell);g.DrawPath(edge,shell);
        Flight.Plane(g,new(card.X+14,card.Y+11,19,19));
        using var single=new StringFormat{FormatFlags=StringFormatFlags.NoWrap,Trimming=StringTrimming.EllipsisCharacter};
        g.DrawString(Caption(item.Title),titleFont,accent,new RectangleF(card.X+39,card.Y+11,card.Width-48,22),single);
        var offsets=ReferenceEquals(item,cue)?breaks:StringInfo.ParseCombiningCharacters(item.Message);
        string label=count>=offsets.Length?item.Message:item.Message[..offsets[Math.Max(0,count)]];
        using var wrap=new StringFormat{Trimming=StringTrimming.EllipsisWord};
        g.DrawString(label+(count<offsets.Length?"▏":""),bodyFont,light,new RectangleF(card.X+15,card.Y+35,card.Width-30,card.Height-41),wrap);
        g.Restore(save);
    }
    protected override void Dispose(bool disposing){
        if(disposing){writer.Dispose();bodyFont.Dispose();titleFont.Dispose();}
        base.Dispose(disposing);
    }
}
