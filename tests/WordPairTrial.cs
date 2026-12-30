using DeskPilot;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows.Automation;
using Range=DeskPilot.Desktop.WordRange;
using Pair=DeskPilot.Desktop.WordPair;

// Only private unparented controls. UIA reads actual identities, ranges and
// values. The current window, focus, pointer and cancellation are modelled.
internal static class WordPairTrial
{
    [DllImport("user32.dll")]static extern nint SendMessageW(nint h,uint message,nint w,nint l);
    const string Left="café, um ",Word="café",Right="  ao sol";
    static readonly WindowContext Owner=new(17,1,2,3,null);
    static readonly Point At=new(24,12);
    static readonly WordRequest Goal=WordRequest.Parse("Substitua a segunda ocorrência de café por chá.")!;
    static readonly VisualAction[] Plan=[new("doubleClick",X:24,Y:12),new("type","chá")];

    internal static void Rules(){
        var f=new Desktop.Field(true,false,false,false,12,new(3,5,400,30),"original",false);
        var before=new Range("café, um café  ao sol","","");
        var after=new Range(Left,Word,Right);
        Pair New()=>Pair.Plan(Goal,Owner,Plan,false)!;
        void Denied(Action operation){
            bool denied=false;
            try{operation();}catch(Handoff){denied=true;}
            Checks.Check(denied,"paired word cannot reuse changed evidence");
        }
        Checks.Check(Plan[0].Boundary&&Pair.Plan(Goal,Owner,Plan,true)==null&&
            Pair.Plan(null,Owner,Plan,false)==null&&Pair.Plan(Goal,null,Plan,false)==null,
            "pair is limited to unrestricted exact word tasks with an owner");
        foreach(var a in new VisualAction[][]{[Plan[0]],[Plan[1]],[new("click",X:24,Y:12),Plan[1]],
            [Plan[0],new("type","chá ")],[Plan[0],new("type","Chá")],[..Plan,new("key","enter")],
            [Plan[0],new("key","ctrl+v")]} )
            Checks.Check(Pair.Plan(Goal,Owner,a,false)==null,"only a single exact double click and literal can pair");
        foreach(var wrong in new[]{f with{Sensitive=true},f with{Address=true},f with{RuntimeId=""},f with{Link=true}}){
            var blocked=New();blocked.Bind(Owner,1,wrong,At,before);
            Checks.Check(blocked.Attempted&&!blocked.Bound&&!blocked.Selected,"no paired entry in a restricted field");
        }
        var pair=New();
        pair.Bind(Owner,1,f,At,before);
        Denied(()=>pair.Seal(Owner,1,f,At,after with{ValueTail="\r"}));
        Denied(()=>pair.Seal(Owner,1,f with{Identity=11},At,after));
        Denied(()=>pair.Seal(Owner,1,f with{Area=new(1,2,100,100)},At,after));
        Denied(()=>pair.Seal(Owner,1,f with{RuntimeId="other"},At,after));
        pair.Seal(Owner,1,f,At,after);
        Denied(()=>pair.Consume(Owner,1,f,At,"Chá",after));
        Denied(()=>pair.Consume(Owner,1,f,At,"chá",before));
        pair.Consume(Owner,1,f,At,"chá",after);
        Denied(()=>pair.Consume(Owner,1,f,At,"chá",after));
        Checks.Check(!pair.Selected&&!pair.Bound&&pair.Consumed,"paired word is single use");
        pair.ConfirmFirst(Owner,1,f,At,Desktop.EntryStatus.Present);
        Denied(()=>pair.ConfirmFirst(Owner,1,f,At,Desktop.EntryStatus.Present));
        var unbound=New();unbound.Bind(Owner,0,f,At,null);
        Checks.Check(!unbound.Bound&&unbound.Attempted,"unfocused first press requires a new planner view");
    }

    static TextBoxBase Editor(bool rich){
        TextBoxBase editor=rich?new RichTextBox{DetectUrls=false}:new TextBox();
        editor.Multiline=true;editor.Size=new Size(780,110);
        editor.Text=Left+Word+Right;
        _=editor.Handle;
        editor.Select(editor.TextLength,0);
        return editor;
    }
    static async Task<(Desktop.Field field,Range range)> Read(TextBoxBase f){
        if(f.Parent!=null||f.InvokeRequired||f.IsDisposed)throw new Exception("Invalid fixture");
        var hwnd=f.Handle;
        var result=await Task.Run(()=>{
            var node=AutomationElement.FromHandle(hwnd);
            var id=string.Join(".",node.GetRuntimeId());
            var field=new Desktop.Field(true,false,true,false,1,new(0,0,780,110),id,false);
            return (field,Desktop.ReadWord(node)??throw new Exception("Cannot read fixture"));
        }).WaitAsync(TimeSpan.FromSeconds(2));
        if(f.Handle!=hwnd)throw new Exception("Unexpected handle change");
        return result;
    }

    static async Task Exercise(bool rich,string phase,string fault){
        using var original=Editor(rich);
        using var alternate=Editor(rich);
        using var cancel=new CancellationTokenSource();
        var current=original;
        var pair=Pair.Plan(Goal,Owner,Plan,false)!;
        var before=await Read(original);
        var owner=Owner;
        nint focus=1;
        var point=At;
        pair.Bind(Owner,focus,before.field,At,before.range);
        int length=Word.Length+(fault=="trailing"?2:0);
        original.Select(Left.Length,length);
        alternate.Select(Left.Length,length);
        void Fault(){
            switch(fault){
                case "none":case "trailing":break;
                case "field":current=alternate;break;
                case "focus":focus=2;break;
                case "owner":owner=owner with{Window=18};break;
                case "title":owner=owner with{TitleStamp=4};break;
                case "point":point=new(22,14);break;
                case "prefix":current.Text="café, um ".ToUpperInvariant()+Word+Right;current.Select(Left.Length,length);break;
                case "neighbor":current.Text=Left+Word+"  ao sul";current.Select(Left.Length,length);break;
                case "first":current.Select(0,Word.Length);break;
                case "caret":current.Select(Left.Length,0);break;
                case "partial":current.Select(Left.Length+1,length-1);break;
                case "cancel":cancel.Cancel();break;
                default:throw new Exception();
            }
        }
        string stage="begin";
        int sent=0;
        var expected=original.Text;
        var other=alternate.Text;
        void Change(string step){
            stage=step;
            if(phase==step){Fault();expected=original.Text;}
            cancel.Token.ThrowIfCancellationRequested();
        }
        async Task<Range?> Selection(){
            var (field,range)=await Read(current);
            cancel.Token.ThrowIfCancellationRequested();
            if(!pair.Consumed)pair.Consume(owner,focus,field,point,Goal.Replacement,range);
            return range;
        }
        Task Trim(){
            current.Select(current.SelectionStart,current.SelectionLength-1);
            return Task.CompletedTask;
        }
        string stopped="none";
        try{
            Change("landed");
            var post=await Read(current);
            pair.Seal(owner,focus,post.field,point,post.range);
            Change("settled");
            var word=await Desktop.NarrowSelection(Selection,Trim,true,Goal)??throw new Exception("No word");
            var value=word.CheckedLiteral(Goal.Replacement);
            Change("first-key");
            var last=await Read(current);
            pair.ConfirmFirst(owner,focus,last.field,point,word.Progress(last.range,null,0));
            if(!pair.Consumed)throw new Exception("Selection was not consumed");
            for(int i=0;i<value.Length;i++){
                SendMessageW(current.Handle,0x0102,value[i],1);sent++;
                var check=await Read(current);
                if(word.Progress(check.range,value,i+1)!=Desktop.EntryStatus.Present)
                    throw new Exception("Unexpected progress");
            }
            var proof=new Desktop.WordProof(Owner,1,before.field.RuntimeId,word,value);
            if(!proof.Matches((await Read(current)).range))throw new Exception("Incorrect final state");
        }catch(Handoff){stopped="handoff";}
        catch(Reobserve){stopped="reobserve";}
        catch(OperationCanceledException){stopped="cancel";}
        bool wanted=fault is "none" or "trailing";
        bool ok=sent==(wanted?Goal.Replacement.Length:0)&&other==alternate.Text&&
            original.Text==(wanted?Left+Goal.Replacement+Right:expected);
        Console.WriteLine(JsonSerializer.Serialize(new{rich,phase,fault,stage,sent,stopped,ok}));
        if(!ok)throw new Exception("Incorrect dispatch or changed neighbor");
    }
    internal static int Run(){
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        using var app=new ApplicationContext();
        int code=1;
        async void Start(object? sender,EventArgs args){
            Application.Idle-=Start;
            try{
                foreach(bool rich in new[]{false,true})
                foreach(string phase in new[]{"landed","settled","first-key"})
                foreach(string fault in "none trailing field focus owner title point prefix neighbor first caret partial cancel".Split(' '))
                    await Exercise(rich,phase,fault);
                code=0;
            }catch(Exception ex){Console.Error.WriteLine(ex);}
            finally{app.ExitThread();}
        }
        Application.Idle+=Start;
        Application.Run(app);
        return code;
    }
}
