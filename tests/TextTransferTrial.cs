using System.Diagnostics;
using System.Text.Json;
using System.Windows.Automation;
using DeskPilot;
using Range=DeskPilot.Desktop.WordRange;

// Owned controls only. Never use Clipboard, Copy, Cut, Paste or global input.
// The private fixture writes the synthetic selection to the destination.
// Read the actual ranges through UIA for each control before and after.
internal static partial class TextTransferTrial
{
    sealed class Port:ITransferPort
    {
        internal ClipboardStamp stamp=new(11,91);
        public ClipboardStamp ReadStamp()=>stamp;
        public ClipboardStamp PutImage(Bitmap image,ClipboardStamp expected,bool temporary)=>throw new Exception();
        public bool ClearTemporary(ClipboardStamp expected)=>throw new Exception();
    }

    static TextBoxBase Editor(bool rich){
        TextBoxBase e=rich?new RichTextBox{DetectUrls=false}:new TextBox();
        e.Multiline=true;e.Size=new(780,160);
        _=e.Handle;
        return e;
    }
    static async Task<Range?> Read(TextBoxBase e){
        if(e.Parent!=null||e.IsDisposed||e.InvokeRequired)throw new Exception("Invalid fixture");
        var hwnd=e.Handle;
        var range=await Task.Run(()=>Desktop.ReadRange(AutomationElement.FromHandle(hwnd),true,false))
            .WaitAsync(TimeSpan.FromSeconds(2));
        if(e.Handle!=hwnd)throw new Exception("Handle changed");
        return range;
    }
    static bool Permitted(Transfer t){
        try{t.CheckCopy();return true;}catch(Handoff){return false;}
    }
    static async Task Case(bool rich,bool cut,string fault){
        using var source=Editor(rich);
        using var dest=Editor(!rich);
        using var cancel=new CancellationTokenSource();
        var port=new Port();
        var transfer=new Transfer(port);
        string text=fault switch{
            "long"=>new string('k',1800)+"Café",
            "marks" or "normalized"=>"cafe\u0301",
            "repeat"=>"repeat repeat repeat",
            "punctuation"=>"  amanhã, 17:30!  ",
            "unicode"=>"campo 🪁 céu",
            _=>"Blue lake"
        };
        string prefix=fault=="long"?new string('z',3500):"A ";
        string suffix=fault=="long"?new string('p',2200):"  amanhã";
        string old=fault=="insert"?"":"other";
        source.Text="Keep "+text+" safe";
        source.Select(5,text.Length);
        dest.Text=prefix+old+suffix;
        dest.Select(prefix.Length,old.Length);
        string result="accepted",stage="source";
        int delivery=0,observations=0;
        bool copyConfirmed=false;
        string? note=null;
        long start=Stopwatch.GetTimestamp();
        try{
            var prior=transfer.BeginCopy();
            var copy=transfer.PrepareText(cut?"ctrl+x":"ctrl+c",await Read(source))??throw new Exception("No source");
            if(fault=="source-shift")source.Select(0,4);
            copy.Before(await Read(source));
            transfer.BeforeCopy(prior);
            var payload=source.SelectedText;
            if(cut)source.SelectedText="";
            if(fault=="source-damage")source.Text="Broken";
            port.stamp=new(12,91);
            await transfer.AwaitCopy(prior,91,()=>{},cancel.Token);
            await copy.Confirm(()=>Read(source),()=>{},cancel.Token);
            if(!transfer.HasTextSource||source.Text!="Keep "+(cut?"":text)+" safe")throw new Exception("Source not preserved");
            copyConfirmed=true;
            stage="preflight";
            var paste=transfer.PrepareText("ctrl+v",await Read(dest))??throw new Exception("No destination");
            if(fault=="destination-shift")dest.Select(0,0);
            if(fault=="destination-damage")dest.Text="Changed";
            paste.Before(await Read(dest));
            if(fault=="owner")port.stamp=new(13,90);
            transfer.CheckCopy();
            stage="readback";
            delivery++;
            if(fault is not ("delayed" or "ignored" or "cancel" or "takeover")){
                dest.SelectedText=fault switch{
                    "wrong"=>"Blue fake","truncated"=>payload[..^1],"duplicate"=>payload+payload,
                    "normalized"=>payload.Normalize(),"empty"=>"",_=>payload
                };
            }
            if(fault is "left" or "right"){
                string line=dest.Text;
                dest.Text=fault=="left"?"X"+line[1..]:line[..^1]+"X";
                dest.Select(prefix.Length+text.Length,0);
            }
            if(fault=="caret")dest.Select(0,0);
            if(fault=="selection")dest.Select(prefix.Length,text.Length);
            async Task<Range?> View(){
                observations++;
                if(fault=="delayed"&&observations==3)dest.SelectedText=payload;
                if(fault=="cancel")cancel.Cancel();
                if(fault=="takeover")throw new OperatorIntervention("operator");
                if(fault=="unavailable")return null;
                var visible=await Read(dest);
                if(fault=="changed-owner")port.stamp=new(13,91);
                return fault=="terminal"&&visible!=null?visible with{ValueTail=visible.ValueTail+"!"}:visible;
            }
            note=await paste.Confirm(View,()=>{},cancel.Token);
        }catch(Handoff){result="handoff";}
        catch(OperationCanceledException){result="cancel";}
        catch(OperatorIntervention){result="takeover";}
        finally{if(note==null)transfer.ForgetCopy();}
        double ms=Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        bool expected=fault is "exact" or "long" or "marks" or "unicode" or "repeat" or "insert" or "punctuation" or "delayed";
        bool actual=dest.Text==prefix+text+suffix&&dest.SelectionLength==0&&dest.SelectionStart==prefix.Length+text.Length;
        bool receipt=Permitted(transfer);
        bool ok=expected==(result=="accepted")&&(!expected||actual)&&receipt==expected&&
            transfer.HasTextSource==expected&&delivery==(stage=="readback"?1:0)&&
            (note==null||!note.Contains(text,StringComparison.Ordinal));
        transfer.Finish();
        ok&=!transfer.HasTextSource&&!Permitted(transfer);
        Console.WriteLine(JsonSerializer.Serialize(new{rich,cut,fault,stage,result,delivery,observations,actual,copyConfirmed,receipt,ms,ok}));
        if(!ok)throw new Exception("Unexpected transfer result "+fault);
    }
    internal static int Run(bool late=false,bool early=false,bool position=false,bool click=false){
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        using var app=new ApplicationContext();
        int code=1;
        async void Start(object? o,EventArgs args){
            Application.Idle-=Start;
            try{
                if(click){await ClickPositions();code=0;return;}
                if(position){await Positions();code=0;return;}
                if(early){await Early();code=0;return;}
                if(late){await Late();code=0;return;}
                foreach(bool rich in new[]{false,true})
                foreach(bool cut in new[]{false,true})
                foreach(string fault in ("exact long marks unicode repeat insert punctuation delayed source-shift source-damage "+
                    "destination-shift destination-damage owner wrong truncated duplicate normalized empty left right caret "+
                    "selection cancel takeover unavailable changed-owner terminal ignored").Split(' '))
                    await Case(rich,cut,fault);
                code=0;
            }catch(Exception e){Console.Error.WriteLine(e);}
            finally{app.ExitThread();}
        }
        Application.Idle+=Start;
        Application.Run(app);
        return code;
    }
    internal static void Rules(){
        var transfer=new Transfer(new Port());
        foreach(string key in new[]{"ctrl+c","ctrl+x","ctrl+v"}){
            Checks.Check(transfer.PrepareText(key,null)==null,"unavailable editor cannot certify a text transfer");
            Checks.Check(transfer.PrepareText(key,new("x","","y"))==null,"no source claim without selected text");
        }
        Checks.Check(transfer.PrepareText("ctrl+c",new("a","\ufffc","b"))==null,"embedded object is not text evidence");
        var signature=new Transfer.TextSignature("ação. ");
        Checks.Check(signature.Matches("ação. ")&&!signature.Matches("acao. ")&&!signature.Matches("ação."),
            "text signature preserves accents and trailing spaces");
    }
}
