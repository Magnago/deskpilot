using DeskPilot;
using System.Diagnostics;
using System.Drawing.Imaging;
using System.IO;
using System.Text.Json;
using static Checks;

internal static class CaptureEdgeTrial
{
    static int[] Box(Rectangle r)=>[r.Left,r.Top,r.Right,r.Bottom];

    static Rectangle Pick(Bitmap image,Rectangle window,Rectangle proposed,Rectangle[] hidden,string goal,CancellationToken token=default){
        Desktop.CheckSelection(window,proposed,[window],hidden);
        var result=CaptureTrials.HasEdges?CaptureTrials.Refined(image,window,proposed,hidden,goal,token):proposed;
        if(!proposed.Contains(result))throw new Exception("Crop expanded");
        return result;
    }

    internal static void Rules(){
        using var screen=new Bitmap(400,249,PixelFormat.Format24bppRgb);
        using(var g=Graphics.FromImage(screen)){
            g.Clear(Color.DimGray);
            g.FillRectangle(Brushes.Ivory,38,62,220,149);
        }
        var window=new Rectangle(-180,220,screen.Width,screen.Height);
        var card=new Rectangle(window.X+38,window.Y+62,220,149);
        var proposal=Rectangle.Inflate(card,2,1);
        const string request="Take a screenshot of the whole card";
        Check(Pick(screen,window,proposal,[],request)==card,"native card edges mapped from a negative desktop origin");
        Check(Pick(screen,window,proposal,[new(proposal.Right,proposal.Y,1,1)],request)==proposal,
            "protected surroundings cannot guide refinement");
        bool refused=false;
        try{Pick(screen,window,proposal,[new(proposal.X,proposal.Y,1,1)],request);}
        catch(Handoff){refused=true;}
        Check(refused,"discarded margins cannot bypass protection");
        try{
            Pick(screen,window,proposal,[],request,new CancellationToken(true));
            throw new Exception("Cancellation ignored");
        }catch(OperationCanceledException){Check(true,"edge search observes cancellation");}
        static bool Reject(Rectangle a,Rectangle b,byte end){
            try{CaptureEdges.Confirm(a,[1,2],b,[1,end]);return false;}catch(Reobserve){return true;}
        }
        Check(!Reject(card,card,2)&&Reject(card,proposal,2)&&Reject(card,card,3),
            "changed edges or any original pixel veto the final crop");
        var local=proposal;
        local.Offset(-window.X,-window.Y);
        using var sample=screen.Clone(local,screen.PixelFormat);
        sample.SetPixel(2,1,Color.MediumPurple);
        sample.SetPixel(221,149,Color.Firebrick);
        using var encoded=new MemoryStream();
        sample.Save(encoded,ImageFormat.Png);
        encoded.Position=0;
        using var decoded=new Bitmap(encoded);
        using var native=CaptureEdges.Extract(decoded,proposal,card);
        using var wanted=sample.Clone(new Rectangle(2,1,220,149),sample.PixelFormat);
        Check(WindowsTransfer.SamePixels(native,wanted),"native mapped crop retains every pixel including both corners");
        try{
            using var oversized=CaptureEdges.Extract(decoded,proposal,Rectangle.Inflate(proposal,1,0));
            throw new Exception("enlarged image");
        }catch(Reobserve){Check(true,"no extraction outside the selected box");}
        Check(Pick(screen,window,proposal,[],"Capture a screenshot of the panel with a 2 pixel margin")==proposal,
            "explicit margins take precedence");
        Fractional();
    }

    // A one-pixel strip may be real image content. Only the uniform
    // surround can go, including for a partially covered corner.
    internal static void Fractional(){
        const string request="Tire uma captura de tela somente do painel completo";
        var window=new Rectangle(-740,-120,200,130);
        var target=new Rectangle(window.X+25,window.Y+10,135,96);
        var proposal=Rectangle.Inflate(target,2,1);
        foreach(string test in new[]{"horizontal","vertical","corners","minimum","inconsistent","three","adjacent","tile","outside","solid","line","outline","neighbor",
            "tint","damage","missing","margin","shallow","halo","inset","strip","too wide","uniform","interior"}){
            using var image=new Bitmap(200,130,PixelFormat.Format24bppRgb);
            var paper=Color.FromArgb(240,230,210);
            var ink=test=="shallow"?Color.FromArgb(210,200,185):Color.FromArgb(30,74,119);
            Color Mix(double amount){
                int Blend(int a,int b)=>(int)Math.Round(a+(b-a)*amount);
                return Color.FromArgb(Blend(paper.R,ink.R),Blend(paper.G,ink.G),Blend(paper.B,ink.B));
            }
            using(var g=Graphics.FromImage(image))g.Clear(paper);
            for(int y=0;y<96;y++)for(int x=0;x<135;x++){
                bool horizontal=test is not ("vertical" or "line" or "uniform");
                double left=x==0&&horizontal ? .55 : x==134&&horizontal&&test!="adjacent" ? .80 : 1;
                double top=y==0&&test is not ("horizontal" or "uniform") ? .65 :
                    y==95&&test is not ("horizontal" or "line" or "three" or "uniform" or "adjacent") ? .35 : 1;
                var c=Mix(test=="minimum"||test=="inconsistent"&&x==0?Math.Min(left,top):left*top);
                if(test=="tile"&&x==0&&y is >=11 and <=32||test=="solid"&&x==2&&y==7)
                    c=Color.FromArgb(c.R,c.G+1,c.B);
                if(test=="outline"&&(x==0||x==134||y==0||y==95))c=Mix(.4);
                if(test=="missing"&&x==0&&y==0)c=paper;
                if(test=="damage"&&x==0&&y==2)c=Mix(.52);
                if(test=="tint"&&y==0)c=Color.Crimson;
                if(test=="strip"&&y==1)c=Mix(.7);
                if(test=="interior"&&x==15&&y==25)c=Color.Coral;
                image.SetPixel(x+25,y+10,c);
            }
            if(test=="outside")image.SetPixel(24,15,Color.FromArgb(paper.R,paper.G+1,paper.B));
            if(test=="neighbor")image.SetPixel(160,32,Color.CadetBlue);
            var p=test switch{
                "inset"=>Rectangle.FromLTRB(target.Left+1,target.Top-1,target.Right+1,target.Bottom+1),
                "too wide"=>Rectangle.Inflate(target,4,4),
                _=>proposal
            };
            Rectangle[] hidden=test=="halo"?[new(p.X-1,p.Y,1,1)]:[];
            bool trim=test is "horizontal" or "vertical" or "corners" or "minimum" or "three" or "adjacent" or "tile" or "uniform" or "interior";
            var choice=Pick(image,window,p,hidden,test=="margin"?request+" com as margens":request);
            Check(choice==(trim?target:p),"fractional capture / "+test);
        }
    }

    // Coordinates are supplied by the synthetic page, never to the planner.
    static int Measure(Bitmap image,Rectangle target,string label,int sample,bool plain){
        var origin=(sample%2==0?new Point(-1453,-130):new Point(428,27));
        var window=new Rectangle(origin,image.Size);
        target.Offset(origin);
        var expanded=Rectangle.FromLTRB(target.Left-2,target.Top-1,target.Right+1,target.Bottom+2);
        int failures=0;
        foreach(string test in new[]{"exact","left","top","right","bottom","all","limit","beyond","inset","margin","general","halo","specific","screen"}){
            var proposed=test switch{
                "exact"=>target,
                "left"=>Rectangle.FromLTRB(target.Left-1,target.Top,target.Right,target.Bottom),
                "top"=>Rectangle.FromLTRB(target.Left,target.Top-2,target.Right,target.Bottom),
                "right"=>Rectangle.FromLTRB(target.Left,target.Top,target.Right+1,target.Bottom),
                "bottom"=>Rectangle.FromLTRB(target.Left,target.Top,target.Right,target.Bottom+1),
                "limit"=>Rectangle.Inflate(target,3,3),"beyond"=>Rectangle.Inflate(target,4,4),
                "inset"=>Rectangle.FromLTRB(target.Left+1,target.Top-1,target.Right,target.Bottom),
                "screen"=>window,_=>expanded};
            string request=test switch{
                "general"=>"Take a screenshot of the chart",
                "specific"=>"Capture the panel at 416 x 230",
                "margin"=>"Tire um print do cartão com as margens",
                _=>sample%2==0?"Take a screenshot of the panel":"Tire um print do cartão"};
            Rectangle[] hidden=test=="halo"?[new(proposed.Right,proposed.Bottom-2,1,1)]:[];
            bool refine=plain&&test is ("left" or "top" or "right" or "bottom" or "all" or "limit");
            var start=Stopwatch.GetTimestamp();
            var result=Pick(image,window,proposed,hidden,request);
            var ms=Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            bool ok=result==(refine?target:proposed);
            if(!ok)failures++;
            Console.WriteLine(JsonSerializer.Serialize(new{sample,label,test,edges=CaptureTrials.HasEdges,
                proposed=Box(proposed),target=Box(target),result=Box(result),refine,ok,ms}));
        }
        return failures;
    }
    internal static int Local(){
        int failures=0,index=0;
        foreach(var size in new[]{new Size(419,287),new Size(1027,672),new Size(2121,1250)})
        foreach(string style in new[]{"paper","night","rule","faint","spot","neighbor","break","frame","alpha"}){
            int i=index++;
            using var image=new Bitmap(size.Width,size.Height,style=="alpha"?PixelFormat.Format32bppArgb:PixelFormat.Format24bppRgb);
            var card=Rectangle.FromLTRB(23+i%5,29+i%8,size.Width-28-i%4,size.Height-31);
            using(var g=Graphics.FromImage(image)){
                var fill=style=="night"?Brushes.MidnightBlue:Brushes.White;
                g.Clear(style switch{"night"=>Color.Black,"faint"=>Color.FromArgb(250,251,253),_=>Color.LightSlateGray});
                g.FillRectangle(fill,card);
                g.FillRectangle(Brushes.SeaGreen,card.Left+17,card.Top+27,card.Width-40,36);
                if(style=="rule")g.FillRectangle(Brushes.DarkCyan,card.X,card.Y,card.Width,1);
                if(style=="frame")g.DrawRectangle(Pens.Black,card.Left,card.Top,card.Width-1,card.Height-1);
            }
            if(style=="neighbor")image.SetPixel(card.Right,card.Bottom-8,Color.Red);
            if(style=="spot")image.SetPixel(card.Left+1,card.Top+3,Color.FromArgb(254,255,255));
            if(style=="break")image.SetPixel(card.Left+2,card.Bottom-1,Color.LightSlateGray);
            failures+=Measure(image,card,style,i,style is "paper" or "night");
        }
        return failures==0?0:1;
    }
    internal static int Browser(){
        int count=0,failures=0;
        while(Console.ReadLine() is {} line){
            using var doc=JsonDocument.Parse(line);
            var record=doc.RootElement;
            var label=record.GetProperty("label").GetString()!;
            int[] box=record.GetProperty("box").Deserialize<int[]>()!;
            using var stream=new MemoryStream(record.GetProperty("png").GetBytesFromBase64());
            using var frame=new Bitmap(stream);
            using var native=new Bitmap(frame.Width,frame.Height,PixelFormat.Format24bppRgb);
            using(var g=Graphics.FromImage(native))g.DrawImageUnscaled(frame,0,0);
            failures+=Measure(native,Rectangle.FromLTRB(box[0],box[1],box[2],box[3]),label,count++,label is "light" or "dark");
        }
        if(count!=24)throw new Exception("Incomplete browser samples");
        return failures==0?0:1;
    }
}
