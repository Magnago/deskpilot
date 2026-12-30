using DeskPilot;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Windows.Automation;

internal sealed partial class LayoutTypingTrial
{
    [UnsafeAccessor(UnsafeAccessorKind.Method,Name="Roll")]
    static extern Task Roll(Desktop motor,List<KeyCoordination.Contact> sequence,Action ready,Func<int,Task> confirm);

    // Keep new types out of the comparison method's signature for preview 31.
    [MethodImpl(MethodImplOptions.NoInlining)]
    static Func<int,Task> ReadPrefixes(nint hwnd,string text){
        var guard=new Desktop.NativeInsertion(true);
        return async n=>{
            var result=await Task.Run(()=>guard.Inspect(AutomationElement.FromHandle(hwnd),n==0?null:text,n));
            if(result!=(n==0?Desktop.EntryStatus.Empty:Desktop.EntryStatus.Present))
                throw new Exception($"RichEdit prefix {n} rejected ({result})");
        };
    }
    static async Task Line(string version,InputLanguage language,RichTextBox box,string text,
        int seed,bool robot){
        box.Clear();
        nint hwnd=box.Handle,layout=language.Handle;
        var rig=new LayoutTypingTrial(layout,false,box);
        using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var state=new SessionBehavior(seed);
        state.Begin("Copy this line",false);
        var hand=state.Hands;
        var motor=new Desktop(stop.Token,robot?Pace.Robot:Pace.Humanized,hand,rig);
        // Only the historical preview predating native readback can omit it.
        var check=version=="31"?null:ReadPrefixes(hwnd,text);
        using var timing=version=="37"?motor.MeasureEntry(InteractionTiming.Now):null;
        if(timing!=null)CheckTiming.Prepare(timing,text);
        var samples=new List<double>();
        int count=0,rolls=0;
        async Task Confirm(int n,bool held=false){
            if(n!=count++||box.Handle!=hwnd||box.Parent!=null)throw new Exception("Wrong target");
            rig.Confirm(text,n);
            if(check==null)return;
            long start=Stopwatch.GetTimestamp();
            await check(n).WaitAsync(TimeSpan.FromMilliseconds(held?85:800),stop.Token);
            long end=Stopwatch.GetTimestamp();
            timing?.Checked(start,end);
            samples.Add(Math.Round(Stopwatch.GetElapsedTime(start,end).TotalMilliseconds,3));
            rig.Confirm(text,n);
        }
        if(!robot)hand.TypeStart();
        using var timer=motor.TypingTimer(text,true);
        KeyStroke? At(int i)=>KeyLayout.Find(text[i],layout,false);
        for(int i=0;i<text.Length;){
            await Confirm(i);
            if(robot){Unit(motor,text[i++]);continue;}
            var a=At(i);
            var b=a!=null&&i+1<text.Length&&char.IsAsciiLetterLower(text[i])&&char.IsAsciiLetterLower(text[i+1])
                ?At(i+1):null;
            int gap=hand.CharacterGap(text,i+1,false,a,b,true);
            int hold=CheckTiming.Hold(hand,gap,a,b),wait=gap-hold,sent=1;
            int planned=a is {Held.Length:0,Extended:false}?gap:0;
            if(a==null)await Packet(motor,text[i],hold);
            else if(b!=null&&KeyCoordination.Plan(hand,text,i,a,b,gap,hold,At,true) is {} seq){
                await Roll(motor,seq,()=>{},n=>Confirm(i+n,true));
                rolls+=seq.Count-1;
                sent=seq.Count;
                planned=seq[^1].Gap;
                wait=planned-seq[^1].Hold;
            }else (sent,wait)=await Mapped(motor,text,i,a,gap,hold,rig,layout,false,n=>Confirm(i+n,true));
            i+=sent;
            await Task.Delay(CheckTiming.Wait(timing,planned,hand.ReleaseDelay(wait,i==text.Length,true)),stop.Token);
        }
        await Confirm(text.Length);
        timing?.Complete();
        timing?.Finish(InteractionTiming.Now);
        if(rig.held.Count!=0||rig.up!=text.Length||rig.aborts!=0||count!=text.Length+1||robot&&timer!=null)
            throw new Exception("Incomplete delivery");
        using var reference=new RichTextBox{Text=text,Size=box.Size,WordWrap=false,DetectUrls=false};
        using var actual=new Bitmap(box.Width,box.Height);
        using var expected=new Bitmap(box.Width,box.Height);
        reference.DrawToBitmap(expected,new Rectangle(Point.Empty,reference.Size));
        box.DrawToBitmap(actual,new Rectangle(Point.Empty,box.Size));
        if(new PasteEvidence(expected).Find(actual)!=PasteEvidence.Count.One)throw new Exception("Render mismatch");
        var gaps=rig.stamps.Zip(rig.stamps.Skip(1),(x,y)=>Math.Round(Stopwatch.GetElapsedTime(x,y).TotalMilliseconds,2));
        Console.WriteLine(JsonSerializer.Serialize(new{version,seed,budgetAvailable=CheckTiming.Available,timing=motor.Metrics.Report(),layout=language.LayoutName,robot,count,
            rig.shifts,rig.unicode,rig.up,rolls,gaps,samples,pixels=true,held=rig.held.Count}));
    }
    static async Task Lines(string edition,InputLanguage br,InputLanguage us,RichTextBox box){
        // Each half uses distinct sentences and seeds. The second half
        // is held out of the development trial and reverses layout order.
        bool fresh=edition.EndsWith('b');
        foreach(var lang in fresh?new[]{us,br}:new[]{br,us})
        foreach(var (seed,text) in fresh?new[]{(398712,"Uma peça de aço, dois parafusos."),(401981,"Check the sketch by the entrance!")}:
            new[]{(814302,"O robô vê a luz e lê o cartão."),(916237,"Turn the key, then open the box.")})
        foreach(bool robot in new[]{false,true})await Line(edition[..2],lang,box,text,seed,robot);
    }
}
