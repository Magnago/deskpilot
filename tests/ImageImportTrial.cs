using System.Runtime.InteropServices;
using DeskPilot;
using System.Windows.Automation;
using static Checks;
using OleData=System.Runtime.InteropServices.ComTypes.IDataObject;

// In-memory OLE ingress on a hidden RichEdit. No Paste, WM_PASTE,
// clipboard access, window activation, keyboard, mouse, or screen capture.
internal static partial class ImageImportTrial
{
    [DllImport("user32.dll")] static extern nint SendMessageW(nint window,uint message,nint w,out nint result);
    [DllImport("user32.dll")] static extern uint MsgWaitForMultipleObjectsEx(uint count,ref nint handles,uint timeout,uint mask,uint flags);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(nint obj);

    // Preserve the slot order of IRichEditOle in RichOle.h. Only the object
    // count and ImportDataObject slots are invoked by this test.
    [ComImport,Guid("00020D00-0000-0000-C000-000000000046"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IRichEditOle {
        void GetClientSite();
        [PreserveSig] int GetObjectCount();
        void GetLinkCount();void GetObject();void InsertObject();void ConvertObject();
        void ActivateAs();void SetHostNames();void SetLinkAvailable();void SetDvaspect();
        void HandsOffStorage();void SaveCompleted();void InPlaceDeactivate();
        void ContextSensitiveHelp();void GetClipboardData();
        [PreserveSig] int ImportDataObject([MarshalAs(UnmanagedType.Interface)] OleData data,ushort format,nint meta);
    }

    static Bitmap Pattern(int w,int h){
        var b=new Bitmap(w,h);
        using var g=Graphics.FromImage(b);
        g.Clear(Color.LightCyan);
        g.FillRectangle(Brushes.Teal,0,0,w/3,h);
        g.FillEllipse(Brushes.Crimson,w/4,h/4,w/2,h/2);
        g.FillRectangle(Brushes.DarkOrchid,w-1,h-1,1,1);
        return b;
    }

    internal static int Run(){
        try{return Exercise();}catch(Exception e){Console.Error.WriteLine(e);return 1;}
    }
    static Desktop.DraftText Snapshot(nint hwnd,Desktop.DraftText? prior=null,Rectangle? region=null){
        var clock=System.Diagnostics.Stopwatch.StartNew();
        var worker=Task.Run(()=>{
            var node=AutomationElement.FromHandle(hwnd);
            var text=(TextPattern)node.GetCurrentPattern(TextPattern.Pattern);
            return Desktop.ReadDraft(text,prior,region);
        });
        // UIA calls back into this STA. Wait for work or completion without
        // adding a scheduler tick to each accessibility call.
        using var done=((IAsyncResult)worker).AsyncWaitHandle;
        nint handle=done.SafeWaitHandle.DangerousGetHandle();
        const long until=4000;
        while(!worker.IsCompleted&&clock.ElapsedMilliseconds<until){
            uint result=MsgWaitForMultipleObjectsEx(1,ref handle,100,0x04ff,4);
            if(result==1)Application.DoEvents();
            else if(result==uint.MaxValue)throw new Exception("Message wait failed.");
        }
        if(!worker.IsCompleted)throw new TimeoutException("RichEdit accessibility timeout.");
        Console.WriteLine($"Selection read {clock.Elapsed.TotalMilliseconds:F2} ms");
        return worker.GetAwaiter().GetResult();
    }

    internal static int RunBoundaries(bool distant=false){
        try{
            Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
            if(Application.OleRequired()!=ApartmentState.STA)throw new Exception("STA required.");
            int misses=0;
            foreach(var lines in distant?new[]{1600,2450,3179}:new[]{48,240,1600,2450,-120})
                foreach(bool replace in new[]{true,false})
                    misses+=Repeated(lines,replace,distant);
            Console.WriteLine($"Unexpected decisions {misses}");
            return misses==0?0:1;
        }catch(Exception e){Console.Error.WriteLine(e);return 2;}
    }

    // Identical paragraphs at two locations defeat a local-only comparison.
    // Use real inline objects. Never direct input at the operator's desktop.
    static int Repeated(int lines,bool replace,bool distant){
        using var host=new Form{ShowInTaskbar=false};
        using var editor=new RichTextBox{Size=new Size(640,360),DetectUrls=false,WordWrap=false,
            BorderStyle=BorderStyle.None,ScrollBars=RichTextBoxScrollBars.None};
        host.Controls.Add(editor);
        var hwnd=editor.Handle;
        string rows=string.Concat(Enumerable.Repeat("Laboratory block / stage 42.\n",Math.Abs(lines)));
        string block=rows+"|\n"+rows;
        editor.Text=lines>0?block+block:"|\n"+rows+rows+rows+"|";
        string initial=editor.Text;
        int at=initial.IndexOf('|'),other=initial.LastIndexOf('|'),count=replace?1:0;
        if(lines<0&&!replace)(at,other)=(initial.Length,at);
        Console.WriteLine($"Fixture units={initial.Length} replace={replace} left={at} right={other}");
        int failures=0;
        void Expect(bool ok,string name){
            Console.WriteLine((ok?"PASS  ":"MISS  ")+name);
            if(!ok)failures++;
        }
        void Select(int i,int n){editor.Select(i,n);editor.ScrollToCaret();}
        Select(at,count);
        var before=Snapshot(hwnd);
        Expect(before==Snapshot(hwnd),"stable original selection");
        if(distant){
            Expect(before.Complete,"complete projection of the large draft");
            foreach(int index in new[]{1,initial.Length-4}){
                string old=initial[index].ToString();
                if(old is "\n" or "X")throw new Exception("Invalid synthetic mutation");
                Select(index,1);editor.SelectedText="X";Select(at,count);
                if(editor.Text.Length!=initial.Length||editor.Text[index]!='X')throw new Exception("No synthetic change");
                Expect(Snapshot(hwnd)!=before,index<at?"preflight far left":"preflight far right");
                Select(index,1);editor.SelectedText=old;Select(at,count);
                Expect(Snapshot(hwnd)==before,"original restored before transfer");
            }
        }
        Select(other,count);
        var second=Snapshot(hwnd);
        Expect(before!=second,"refuse identical passage at another offset before transfer");
        Select(at,count);
        if(SendMessageW(hwnd,0x400+60,0,out var ptr)==0||ptr==0)
            throw new Exception("No RichEdit interface.");
        IRichEditOle target;
        try{target=(IRichEditOle)Marshal.GetObjectForIUnknown(ptr);}
        finally{Marshal.Release(ptr);}
        using var picture=Pattern(121,85);
        var handle=WindowsTransfer.PrepareImage(picture);
        try{
            using var native=Image.FromHbitmap(handle);
            var data=new DataObject();
            data.SetData(DataFormats.Bitmap,false,native);
            if(host.Visible||target.ImportDataObject((OleData)data,2,0)!=0||target.GetObjectCount()!=1)
                throw new Exception("Expected one private object.");
            var evidence=new PasteEvidence(picture);
            Rectangle Region(){
                using var view=new Bitmap(editor.Width,editor.Height);
                editor.DrawToBitmap(view,new Rectangle(Point.Empty,view.Size));
                if(evidence.Find(view,out var region)!=PasteEvidence.Count.One)
                    throw new Exception("Expected exactly one intact image.");
                region.Offset(editor.PointToScreen(Point.Empty));
                return region;
            }
            bool Accepted(Desktop.DraftText previous,Rectangle box){
                try{Snapshot(hwnd,previous,box);return true;}catch(Handoff ex){Console.WriteLine("Declined "+ex.Message);return false;}
            }
            Expect(editor.Text[..at]==initial[..at]&&editor.Text[(at+1)..]==initial[(at+count)..],
                "exact insertion and independent full text");
            Select(at+1,0);
            var box=Region();
            foreach(var (start,length,name) in new[]{(at,0,"before"),(at,1,"selected"),(at+1,0,"after")}){
                // Selecting an object can paint a highlight over it. Inspect
                // the provider at the same scroll position after selection.
                editor.Select(start,length);
                Expect(Accepted(before,box),"correct insertion "+name);
                Expect(!Accepted(second,box),"reject wrong occurrence "+name);
            }
            // Change text far outside the old window without moving the image.
            // Test same-length collateral changes within the supported full projection.
            if(lines>0&&(initial.Length<=65536||distant)){
                int[] positions=distant?[1,at-750,at+750,editor.Text.Length-4]:[at-750,at+750];
                foreach(int index in positions){
                    string prior=editor.Text[index].ToString();
                    if(prior is "\n" or "X")throw new Exception("Invalid synthetic mutation");
                    int size=editor.TextLength;
                    Select(index,1);
                    editor.SelectedText="X";
                    Select(at,0);
                    if(editor.TextLength!=size||editor.Text[index]!='X')throw new Exception("Synthetic edit was not length preserving");
                    Expect(!Accepted(before,Region()),index<at?"distant damage before":"distant damage after");
                    Select(index,1);
                    editor.SelectedText=prior;
                    Select(at,0);
                    Expect(Accepted(before,Region()),"restored distant content");
                }
            }
            Expect(!host.Visible&&target.GetObjectCount()==1,"hidden editor still holds exactly one object");
        }finally{DeleteObject(handle);Marshal.ReleaseComObject(target);}
        return failures;
    }

    // Keep a real RichEdit and OLE object alive across the two inspections.
    // All edits are made directly in a hidden fixture. No clipboard or OS input.
    internal static int LateChanges(){
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        if(Application.OleRequired()!=ApartmentState.STA)throw new Exception("STA required.");
        foreach(bool accessible in new[]{true,false})
        foreach(bool longDraft in accessible?new[]{false,true}:new[]{false})
        foreach(string mutation in accessible?
            new[]{"stable","replace","shift","duplicate","remove","pixel","cancel","earlier","later","distant","unavailable","changed-report","cancel-read"}:
            new[]{"stable","replace","shift","duplicate","remove","pixel","cancel"}){
            using var host=new Form{ShowInTaskbar=false};
            using var editor=new RichTextBox{Size=new(640,360),DetectUrls=false,WordWrap=false,
                ScrollBars=RichTextBoxScrollBars.None,BorderStyle=BorderStyle.None,Text="Start\n|\nEnd"};
            if(longDraft)editor.AppendText("\n"+string.Concat(Enumerable.Repeat("A line for the rehearsal.\n",440)));
            host.Controls.Add(editor);
            var hwnd=editor.Handle;
            int at=editor.Text.IndexOf('|');
            editor.Select(at,1);
            var draft=accessible?Snapshot(hwnd):null;
            if(SendMessageW(hwnd,0x400+60,0,out var ptr)==0||ptr==0)throw new Exception("Missing private editor");
            IRichEditOle target;
            try{target=(IRichEditOle)Marshal.GetObjectForIUnknown(ptr);}
            finally{Marshal.Release(ptr);}
            using var image=Pattern(121,85);
            var handle=WindowsTransfer.PrepareImage(image);
            try{
                using var bitmap=Image.FromHbitmap(handle);
                var data=new DataObject();
                data.SetData(DataFormats.Bitmap,false,bitmap);
                void Insert(){
                    if(host.Visible||target.ImportDataObject((OleData)data,2,0)!=0)throw new Exception("Object insertion failed");
                }
                Insert();
                editor.Select(at+1,0);
                var proof=new PasteEvidence(image);
                using var stop=new CancellationTokenSource();
                int probes=0,reads=0;
                (PasteEvidence.Count Count,Rectangle Region) Inspect(bool damaged=false){
                    probes++;
                    using var render=new Bitmap(editor.Width,editor.Height);
                    editor.DrawToBitmap(render,new Rectangle(Point.Empty,render.Size));
                    if(damaged){
                        if(proof.Find(render,out var region)!=PasteEvidence.Count.One)throw new Exception("Expected one object");
                        int x=region.Right-1,y=region.Bottom-1;
                        var pixel=render.GetPixel(x,y);
                        render.SetPixel(x,y,Color.FromArgb(pixel.R^1,pixel.G,pixel.B));
                    }
                    var count=proof.Find(render,out var bounds,stop.Token);
                    if(count==PasteEvidence.Count.One)bounds.Offset(editor.PointToScreen(Point.Empty));
                    return (count,bounds);
                }
                var first=Inspect();
                if(first.Count!=PasteEvidence.Count.One||target.GetObjectCount()!=1)throw new Exception("Initial evidence");
                Task<Desktop.DraftText?> Text(){
                    reads++;
                    if(reads==2&&mutation=="unavailable")return Task.FromResult<Desktop.DraftText?>(null);
                    if(reads==2&&mutation=="cancel-read")throw new OperationCanceledException();
                    if(reads==2&&mutation=="changed-report"){
                        var updated=Snapshot(hwnd,draft,first.Region);
                        return Task.FromResult<Desktop.DraftText?>(updated with{Selected="changed provider report"});
                    }
                    return Task.FromResult<Desktop.DraftText?>(Snapshot(hwnd,draft,first.Region));
                }
                (PasteEvidence.Count Count,Rectangle Region) second=default;
                Task<(PasteEvidence.Count,Rectangle)> Again(){
                    if(reads!=(accessible?1:0))throw new Exception("Unexpected verification order");
                    switch(mutation){
                        case "replace":editor.Select(at,1);editor.SelectedText="x";break;
                        case "shift":editor.Select(at,0);editor.SelectedText="   ";break;
                        case "duplicate":editor.Select(at+1,0);Insert();break;
                        case "remove":editor.Select(at,1);editor.SelectedText="";break;
                        case "cancel":stop.Cancel();break;
                        case "earlier" or "later" or "distant":
                            int pos=mutation=="earlier"?1:mutation=="later"?at+2:editor.TextLength-1;
                            string old=editor.Text;
                            editor.Select(pos,1);
                            editor.SelectedText="X";
                            editor.Select(at+1,0);
                            if(old[pos]=='X'||editor.Text!=old[..pos]+"X"+old[(pos+1)..])
                                throw new Exception("Fixture mutation failed");
                            break;
                    }
                    second=Inspect(mutation=="pixel");
                    if(mutation is ("earlier" or "later" or "distant")&&second!=first)
                        throw new Exception("Text-only change moved the image");
                    return Task.FromResult(second);
                }
                string result;
                try{result=Desktop.ReviewInsertion(first,draft,Text,Again).GetAwaiter().GetResult().ToString();}
                catch(Handoff){result="rejected";}
                catch(OperationCanceledException){result="cancelled";}
                var expected=mutation switch{"stable"=>accessible?"Full":"Pixels","cancel" or "cancel-read"=>"cancelled",_=>"rejected"};
                int expectedReads=!accessible?0:second==first?2:1;
                Console.WriteLine($"Late text={accessible} long={longDraft} change={mutation} result={result} probes={probes} reads={reads} final={second.Count} objects={target.GetObjectCount()}");
                if(host.Visible||result!=expected||probes!=2||reads!=expectedReads||
                   mutation=="duplicate"&&(target.GetObjectCount()!=2||second.Count!=PasteEvidence.Count.Multiple)||
                   mutation=="shift"&&(second.Count!=PasteEvidence.Count.One||second.Region==first.Region)||
                   mutation=="stable"&&target.GetObjectCount()!=1)throw new Exception("Unexpected final decision");
            }finally{DeleteObject(handle);Marshal.ReleaseComObject(target);}
        }
        return 0;
    }

    static int Exercise(){
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        if(Application.OleRequired()!=ApartmentState.STA)throw new Exception("STA required.");
        foreach(var size in new[]{new Size(87,61),new Size(160,92),new Size(213,107)}){
            using var host=new Form{ShowInTaskbar=false};
            using var editor=new RichTextBox{Size=new Size(640,360),DetectUrls=false,
                BorderStyle=BorderStyle.None,ScrollBars=RichTextBoxScrollBars.None,Text="Before\n|\nAfter"};
            host.Controls.Add(editor);
            var hwnd=editor.Handle;
            bool longer=size.Width!=87;
            if(longer)editor.AppendText("\n"+string.Concat(Enumerable.Repeat("Synthetic course schedule 42.\n",420)));
            if(size.Width==213)editor.Text=string.Concat(Enumerable.Repeat("Earlier synthetic line.\n",45))+editor.Text;
            string initial=editor.Text;
            int at=initial.IndexOf('|');
            editor.Select(at,1);
            editor.ScrollToCaret();
            var draft=Snapshot(hwnd);
            Check(draft.Local==longer&&draft.Selected=="|"&&draft==Snapshot(hwnd),"stable text selection and verification scope");
            editor.Select(editor.Text.IndexOf('|')+1,0);
            Check(draft!=Snapshot(hwnd),"changed selection detected before import");
            editor.Select(editor.Text.IndexOf('|'),1);
            if(SendMessageW(hwnd,0x400+60,0,out var ptr)==0||ptr==0)
                throw new Exception("Cannot obtain RichEdit interface.");
            IRichEditOle target;
            try{target=(IRichEditOle)Marshal.GetObjectForIUnknown(ptr);}
            finally{Marshal.Release(ptr);}
            try{
                using var picture=Pattern(size.Width,size.Height);
                var handle=WindowsTransfer.PrepareImage(picture);
                try{
                    using var native=Image.FromHbitmap(handle);
                    var data=new DataObject();
                    data.SetData(DataFormats.Bitmap,false,native);
                    Check(!host.Visible&&target.GetObjectCount()==0,"hidden empty sample editor");
                    int hr=target.ImportDataObject((OleData)data,2,0);
                    Console.WriteLine($"Import {size.Width}x{size.Height} at {editor.DeviceDpi} dpi / HRESULT {hr:X8}, objects {target.GetObjectCount()}");
                    Check(hr==0&&target.GetObjectCount()==1,"one native embedded image");
                    Check(editor.Text.Length==initial.Length&&editor.Text[..at]==initial[..at]&&
                        editor.Text[(at+1)..]==initial[(at+1)..]&&editor.Text[at]!='|',"original neighboring lines and replaced placeholder");
                    using var rendered=new Bitmap(editor.Width,editor.Height);
                    editor.DrawToBitmap(rendered,new Rectangle(Point.Empty,rendered.Size));
                    var count=new PasteEvidence(picture).Find(rendered,out var region);
                    region.Offset(editor.PointToScreen(Point.Empty));
                    Console.WriteLine($"Sample region {region} dpi {editor.DeviceDpi}");
                    bool Rejected(Rectangle? bounds){
                        try{Snapshot(hwnd,draft,bounds);return false;}catch(Handoff){return true;}
                    }
                    var preserved=Snapshot(hwnd,draft,region);
                    Check(preserved.Local==longer,"native text projection verified after import");
                    Console.WriteLine("Visible source-size matches "+count);
                    Check(count==PasteEvidence.Count.One,"native-size exact RGB content");
                    if(preserved.Selected==" "||preserved.Right.StartsWith(" ")){
                        var shifted=region;
                        shifted.Offset(14,0);
                        Check(Rejected(null)&&Rejected(shifted),"missing or displaced object proof rejected");
                    }
                    editor.Select(at+1,0);
                    Check(Snapshot(hwnd,draft,region).Local==longer,"caret after embedded object");
                    editor.Select(at,1);
                    Check(Snapshot(hwnd,draft,region).Local==longer,"selected embedded object");
                    foreach(int changed in new[]{at-7,at+2}){
                        editor.Select(changed,1);editor.SelectedText="X";editor.Select(at,0);
                        Check(Rejected(region)&&target.GetObjectCount()==1,
                            changed<at?"damage before image detected":"damage after image detected");
                        editor.Select(changed,1);editor.SelectedText=initial[changed].ToString();
                    }
                    editor.Select(at,1);editor.SelectedText=" ";editor.Select(at,0);
                    Check(target.GetObjectCount()==0&&Rejected(region),"ordinary space cannot certify an embedded image");
                }finally{DeleteObject(handle);}
            }finally{Marshal.ReleaseComObject(target);}
        }
        return 0;
    }
}
