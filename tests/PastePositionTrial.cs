using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using DeskPilot;
using OleData=System.Runtime.InteropServices.ComTypes.IDataObject;

internal static partial class ImageImportTrial
{
    // Exercise the provider and both pixel observations on a hidden RichEdit.
    // The fixture owns the data object. No OS clipboard or input simulation.
    internal static int Positions(bool extra=false){
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        if(Application.OleRequired()!=ApartmentState.STA)throw new Exception("STA required.");
        int failures=0;
        foreach(bool large in new[]{false,true})
        foreach(bool replace in new[]{false,true}){
            using var host=new Form{ShowInTaskbar=false};
            using var editor=new RichTextBox{Size=new(710,400),DetectUrls=false,WordWrap=false,
                ScrollBars=RichTextBoxScrollBars.None,BorderStyle=BorderStyle.None};
            host.Controls.Add(editor);
            var hwnd=editor.Handle;
            string around=extra?"Revisão 7 — α\nCampo | final\nOutra linha":"Start\n|\nEnd";
            editor.Text=around+(large?new string('x',extra?8345:11750):"");
            var original=editor.Text;
            int at=original.IndexOf('|'),len=replace?1:0;
            editor.Select(at,len);
            var draft=Snapshot(hwnd);
            if(draft.Local!=large||draft.Selected!=original.Substring(at,len))throw new Exception("Original selection");
            if(SendMessageW(hwnd,0x400+60,0,out var ptr)==0||ptr==0)throw new Exception("Missing private editor");
            IRichEditOle target;
            try{target=(IRichEditOle)Marshal.GetObjectForIUnknown(ptr);}
            finally{Marshal.Release(ptr);}
            using var image=extra?Pattern(143,67):Pattern(121,85);
            var handle=WindowsTransfer.PrepareImage(image);
            try{
                using var bitmap=Image.FromHbitmap(handle);
                var data=new DataObject();
                data.SetData(DataFormats.Bitmap,false,bitmap);
                if(host.Visible||target.ImportDataObject((OleData)data,2,0)!=0||target.GetObjectCount()!=1||
                   editor.Text[..at]!=original[..at]||editor.Text[(at+1)..]!=original[(at+len)..])
                    throw new Exception("Private insertion failed");
                var proof=new PasteEvidence(image);
                (PasteEvidence.Count Count,Rectangle Region) Inspect(){
                    using var render=new Bitmap(editor.Width,editor.Height);
                    editor.DrawToBitmap(render,new Rectangle(Point.Empty,render.Size));
                    var count=proof.Find(render,out var bounds);
                    if(count!=PasteEvidence.Count.One)throw new Exception("Image not unique");
                    bounds.Offset(editor.PointToScreen(Point.Empty));
                    return (count,bounds);
                }
                editor.Select(at+1,0);
                var first=Inspect();
                foreach(string name in new[]{"before","after","selected","far-left","far-right","other-selection",
                                           "extended","cross-left","cross-right","late-away","late-selection"}){
                    bool valid=name is "before" or "after" or "selected";
                    var (start,count)=name switch{
                        "before" or "cross-right"=>(at,0),"selected"=>(at,1),"far-left"=>(1,0),
                        "far-right"=>(at+3,0),"other-selection"=>(1,2),"extended"=>(at,2),_=>(at+1,0)};
                    void Select(int index,int length){
                        editor.Select(index,length);
                        if(editor.SelectionStart!=index||editor.SelectionLength!=length)throw new Exception("Selection drift in fixture");
                    }
                    Select(start,count);
                    int reads=0,probes=0;
                    Task<Desktop.DraftText?> Text(){
                        reads++;
                        return Task.FromResult<Desktop.DraftText?>(Snapshot(hwnd,draft,first.Region));
                    }
                    Task<(PasteEvidence.Count,Rectangle)> InspectAgain(){
                        probes++;
                        var current=Inspect();
                        if(current!=first)throw new Exception("Image moved");
                        switch(name){
                            case "cross-left":Select(at,0);break;
                            case "cross-right":Select(at+1,0);break;
                            case "late-away":Select(1,0);break;
                            case "late-selection":Select(at,1);break;
                        }
                        return Task.FromResult(current);
                    }
                    var watch=Stopwatch.StartNew();
                    string result;
                    try{
                        // A selection highlight can obscure the pixels. For a
                        // selected range, exercise the provider alone.
                        if(count!=0){Text().GetAwaiter().GetResult();result="provider";}
                        else result=Desktop.ReviewInsertion(first,draft,Text,InspectAgain).GetAwaiter().GetResult().ToString();
                    }catch(Handoff){result="rejected";}
                    watch.Stop();
                    bool ok=result==(valid?(count!=0?"provider":"Full"):"rejected");
                    if(!ok)failures++;
                    Console.WriteLine(JsonSerializer.Serialize(new{large,replace,extra,name,valid,reads,probes,result,ok,ms=watch.Elapsed.TotalMilliseconds}));
                }
                if(host.Visible||target.GetObjectCount()!=1)throw new Exception("Unexpected fixture state");
            }finally{DeleteObject(handle);Marshal.ReleaseComObject(target);}
        }
        return failures==0?0:1;
    }
}
