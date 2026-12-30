using System.ComponentModel;
using System.Runtime.InteropServices;
using DeskPilot;
using static Checks;

internal static class TransferChecks
{
    sealed class SamplePort:ITransferPort
    {
        internal ClipboardStamp value=new(31,91);
        public ClipboardStamp ReadStamp()=>value;
        public ClipboardStamp PutImage(Bitmap image,ClipboardStamp expected,bool temporary){
            if(value!=expected)throw new Handoff("Unexpected ownership");
            return value=new(value.Sequence+1,(uint)Environment.ProcessId);
        }
        public bool ClearTemporary(ClipboardStamp expected){
            if(value==expected)value=new(value.Sequence+1,0);
            return true;
        }
    }
    static bool Denied(Action operation){
        try{operation();return false;}catch(Handoff){return true;}
    }
    [DllImport("kernel32.dll")] static extern nint GlobalFree(nint value);
    [DllImport("kernel32.dll")] static extern nuint GlobalSize(nint value);
    static void Privacy(){
        const uint markerId=0xc123;
        using var image=new Bitmap(17,23);
        using(var g=Graphics.FromImage(image))g.Clear(Color.OrangeRed);
        foreach(string fault in new[]{"none","registration","occupied","count","ownership","marker","bitmap","cleanup","export"}){
            var sequence=new List<string>();
            nint ownedMarker=0,ownedBitmap=0;
            nint prepared=WindowsTransfer.PrepareImage(image);
            bool Empty(){
                sequence.Add("clear");
                if(fault=="ownership"||fault=="cleanup"&&ownedMarker!=0)return false;
                if(ownedMarker!=0)ownedMarker=GlobalFree(ownedMarker);
                return true;
            }
            nint Set(uint format,nint data){
                if(format==markerId){
                    sequence.Add("private");
                    if(fault=="marker")return 0;
                    if(GlobalSize(data)<4)throw new InvalidOperationException("Invalid marker");
                    ownedMarker=data;
                }else{
                    if(format!=2||data!=prepared||fault!="export"&&ownedMarker==0)
                        throw new InvalidOperationException("Unprotected publication attempt");
                    sequence.Add("bitmap");
                    if(fault is "bitmap" or "cleanup")return 0;
                    ownedBitmap=data;
                }
                return data;
            }
            try{
                bool denied=Denied(()=>WindowsTransfer.PublishLocked(fault!="export",fault=="occupied"?1:0,
                    fault=="count"?5:0,fault=="registration"?0:markerId,ref prepared,Empty,Set));
                string expected=fault switch{
                    "registration" or "occupied" or "count"=>"",
                    "ownership"=>"clear","marker"=>"clear private",
                    "bitmap" or "cleanup"=>"clear private bitmap clear",
                    "export"=>"clear bitmap",_=>"clear private bitmap"};
                Check(string.Join(" ",sequence)==expected&&denied==(fault is not ("export" or "none"))&&
                    (prepared==0)==!denied&&(ownedBitmap!=0)==!denied,"clipboard publication / "+fault);
            }finally{
                if(ownedMarker!=0)GlobalFree(ownedMarker);
                if(ownedBitmap!=0)DeleteObject(ownedBitmap);
                if(prepared!=0)DeleteObject(prepared);
            }
        }
    }
    // Independent, deliberately slow reference for small RGB images.
    // Exercise 24-bit padding and bottom-up rows without using the matcher
    // itself to predict how many locations (including overlaps) are valid.
    static void PixelReference(){
        var rng=new Random(70817);
        Color[] palette=[Color.White,Color.FromArgb(255,255,254),Color.Navy,Color.Teal];
        int[] totals=new int[3];
        for(int k=0;k<192;k++){
            int w=1+rng.Next(9),h=1+rng.Next(8);
            int columns=2*w+rng.Next(5),rows=h+rng.Next(8);
            int stride=(3*columns+3)&~3;
            var memory=Marshal.AllocHGlobal(rows*stride);
            try{
                bool reverse=(k&1)!=0;
                using var field=new Bitmap(columns,rows,reverse?-stride:stride,
                    System.Drawing.Imaging.PixelFormat.Format24bppRgb,
                    reverse?memory+(rows-1)*stride:memory);
                using var tile=new Bitmap(w,h);
                for(int y=0;y<rows;y++)for(int x=0;x<columns;x++)
                    field.SetPixel(x,y,k%5==0?Color.White:palette[rng.Next(palette.Length)]);
                for(int y=0;y<h;y++)for(int x=0;x<w;x++)
                    tile.SetPixel(x,y,(k%4) switch{
                        0=>y==0?Color.Navy:Color.White,
                        1=>y==h/2?Color.Teal:Color.White,
                        2=>palette[rng.Next(palette.Length)],
                        _=>Color.White});
                void Stamp(int left,int top){
                    for(int y=0;y<h;y++)for(int x=0;x<w;x++)
                        field.SetPixel(x+left,y+top,tile.GetPixel(x,y));
                }
                if(k%3!=0)Stamp(columns-w,rows-h);
                if(k%3==2)Stamp(0,0);
                bool Same(int left,int top){
                    for(int y=0;y<h;y++)for(int x=0;x<w;x++)
                        if(field.GetPixel(x+left,y+top).ToArgb()!=tile.GetPixel(x,y).ToArgb())return false;
                    return true;
                }
                var hits=new List<Rectangle>();
                for(int y=0;y<=rows-h;y++)for(int x=0;x<=columns-w;x++)
                    if(Same(x,y))hits.Add(new Rectangle(x,y,w,h));
                totals[Math.Min(2,hits.Count)]++;
                var expected=hits.Count switch{0=>PasteEvidence.Count.None,1=>PasteEvidence.Count.One,_=>PasteEvidence.Count.Multiple};
                if(new PasteEvidence(tile).Find(field,out var region)!=expected||region!=(hits.Count==1?hits[0]:Rectangle.Empty))
                    throw new Exception($"Pixel reference mismatch {k} {w}x{h} reverse={reverse}");
            }finally{Marshal.FreeHGlobal(memory);}
        }
        Check(totals.All(n=>n>0),"192 exact pixel comparisons including padding, negative stride and overlap");
    }
    internal static void Run(){
        PixelReference();
        Privacy();
        var selected=VisualAction.Parse("""[{"op":"capture","box":[10,20,40,50]}]""")[0];
        Check(selected.Boundary&&!selected.Read&&!selected.Pointer&&
              new VisualAction("zoom",Box:selected.Box).Read&&new VisualAction("paste").Boundary,
              "explicit screenshot is an export boundary distinct from internal zoom");
        Check(new[]{"open","switch","wait","see","zoom","scroll","drag","doubleClick","rightClick","paste","capture"}
              .All(op=>new VisualAction(op).Boundary)&&
              new[]{"done","verified","see","zoom","wait","highlight","tint"}.All(op=>new VisualAction(op).Read),
              "all observation and dispatch boundaries stay explicit");
        Check(Geometry.Tint("green").HasValue&&Geometry.Tint("untrusted")==null&&
              InputRules.Guide("Highlight this area")&&!InputRules.Guide("Take a screenshot"),
              "guide colors and authorization remain separate from transfer");
        var draft=new Desktop.DraftText("left","|","right");
        Check(draft.Preserved("left\ufffcright")&&draft.Preserved("leftright"),"accept an embedded object with either text projection");
        Check(!draft.Preserved("left|right")&&!draft.Preserved("Left\ufffcright")&&
              !draft.Preserved("left\ufffcright ")&&!draft.Preserved("left\ufffc\ufffcright"),
              "unreplaced selection, damaged neighbors and extra objects fail verification");
        Check(!draft.Preserved("left|right","|")&&draft.Preserved("leftImageright","Image")&&
              !draft.Preserved("leftImage!right","Image"),"accept one localized embedded object without swallowing adjacent edits");
        var local=draft with{Local=true,Prefix=new(1200,"first"),Suffix=new(500,"last")};
        Check(local.Complete&&draft.Complete&&!(local with{Suffix=new(99000,null)}).Complete,
              "complete projection requires both sides");
        Check(!local.MatchesLocal(local with{Selected="",Prefix=new(1210,"first")},false)&&
              !local.MatchesLocal(local with{Selected="",Suffix=new(510,"last")},false),
              "identical neighbors at different draft offsets do not match");
        Check(!local.MatchesLocal(local with{Selected="",Prefix=new(1200,"changed")},false)&&
              !local.MatchesLocal(local with{Selected="",Suffix=new(500,"changed")},false),
              "a distant change on either side invalidates the transfer");
        var partial=local with{Prefix=new(91000,null),Suffix=new(90000,null)};
        Check(!partial.Complete&&partial.MatchesLocal(partial with{Selected=""},false)&&
              !partial.MatchesLocal(partial with{Selected="",Suffix=new(91000,null)},false),
              "large drafts retain location checks without reporting full content");
        var shorter=local with{Prefix=new Desktop.DraftSide(1200,"first"){ShortProjection=true}};
        Check(!shorter.Complete&&!local.MatchesLocal(shorter with{Selected=""},false)&&
              !shorter.MatchesLocal(shorter with{Selected="",Prefix=new Desktop.DraftSide(1200,"x"){ShortProjection=true}},false),
              "a shortened text projection remains checked but cannot claim full coverage");
        var missing=local with{Prefix=null,Suffix=null};
        Check(!missing.MatchesLocal(missing with{Selected=""},false),"missing position cannot certify a long draft");
        var matched=local with{Selected="\ufffc"};
        Check(local.MatchesLocal(matched,true)&&!local.MatchesLocal(matched with{Right="Right"},true)&&
              !local.MatchesLocal(matched with{Left="Left"},true),"both local text fragments must be preserved");
        Check(!draft.Preserved("left right"," ")&&!local.MatchesLocal(matched with{Selected=" "},true),
              "space alone is never proof of an object");
        var region=new Rectangle(-630,50,320,140);
        Rectangle screen=new(-900,0,900,600);
        Desktop.CheckSelection(screen,region,[screen],[]);
        Check(Denied(()=>Desktop.CheckSelection(screen,region,[screen],[new(region.Right-1,90,20,20)])),"one protected column blocks the complete capture");
        Check(Denied(()=>Desktop.CheckSelection(screen,region,[new(-500,0,500,600)],[])),"offscreen image export denied");
        Check(RegionSelection.Extent(region,new(-120,290))==region&&RegionSelection.Extent(region,new(-800,20)).Size==new Size(1,1),"visible selection stays in the approved region");
        Check(InputRules.Capture("Take a screenshot of the first chart")&&InputRules.Paste("Tire um print e cole aqui"),"explicit image requests");
        foreach(var text in new[]{"print my document","describe the screenshot","How do I take a screenshot?","do not take a screenshot","don’t save any screenshots","observe only and screenshot","sem tirar um print","take a screenshot without using the clipboard"})
            Check(!InputRules.Capture(text),"capture restricted for "+text);
        Check(!InputRules.Paste("Take a screenshot, but don\u2019t paste it anywhere")&&
              !InputRules.Paste("Tire um print sem colar")&&InputRules.Capture("Can you screenshot this chart?"),
              "a capture request does not imply permission to paste");
        using(var picture=new Bitmap(113,77)){
            using(var graphics=Graphics.FromImage(picture)){
                graphics.Clear(Color.SteelBlue);
                graphics.FillEllipse(Brushes.DarkOrange,15,10,75,57);
            }
            var evidence=new PasteEvidence(picture);
            using var field=new Bitmap(269,119);
            using(var g=Graphics.FromImage(field)){
                g.Clear(Color.White);
                g.DrawImageUnscaled(picture,156,42);
            }
            Check(evidence.Find(field,out var bounds)==PasteEvidence.Count.One&&bounds==new Rectangle(156,42,113,77),"match the entire visible image to the bottom right edge");
            field.SetPixel(268,118,Color.Crimson);
            Check(evidence.Find(field,out bounds)==PasteEvidence.Count.None&&bounds.IsEmpty,"a one-pixel error invalidates the destination");
            field.SetPixel(268,118,Color.SteelBlue);
            using(var g=Graphics.FromImage(field))g.DrawImageUnscaled(picture,0,0);
            Check(evidence.Find(field,out bounds)==PasteEvidence.Count.Multiple&&bounds.IsEmpty,"two destination copies are ambiguous");
            using var clipped=new Bitmap(112,77);
            Check(evidence.Find(clipped)==PasteEvidence.Count.None,"a partial crop is never a complete insertion");
            using(var cancel=new CancellationTokenSource()){
                cancel.Cancel();
                try{evidence.Find(picture,cancel.Token);throw new Exception("Ignored cancellation");}
                catch(OperationCanceledException){Check(true,"stop interrupts image verification");}
            }
            using(var flat=new Bitmap(11,11)){
                using(var g=Graphics.FromImage(flat))g.Clear(Color.White);
                Check(new PasteEvidence(flat).Find(field)==PasteEvidence.Count.Multiple,"uniform background cannot certify a unique insertion");
            }
            var handle=WindowsTransfer.PrepareImage(picture);
            try{
                using var clone=Image.FromHbitmap(handle);
                Check(WindowsTransfer.SamePixels(picture,clone),"all native Windows CF_BITMAP pixels survive preparation");
                clone.SetPixel(112,76,Color.Crimson);
                Check(!WindowsTransfer.SamePixels(picture,clone),"a one-pixel difference on a padded last row fails verification");
            }finally{DeleteObject(handle);}
            using var mismatch=new Bitmap(113,76);
            Check(!WindowsTransfer.SamePixels(picture,mismatch),"different native image extent rejected");
        }
        var port=new SamplePort();
        var transfer=new Transfer(port);
        Check(Denied(transfer.CheckCopy),"prior clipboard cannot supply a paste");
        var old=transfer.BeginCopy();
        Check(!transfer.ConfirmCopy(old,91),"no clipboard change gives no receipt");
        port.value=new(32,92);
        Check(!transfer.ConfirmCopy(old,91)&&Denied(transfer.CheckCopy),"foreign source cannot grant a receipt");
        port.value=new(33,91);
        Check(transfer.ConfirmCopy(old,91)&&!Denied(transfer.CheckCopy),"same-request verified source");
        port.value=new(34,91);
        Check(Denied(transfer.CheckCopy),"a newer copy from the same application revokes the receipt");
        using var b=new Bitmap(9,16);
        transfer.BeginSelection();
        port.value=new(35,95);
        Check(Denied(()=>transfer.Publish(b,true))&&port.value.Sequence==35,"newer clipboard survives a screenshot");
        transfer.BeginSelection();transfer.Publish(b,true);
        transfer.CheckImage();
        Check(Denied(transfer.CheckCopy)&&Denied(()=>transfer.Publish(b,true)),"no replay of temporary image via shortcut or second publish");
        port.value=new(37,99);
        Check(Denied(transfer.CheckImage)&&transfer.Finish()&&port.value==new ClipboardStamp(37,99),"preserve clipboard replacement during image paste");
    }

    [DllImport("gdi32.dll")] static extern bool DeleteObject(nint obj);
    [DllImport("user32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern nint CreateWindowStation(string name,uint flags,uint access,nint security);
    [DllImport("user32.dll",SetLastError=true)] static extern bool SetProcessWindowStation(nint station);
    [DllImport("user32.dll")] static extern nint GetProcessWindowStation();
    [DllImport("user32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern nint CreateDesktop(string name,nint device,nint mode,uint flags,uint access,nint security);
    [DllImport("user32.dll",SetLastError=true)] static extern bool SetThreadDesktop(nint desktop);

    // Run as a separate, short-lived process. No access to the interactive
    // clipboard, even for backup. All station handles die with the process.
    internal static int PrivateStation(){
        try{
            var original=GetProcessWindowStation();
            var station=CreateWindowStation("DeskPilotLab"+Guid.NewGuid().ToString("N"),0,0x0f,0);
            if(station==0||station==original)throw new Win32Exception("Cannot create a private station. "+Marshal.GetLastWin32Error());
            if(!SetProcessWindowStation(station))throw new Win32Exception("Cannot attach the private station. "+Marshal.GetLastWin32Error());
            if(GetProcessWindowStation()!=station)throw new InvalidOperationException("Unverified private station.");
            var desk=CreateDesktop("Lab",0,0,0,0x1ff,0);
            if(desk==0||!SetThreadDesktop(desk))throw new Win32Exception();
            return ExerciseWindows();
        }catch(Exception e){Console.Error.WriteLine(e);return 1;}
    }

    static int ExerciseWindows(){
        using var host=new Form{Text="DeskPilot private clipboard"};
        using var editor=new RichTextBox();
        host.Controls.Add(editor);
        host.Show();
        using var picture=new Bitmap(87,61);
        using(var g=Graphics.FromImage(picture))g.Clear(Color.SteelBlue);
        var transfer=new Transfer(new WindowsTransfer());
        transfer.BeginSelection();
        transfer.Publish(picture,true);
        transfer.CheckImage();
        Check(Clipboard.ContainsData(WindowsTransfer.ExcludeHistory),"temporary selection excluded from Windows history");
        using(var read=Clipboard.GetImage() as Bitmap){
            Check(read!=null&&read.Size==picture.Size&&read.GetPixel(5,5).ToArgb()==Color.SteelBlue.ToArgb(),"private Windows clipboard image dimensions and sample color");
        }
        editor.Text="Before | After";
        editor.Select(7,1);
        editor.Paste();
        Check(editor.Rtf!.Contains(@"\pict")&&editor.Text.StartsWith("Before ")&&editor.Text.EndsWith(" After"),"Windows RichEdit inserts the image and retains neighbors");
        Check(transfer.Finish()&&!Clipboard.ContainsImage(),"temporary image cleared");
        var prior=transfer.BeginCopy();
        editor.Text="Sample orbit";
        editor.Select(7,5);
        editor.Copy();
        Check(transfer.ConfirmCopy(prior,(uint)Environment.ProcessId),"real Windows copy is attributable to its source");
        transfer.CheckCopy();
        editor.Select(editor.TextLength,0);editor.Paste();
        Check(editor.Text=="Sample orbitorbit","real Windows text transfer");
        transfer.BeginSelection();
        Check(Denied(()=>transfer.Publish(picture,true))&&Clipboard.GetText()=="orbit","temporary paste preserves existing Windows data");
        transfer.BeginSelection();
        transfer.Publish(picture,false);
        Check(transfer.Finish()&&Clipboard.ContainsImage(),"requested clipboard export persists");
        return 0;
    }
}
