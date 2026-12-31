using System.Drawing.Text;
using System.Globalization;
using System.Text.RegularExpressions;
namespace DeskPilot;

// The few Markdown marks that models use in short answers: bold, code, headings, lists
// and links. Anything else is shown as it was written.
internal static partial class Markup
{
    internal readonly record struct Span(string Text,bool Bold=false,bool Code=false);
    internal enum Kind { Text, Heading, Item, Code }
    internal sealed record Block(Kind Kind,Span[] Spans,string Marker="",int Level=0,bool Apart=false);

    [GeneratedRegex(@"\*\*(?<bold>\S(?:.*?\S)?)\*\*|`(?<code>[^`]+)`|\[(?<name>[^\]]+)\]\((?<link>https?://[^)\s]+)\)")]
    private static partial Regex Marks();
    [GeneratedRegex(@"^(?<in>\s*)(?<mark>[-*•]|\d{1,3}[.)])\s+(?<rest>.+)$")]
    private static partial Regex Item();
    [GeneratedRegex(@"^\s{0,3}#{1,6}\s+(?<rest>.+?)\s*#*$")]
    private static partial Regex Heading();
    [GeneratedRegex(@"^\s*(\|?\s*:?-{3,}:?\s*)+\|?\s*$")]
    private static partial Regex Rule();

    internal static List<Span> Inline(string text,bool bold=false){
        var spans=new List<Span>();int at=0;
        foreach(Match m in Marks().Matches(text)){
            if(m.Index>at)spans.Add(new(text[at..m.Index],bold));
            if(m.Groups["bold"].Success)spans.AddRange(Inline(m.Groups["bold"].Value,true));
            else if(m.Groups["code"].Success)spans.Add(new(m.Groups["code"].Value,bold,true));
            else{
                string name=m.Groups["name"].Value,link=m.Groups["link"].Value;
                spans.Add(new(name==link?link:name+" ("+link+")",bold));
            }
            at=m.Index+m.Length;
        }
        if(at<text.Length)spans.Add(new(text[at..],bold));
        return spans;
    }
    internal static List<Block> Parse(string text){
        var blocks=new List<Block>();bool fence=false,apart=false;
        foreach(var raw in text.Replace("\r","").Trim().Split('\n')){
            var line=raw.TrimEnd();
            if(line.TrimStart().StartsWith("```")){fence=!fence;apart=true;continue;}
            if(fence){blocks.Add(new(Kind.Code,[new(line.Length==0?" ":line.Replace("\t","    "),false,true)],Apart:apart));apart=false;continue;}
            if(line.Length==0||Rule().IsMatch(line)){apart|=line.Length==0;continue;}
            if(Heading().Match(line) is {Success:true} h)
                blocks.Add(new(Kind.Heading,[..Inline(h.Groups["rest"].Value,true)],Apart:true));
            else if(Item().Match(line) is {Success:true} i){
                var mark=i.Groups["mark"].Value;
                blocks.Add(new(Kind.Item,[..Inline(i.Groups["rest"].Value)],char.IsDigit(mark[0])?mark:"•",
                    Math.Min(2,i.Groups["in"].Length/2),apart));
            }else{
                if(line.StartsWith('|'))line=string.Join("   ·   ",line.Trim('|').Split('|').Select(c=>c.Trim()));
                blocks.Add(new(Kind.Text,[..Inline(line.TrimStart())],Apart:apart));
            }
            apart=false;
        }
        return blocks;
    }
    internal static string Plain(string text)=>string.Join("\n",Parse(text).Select((b,i)=>
        (b.Apart&&i>0?"\n":"")+(b.Kind==Kind.Item?new string(' ',b.Level*3)+b.Marker+" ":"")+string.Concat(b.Spans.Select(s=>s.Text))));
    internal static bool RightToLeft(string s)=>s.Any(c=>c is >='\u0590' and <='\u08ff' or >='\ufb1d' and <='\ufefc');
}

// Wraps and paints one answer at a fixed width. Sizes are device pixels.
internal sealed class RichText:IDisposable
{
    readonly record struct Piece(string Text,Font Font,RectangleF Box,Color Ink,bool Chip,bool Reverse);
    static readonly StringFormat Tight=new(StringFormat.GenericTypographic){FormatFlags=StringFormatFlags.MeasureTrailingSpaces|StringFormatFlags.NoWrap|StringFormatFlags.NoClip};
    static readonly string Mono=new InstalledFontCollection().Families.Any(f=>f.Name=="Cascadia Mono")?"Cascadia Mono":"Consolas";
    readonly Font body,strong,code,title;
    readonly List<Piece> pieces=[];
    readonly float size;
    readonly Color stress;
    internal int Lines{get;private set;}
    internal float Width{get;private set;}
    internal float Height{get;private set;}
    internal float LineHeight=>size*1.42f;

    internal RichText(string text,float size,float width,Color? emphasis=null){
        this.size=size;stress=emphasis??Card.Strong;
        Font Face(string name,float s)=>new(name,s,FontStyle.Regular,GraphicsUnit.Pixel);
        body=Face("Segoe UI",size);strong=Face("Segoe UI Semibold",size);code=Face(Mono,size*.89f);title=Face("Segoe UI Semibold",size*1.13f);
        using var pixel=new Bitmap(1,1);
        using var g=Graphics.FromImage(pixel);
        Prepare(g);
        Flow(g,Markup.Parse(text),width);
    }
    internal static void Prepare(Graphics g){
        g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        g.TextRenderingHint=TextRenderingHint.AntiAlias;
    }
    void Flow(Graphics g,List<Markup.Block> blocks,float width){
        float y=0;
        float Measure(string s,Font f)=>g.MeasureString(s,f,PointF.Empty,Tight).Width;
        for(int n=0;n<blocks.Count;n++){
            var block=blocks[n];
            bool heading=block.Kind==Markup.Kind.Heading;
            if(n>0)y+=size*(block.Apart?.62f:block.Kind==Markup.Kind.Item?.26f:.1f);
            float left=block.Kind==Markup.Kind.Item?size*(1.35f+1.2f*block.Level+(block.Marker.Length>2?.45f:0)):0;
            float high=LineHeight*(heading?1.1f:1);
            if(block.Marker!=""){
                float mark=Measure(block.Marker,strong);
                pieces.Add(new(block.Marker,strong,new(left-mark-size*.45f,y,mark,high),Card.Accent,false,false));
            }
            var all=string.Concat(block.Spans.Select(s=>s.Text));
            if(Markup.RightToLeft(all)){
                // Bidirectional text has to be shaped as one run.
                using var rtl=new StringFormat{FormatFlags=StringFormatFlags.DirectionRightToLeft};
                var box=g.MeasureString(all,heading?title:body,(int)(width-left),rtl);
                pieces.Add(new(all,heading?title:body,new(left,y,width-left,box.Height+2),Card.Ink,false,true));
                y+=box.Height;Lines+=Math.Max(1,(int)Math.Round(box.Height/LineHeight));Width=width;
                continue;
            }
            // A word may change style halfway, as in **CSV**, so it is a list of parts.
            var words=new List<List<(string Text,Font Font,bool Chip,Color Ink)>>();
            bool open=false;
            foreach(var span in block.Spans){
                var font=span.Code?code:heading?title:span.Bold?strong:body;
                var ink=span.Code?Card.Code:span.Bold||heading?stress:Card.Ink;
                foreach(Match m in Regex.Matches(span.Text,@"\S+\s*|\s+")){
                    if(!open)words.Add([]);
                    words[^1].Add((m.Value,font,span.Code,ink));
                    open=!char.IsWhiteSpace(m.Value[^1]);
                }
            }
            float x=left;Lines++;
            void Break(){y+=high;x=left;Lines++;}
            float pad=size*.2f;bool chipped=false;
            foreach(var word in words){
                float need=0;
                for(int i=0;i<word.Count;i++)need+=Measure(i==word.Count-1?word[i].Text.TrimEnd():word[i].Text,word[i].Font);
                if(x>left&&x+need>width)Break();
                foreach(var (part,font,chip,ink) in word){
                    // Room for the edge of a chip, on both sides.
                    if(chip!=chipped){if(x>left||!chip)x+=pad;chipped=chip;}
                    var rest=part;
                    while(rest.Length>0){
                        int take=rest.Length;
                        if(x+Measure(rest.TrimEnd(),font)>width){
                            // Longer than a whole line, such as a web address.
                            var cuts=StringInfo.ParseCombiningCharacters(rest);
                            int fit=1;
                            while(fit<cuts.Length&&x+Measure(rest[..cuts[fit]],font)<=width)fit++;
                            take=cuts.Length==1?rest.Length:cuts[Math.Max(1,fit-1)];
                        }
                        var now=rest[..take];rest=rest[take..];
                        float w=Measure(now,font);
                        pieces.Add(new(now,font,new(x,y,w,high),ink,chip,false));
                        x+=w;Width=Math.Max(Width,x-(rest.Length==0&&now[^1]==' '?Measure(" ",font):0));
                        if(rest.Length>0)Break();
                    }
                }
            }
            if(chipped)Width=Math.Max(Width,x+pad);
            y+=high;
        }
        Height=y;
    }
    internal void Paint(Graphics g,PointF at){
        Prepare(g);
        // Neighbouring code parts on one line share a single chip.
        using(var chip=new SolidBrush(Card.Chip))
        for(int i=0;i<pieces.Count;i++){
            if(!pieces[i].Chip)continue;
            var box=pieces[i].Box;int j=i;
            while(j+1<pieces.Count&&pieces[j+1].Chip&&pieces[j+1].Box.Y==box.Y)box=RectangleF.Union(box,pieces[++j].Box);
            var last=pieces[j].Text;
            if(last.EndsWith(' '))box.Width-=g.MeasureString(" ",code,PointF.Empty,Tight).Width*(last.Length-last.TrimEnd().Length);
            i=j;
            float pad=size*.2f;
            using var shape=Flight.Round(new(at.X+box.X-pad,at.Y+box.Y+box.Height*.1f,box.Width+2*pad,box.Height*.82f),size*.32f);
            g.FillPath(chip,shape);
        }
        using var reverse=new StringFormat{FormatFlags=StringFormatFlags.DirectionRightToLeft};
        foreach(var p in pieces){
            using var ink=new SolidBrush(p.Ink);
            if(p.Reverse){g.DrawString(p.Text,p.Font,ink,new RectangleF(at.X+p.Box.X,at.Y+p.Box.Y,p.Box.Width,p.Box.Height),reverse);continue;}
            // Every size sits on the same baseline.
            var family=p.Font.FontFamily;
            float up=p.Font.Size*family.GetCellAscent(p.Font.Style)/family.GetEmHeight(p.Font.Style);
            g.DrawString(p.Text,p.Font,ink,new PointF(at.X+p.Box.X,at.Y+p.Box.Y+p.Box.Height*.735f-up),Tight);
        }
    }
    public void Dispose(){body.Dispose();strong.Dispose();code.Dispose();title.Dispose();}
}
