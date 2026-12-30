using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows.Automation;
using DeskPilot;

// Measure a private RichEdit pipeline, not foreground input or screen latency.
// The only message destination is the invisible control owned by this test.
internal sealed class PrivateTypingTrial:TypingDevice.ITextSink,IDisposable
{
    [DllImport("user32.dll")] static extern nint SendMessageW(nint hwnd,uint message,nint w,nint l);
    readonly RichTextBox editor=new(){DetectUrls=false,WordWrap=false,Size=new(1000,80)};
    readonly Bitmap surface=new(1000,80);
    readonly List<long> rendered=[];
    readonly List<double> delivery=[],checks=[];
    string sample="";
    int seed;
    public void Dispose(){editor.Dispose();surface.Dispose();}
    public void Start(int seed,string sample){
        this.seed=seed;this.sample=sample;
        editor.Clear();rendered.Clear();delivery.Clear();checks.Clear();
    }
    public void Deliver(ushort key,long pressed){
        int i=rendered.Count;
        char c=char.ToLowerInvariant((char)key);
        if(editor.InvokeRequired||editor.Parent!=null||i!=checks.Count||i>=sample.Length||
            c!=sample[i]||c!=' '&&!char.IsAsciiLetterLower(c)&&!char.IsAsciiDigit(c))throw new Exception("Unexpected private edit.");
        SendMessageW(editor.Handle,0x0102,c,1); // WM_CHAR, fixed test text and digits
        editor.DrawToBitmap(surface,new Rectangle(Point.Empty,surface.Size));
        var now=Stopwatch.GetTimestamp();
        rendered.Add(now);
        delivery.Add(Stopwatch.GetElapsedTime(pressed,now).TotalMilliseconds);
        if(editor.Text!=sample[..(i+1)]||editor.SelectionStart!=i+1||editor.SelectionLength!=0)
            throw new Exception("Wrong private text or caret.");
    }
    public async Task Confirm(){
        var hwnd=editor.Handle;
        long start=Stopwatch.GetTimestamp();
        var value=await Task.Run(()=>{
            var node=AutomationElement.FromHandle(hwnd);
            return ((ValuePattern)node.GetCurrentPattern(ValuePattern.Pattern)).Current.Value;
        }).WaitAsync(TimeSpan.FromMilliseconds(800));
        checks.Add(Stopwatch.GetElapsedTime(start).TotalMilliseconds);
        // This RichEdit exposes a terminal paragraph mark through ValuePattern.
        // The independent Text and caret assertions above must still be exact.
        if(value!=sample[..checks.Count]&&value!=sample[..checks.Count]+"\r")throw new Exception($"Private UIA value mismatch at {checks.Count}, length {value.Length}, terminal CR {value.EndsWith((char)13)}.");
    }
    public void Finish(){
        if(rendered.Count!=sample.Length||checks.Count!=sample.Length||editor.Text!=sample)
            throw new Exception("Incomplete private edit.");
        using var reference=new RichTextBox{WordWrap=false,DetectUrls=false,Size=surface.Size,Text=sample};
        using var expected=new Bitmap(surface.Width,surface.Height);
        reference.DrawToBitmap(expected,new Rectangle(Point.Empty,surface.Size));
        if(new PasteEvidence(expected).Find(surface)!=PasteEvidence.Count.One)
            throw new Exception("Final private render did not match a separately populated editor.");
        var gaps=rendered.Zip(rendered.Skip(1),(x,y)=>Stopwatch.GetElapsedTime(x,y).TotalMilliseconds).ToArray();
        Console.WriteLine(JsonSerializer.Serialize(new{seed,rendered=rendered.Count,verified=checks.Count,exactPixels=true,
            renderGaps=gaps,delivery,checks,spaces=Enumerable.Range(0,sample.Length).Where(i=>sample[i]==' ')}));
    }
    internal static int Run(bool forms=false,bool flow=false){
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        using var loop=new ApplicationContext();
        using var trial=new PrivateTypingTrial();
        int code=1;
        async void Start(object? sender,EventArgs args){
            Application.Idle-=Start;
            try{code=forms?await FormTimingTrial.Run(trial):await TypingDevice.Run(trial,flow);}
            catch(Exception e){Console.Error.WriteLine(e);}
            finally{loop.ExitThread();}
        }
        Application.Idle+=Start;
        Application.Run(loop);
        return code;
    }
}
