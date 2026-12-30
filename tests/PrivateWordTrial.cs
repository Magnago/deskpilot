using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Automation;
using DeskPilot;
using Range=DeskPilot.Desktop.WordRange;
using Status=DeskPilot.Desktop.EntryStatus;

// No system input. Each target is an unparented control created by this
// process. Programmatic selection stands in for the physical shortcut.
internal static class PrivateWordTrial
{
    [DllImport("user32.dll")] static extern nint SendMessageW(nint hwnd,uint message,nint w,nint l);
    internal static void Rules(){
        bool Declines(Action action){
            try{action();return false;}catch(Reobserve){return true;}
        }
        Checks.Check(Desktop.Word("cafe\u0301")&&Desktop.Word("l\u2019ete")&&Desktop.Word("north-west")&&
            Desktop.Word("S-17")&&Desktop.Word("\U00010400")&&!Desktop.Word("a--b")&&!Desktop.Word("\u0301a")&&
            !Desktop.Word("a'")&&!Desktop.Word("a\u200db")&&!Desktop.Word("a b")&&!Desktop.Word("\ud800"),
            "complete letter clusters and internal connectors only");
        Checks.Check(Desktop.SingleWordEdit("Troque apenas a palavra Norte por Sul.")&&
            Desktop.SingleWordEdit("Replace only the word north.")&&
            !Desktop.SingleWordEdit("Replace only the prefix of this word.")&&
            !Desktop.SingleWordEdit("In Word replace only the address.")&&
            !Desktop.SingleWordEdit("Replace only a phrase."),"require an actual selection for a specified word");
        foreach(var test in new Range[]{
            new("x","y"," "),new(" ","ca","fe"),new(" ","cafe","\u0301"),new(" ","x","-ray"),
            new("x-","ray"," "),new(" ","12,","23"),new(" ","12",".23"),new("12,","23"," "),
            new(" ","value     ","end")
        })Checks.Check(Declines(()=>test.TrimCount()),"refuse partial token or ambiguous selection");
        var target=new Range("a ","one","\u00a0two");
        Checks.Check(target.CheckedLiteral("new ")=="new"&&(target with{Right=" two"}).CheckedLiteral("new ")=="new"&&
            Declines(()=>(target with{Right=", two"}).CheckedLiteral("new "))&&
            Declines(()=>(target with{Right=""}).CheckedLiteral("new ")),"keep existing spacing, reject an unproved extra space");
        Checks.Check(target.Progress(target,"one",1)==Status.Pending&&
            target.Progress(new("a o","",target.Right),"other",2)==Status.Pending&&
            target.Progress(new("a ot","",target.Right),"other",2)==Status.Present&&
            target.Progress(new("a ot","",target.Right,"\r"),"other",2)==Status.Mismatch&&
            target.Progress(new("A ot","",target.Right),"other",2)==Status.Mismatch&&
            target.Progress(new("a ot",""," two"),"other",2)==Status.Mismatch,
            "pending delivery is distinct from changed text, caret and paragraph convention");
    }
    internal static int Run(){
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        using var loop=new ApplicationContext();
        int result=1;
        async void Start(object? sender,EventArgs args){
            Application.Idle-=Start;
            try{
                foreach(bool rich in new[]{true,false}){
                    using TextBoxBase editor=rich?new RichTextBox{DetectUrls=false}:new TextBox();
                    editor.Size=new Size(860,120);
                    await Exercise(editor);
                }
                result=0;
            }catch(Exception e){Console.Error.WriteLine(e);}
            finally{loop.ExitThread();}
        }
        Application.Idle+=Start;
        Application.Run(loop);
        return result;
    }
    static async Task Exercise(TextBoxBase editor){
        editor.Multiline=true;
        var hwnd=editor.Handle;
        var kind=editor.GetType().Name;
        Console.WriteLine("Fixture "+kind);
        List<double> times=[];
        async Task<Range?> Read(){
            long now=Stopwatch.GetTimestamp();
            var result=await Task.Run(()=>Desktop.ReadWord(AutomationElement.FromHandle(hwnd)))
                .WaitAsync(TimeSpan.FromSeconds(2));
            times.Add(Stopwatch.GetElapsedTime(now).TotalMilliseconds);
            return result;
        }
        var probe=await Task.Run(()=>{
            var node=AutomationElement.FromHandle(hwnd);
            var v=((ValuePattern)node.GetCurrentPattern(ValuePattern.Pattern)).Current.Value;
            var text=Desktop.ReadWord(node);
            return new {kind,type=node.Current.ControlType.ProgrammaticName,emptyLength=v.Length,tail=text?.ValueTail.Length,line=text?.Line.Length};
        });
        Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(probe));
        foreach(var fault in new[]{"none","start","selection","extra","wrong","cleared","readonly","shorter","disabled","existing"}){
            editor.Enabled=true;editor.ReadOnly=false;editor.Text=fault=="existing"?"keep me":"";
            var guard=new Desktop.NativeInsertion(editor is RichTextBox);
            Task<Status?> Inspect(string? command,int n)=>Task.Run(()=>
                guard.Inspect(AutomationElement.FromHandle(hwnd),command,n)).WaitAsync(TimeSpan.FromSeconds(2));
            var initial=await Inspect(null,0);
            if(fault=="existing"){
                if(initial!=null||guard.Bound||editor.Text!="keep me")throw new Exception("Populated document changed");
            }else{
                if(initial!=Status.Empty||!guard.Bound)throw new Exception("Failed to bind empty field");
                const string line="a\u00e7\u00e3o nova";
                int count=line.Length-1;
                editor.Text=fault switch{
                    "extra"=>line,"wrong"=>"az"+line[2..count],"shorter"=>line[..(count-1)],
                    "cleared"=>"",_=>line[..count]
                };
                editor.Select(fault=="start"?0:fault=="selection"?1:editor.Text.Length,fault=="selection"?2:0);
                editor.ReadOnly=fault=="readonly";editor.Enabled=fault!="disabled";
                Status expected=fault switch{
                    "none"=>Status.Present,"shorter" or "cleared"=>Status.Pending,
                    "readonly" or "disabled"=>Status.Lost,_=>Status.Mismatch
                };
                var actual=await Inspect(line,count);
                if(actual!=expected)throw new Exception($"Unexpected insertion {kind} {fault} {actual}, expected {expected}");
                if(fault is "start" or "selection"&&Desktop.EntryProgress(line,count,editor.Text)!=Status.Present)
                    throw new Exception("Fault must retain the correct text");
            }
            Console.WriteLine($"INSERT {kind} {fault} passed");
        }
        editor.Clear();
        int shorts=0;
        Task Shorten(){
            if(editor.SelectionLength==0)throw new Exception("Unexpected empty selection");
            editor.Select(editor.SelectionStart,editor.SelectionLength-1);
            shorts++;
            return Task.CompletedTask;
        }
        int cases=0,letters=0;
        foreach(var (label,left,word,extra,right,next) in new[]{
            ("single","Go ","Aspen"," ","by noon","Cedar"),
            ("comma","Na cidade de ","Évora",", ","hoje","Porto"),
            ("repeated","norte sul ","norte"," ","sul","leste"),
            ("multiple","Envie para ","Recife","  ","agora","Belém"),
            ("nbsp","Ir para ","Lima","\u00a0","amanhã","Pará"),
            ("narrow","Mesa ","um","\u202f","reservada","dois"),
            ("quote","Diga “","olá","","” agora","adeus"),
            ("compound","Cor ","azul-claro","; ","fim","azul-marinho"),
            ("apostrophe","Le mot ","l’été"," ","ici","l’hiver"),
            ("decomposed","","cafe\u0301"," ","preto","cha\u0301"),
            ("right-edge","Destino: ","Málaga",".","","Lausanne"),
            ("long",new string('x',720)+" ","local"," ","fim","sala"),
            ("unchanged-prefix","Status ","a"," ","do dia","aprovado")
        }){
            editor.Text=left+word+extra+right;
            editor.Select(left.Length,word.Length+extra.Length);
            int before=shorts;
            var target=await Desktop.NarrowSelection(Read,Shorten,true);
            if(target==null||target.Left!=left||target.Selected!=word||target.Right!=extra+right||
               shorts-before!=extra.Length||target.Progress((await Read())!,null,0)!=Status.Present)
                throw new Exception("Wrong initial boundary in "+label);
            string literal=target.CheckedLiteral(label is "single" or "nbsp" or "multiple"?next+" ":next);
            if(literal!=next)throw new Exception("Changed replacement.");
            for(int i=0;i<literal.Length;i++){
                if(editor.Parent!=null||editor.InvokeRequired||editor.Handle!=hwnd)
                    throw new Exception("Fixture changed.");
                SendMessageW(hwnd,0x0102,next[i],1);
                var current=await Read();
                if(current==null||target.Progress(current,next,i+1)!=Status.Present||
                   editor.Text!=left+next[..(i+1)]+extra+right||
                   editor.SelectionLength!=0||editor.SelectionStart!=left.Length+i+1)
                    throw new Exception($"Wrong prefix, caret or neighboring text at {label}/{i+1}.");
                letters++;
            }
            cases++;
            Console.WriteLine($"PASS {kind} {label} verified {next.Length} units");
        }
        foreach(var (label,left,selected,right,value) in new[]{
            ("right decimal","R$ ","13,","90","7"),
            ("left decimal","$ 13.","90"," total","4"),
            ("fragment","octo","ber"," leaf","other"),
            ("no selection","only ","","word","new"),
            ("limit",new string('a',8189)+" ","ab","","new"),
            ("over limit",new string('a',8190)+" ","ab","","new"),
            ("space before punctuation","Text ","old",", next","new ")
        }){
            editor.Text=left+selected+right;
            editor.Select(left.Length,selected.Length);
            bool stopped=false;
            try{
                var range=await Desktop.NarrowSelection(Read,Shorten,true);
                range!.CheckedLiteral(value);
            }catch(Reobserve){stopped=true;}
            Checks.Check(stopped&&editor.Text==left+selected+right,"no edit for "+label);
        }
        string newline=editor is RichTextBox?"\n":"\r\n";
        string lead="First line"+newline+"Go ";
        string trailing=", then return."+newline+"Last line";
        editor.Text=lead+"Lima"+trailing;
        editor.Select(lead.Length,6);
        var paragraph=await Desktop.NarrowSelection(Read,Shorten,true);
        if(paragraph==null||paragraph.Selected!="Lima")throw new Exception("Cannot confirm middle line.");
        string replacement="Porto";
        for(int i=0;i<replacement.Length;i++){
            SendMessageW(hwnd,0x0102,replacement[i],1);
            if(paragraph.Progress((await Read())!,replacement,i+1)!=Status.Present||
                editor.Text!=lead+replacement[..(i+1)]+trailing)
                throw new Exception("Changed a neighboring line.");
        }
        Checks.Check(editor.Text==lead+"Porto"+trailing,"middle paragraph preserves both lines");
        cases++;letters+=replacement.Length;
        editor.Text="sul norte sul norte";
        editor.Select(4,5);
        var first=(await Read())!;
        editor.Select(14,5);
        Checks.Check(first.Progress((await Read())!,null,0)==Status.Mismatch,"reject same word selected elsewhere");
        editor.Select(4,5);
        SendMessageW(hwnd,0x0102,'l',1);
        editor.Select(1,0);
        Checks.Check(first.Progress((await Read())!,"leste",1)==Status.Mismatch,"reject moved caret despite intact text");
        editor.Select(4,1);
        Checks.Check(first.Progress((await Read())!,"leste",1)==Status.Mismatch,"reject newly selected prefix");
        editor.Text="sul norte agora";
        editor.Select(4,6);
        bool rejected=false;
        try{
            await Desktop.NarrowSelection(Read,()=>{
                editor.Select(3,7);
                return Task.CompletedTask;
            },true);
        }catch(Reobserve){rejected=true;}
        Checks.Check(rejected&&editor.Text=="sul norte agora","wrong selection direction stops before text");
        Console.WriteLine($"SUMMARY {kind} cases={cases} typed={letters} shorten={shorts} reads={times.Count} median={times.Order().ElementAt(times.Count/2):F2} max={times.Max():F2}");
    }
}
