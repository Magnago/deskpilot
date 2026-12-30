using DeskPilot;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using OleData=System.Runtime.InteropServices.ComTypes.IDataObject;

// Same executable against two releases. Only synthetic pixels and a private
// OLE data object. No input injection, screen capture or system clipboard.
internal static partial class ImageImportTrial
{
    static Bitmap Bands(int w,int h,bool horizontal){
        var b=new Bitmap(w,h);
        using var g=Graphics.FromImage(b);
        g.Clear(Color.White);
        for(int i=0;i<(horizontal?h:w);i+=4)
            if(horizontal)g.FillRectangle(Brushes.Navy,0,i,w,2);
            else g.FillRectangle(Brushes.Navy,i,0,2,h);
        return b;
    }

    internal static int PatternCheck(){
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        if(Application.OleRequired()!=ApartmentState.STA)throw new Exception("STA required.");
        int failures=0;
        void Trial(string name,Bitmap sample,Bitmap view,PasteEvidence.Count expected,Rectangle wanted=default){
            var proof=new PasteEvidence(sample);
            var timer=Stopwatch.StartNew();
            var actual=proof.Find(view,out var region);
            timer.Stop();
            bool ok=actual==expected&&region==wanted;
            if(!ok)failures++;
            Console.WriteLine(JsonSerializer.Serialize(new{name,expected=expected.ToString(),actual=actual.ToString(),
                ok,ms=timer.Elapsed.TotalMilliseconds,x=region.X,y=region.Y}));
        }
        using var sample=Bands(403,295,false);
        using(var g=Graphics.FromImage(sample))g.FillRectangle(Brushes.White,0,293,403,2);
        sample.SetPixel(401,293,Color.Red);
        using var field=new Bitmap(930,655);
        void Stamp(Bitmap src,int x,int y){
            using var g=Graphics.FromImage(field);
            g.DrawImageUnscaled(src,x,y);
        }
        using(var ordinary=Pattern(113,77)){
            Stamp(ordinary,50,50);
            Trial("ordinary",ordinary,field,PasteEvidence.Count.One,new(50,50,113,77));
        }
        foreach(bool horizontal in new[]{false,true}){
            string axis=horizontal?"rows":"columns";
            using var needle=Bands(403,295,horizontal);
            using var all=Bands(field.Width,field.Height,horizontal);
            using(var g=Graphics.FromImage(needle)){
                if(horizontal)g.FillRectangle(Brushes.White,401,0,2,295);
                else g.FillRectangle(Brushes.White,0,293,403,2);
            }
            needle.SetPixel(401,293,Color.Red);
            Stamp(all,0,0);
            Trial(axis+"-absent",needle,field,PasteEvidence.Count.None);
            Stamp(needle,12,12);
            Trial(axis+"-unique",needle,field,PasteEvidence.Count.One,new(12,12,403,295));
            Stamp(needle,527,360);
            Trial(axis+"-duplicate",needle,field,PasteEvidence.Count.Multiple);
            field.SetPixel(413,305,Color.FromArgb(254,0,0));
            Trial(axis+"-edge",needle,field,PasteEvidence.Count.One,new(527,360,403,295));
            field.SetPixel(928,653,Color.FromArgb(254,0,0));
            Trial(axis+"-damage",needle,field,PasteEvidence.Count.None);
        }
        using(var big=new Bitmap(1920,1080)){
            using var white=new Bitmap(400,300);
            using(var g=Graphics.FromImage(big))g.Clear(Color.White);
            using(var g=Graphics.FromImage(white))g.Clear(Color.White);
            using(var g=Graphics.FromImage(white))g.FillRectangle(Brushes.Black,0,299,400,1);
            using(var g=Graphics.FromImage(big))g.FillRectangle(Brushes.Black,1520,1079,400,1);
            Trial("flat-footer",white,big,PasteEvidence.Count.One,new(1520,780,400,300));
            using var cancel=new CancellationTokenSource();
            cancel.Cancel();
            try{new PasteEvidence(white).Find(big,cancel.Token);throw new Exception("Cancellation missed");}
            catch(OperationCanceledException){Console.WriteLine("{\"name\":\"cancel\",\"ok\":true}");}
        }
        // A single contrasting footer uniquely fixes the position of an
        // otherwise blank tile. Vary byte padding, offsets and dimensions.
        var rng=new Random(47103);
        for(int k=0;k<30;k++){
            int w=rng.Next(36,220),h=rng.Next(86,230);
            int x=rng.Next(0,275-w),y=rng.Next(0,420-h);
            using var tile=new Bitmap(w,h);
            using var canvas=new Bitmap(600,420);
            using(var g=Graphics.FromImage(tile)){
                g.Clear(Color.White);
                g.FillRectangle(Brushes.Teal,0,h-1,w,1);
            }
            using(var g=Graphics.FromImage(canvas)){
                g.Clear(Color.White);
                g.DrawImageUnscaled(tile,x,y);
                if(k%3==1)g.DrawImageUnscaled(tile,x+300,y);
                if(k%3==2)g.FillRectangle(Brushes.White,x+w/2,y+h-1,1,1);
            }
            var expected=(k%3) switch {0=>PasteEvidence.Count.One,1=>PasteEvidence.Count.Multiple,_=>PasteEvidence.Count.None};
            Trial($"footer-{k}",tile,canvas,expected,k%3==0?new Rectangle(x,y,w,h):default);
        }
        using var host=new Form{ShowInTaskbar=false};
        using var editor=new RichTextBox{Size=field.Size,WordWrap=false,BorderStyle=BorderStyle.None,
            ScrollBars=RichTextBoxScrollBars.None,Text="A\n|\nZ",DetectUrls=false};
        host.Controls.Add(editor);
        var hwnd=editor.Handle;
        editor.Select(2,1);
        editor.DrawToBitmap(field,new Rectangle(Point.Empty,field.Size));
        Trial("editor-before",sample,field,PasteEvidence.Count.None);
        if(SendMessageW(hwnd,0x400+60,0,out var ptr)==0||ptr==0)throw new Exception("No OLE");
        IRichEditOle target;
        try{target=(IRichEditOle)Marshal.GetObjectForIUnknown(ptr);}
        finally{Marshal.Release(ptr);}
        try{
            var handle=WindowsTransfer.PrepareImage(sample);
            try{
                using var native=Image.FromHbitmap(handle);
                var data=new DataObject();
                data.SetData(DataFormats.Bitmap,false,native);
                if(host.Visible||target.ImportDataObject((OleData)data,2,0)!=0||target.GetObjectCount()!=1||
                    editor.Text.Length!=5||!editor.Text.StartsWith("A\n")||!editor.Text.EndsWith("\nZ"))
                    throw new Exception("Unexpected RichEdit state");
                editor.DrawToBitmap(field,new Rectangle(Point.Empty,field.Size));
                // Locate the single red marker independently of the matcher.
                Point? marker=null;
                for(int y=0;y<field.Height;y++)
                    for(int x=0;x<field.Width;x++)
                        if(field.GetPixel(x,y).ToArgb()==Color.Red.ToArgb()){
                            if(marker!=null)throw new Exception("Ambiguous red marker");
                            marker=new Point(x,y);
                        }
                var pos=marker??throw new Exception("Missing marker");
                Trial("editor-after",sample,field,PasteEvidence.Count.One,new(pos.X-401,pos.Y-293,403,295));
                field.SetPixel(pos.X,pos.Y,Color.FromArgb(254,0,0));
                Trial("editor-damage",sample,field,PasteEvidence.Count.None);
            }finally{DeleteObject(handle);}
        }finally{Marshal.ReleaseComObject(target);}
        return failures==0?0:1;
    }
}
