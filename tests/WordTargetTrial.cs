using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows.Automation;
using DeskPilot;
using Range=DeskPilot.Desktop.WordRange;

// Synthetic text and owned, unparented Windows controls. No keyboard,
// clipboard, screen capture, active window, saved documents or live input.
internal static class WordTargetTrial
{
    [DllImport("user32.dll")]static extern nint SendMessageW(nint h,uint message,nint w,nint l);
    const string Second="Replace only the second occurrence of 'north' with 'east'.";
    const string One="Replace only the word north with east.";
    static readonly bool supported=typeof(Desktop).Assembly.GetType("DeskPilot.WordRequest")!=null;

    [MethodImpl(MethodImplOptions.NoInlining)]
    static async Task<Range?> Current(string goal,string typed,Func<Task<Range?>> read,Func<Task> shorten){
        var rule=WordRequest.Parse(goal)??throw new Exception("Missing scope "+goal);
        if(!rule.Allows([new("type",typed)],false))throw new Reobserve("Invalid literal");
        return await Desktop.NarrowSelection(read,shorten,true,rule);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    static async Task<int> Inspect(Range prior,string value,TextBoxBase editor,Func<Task<Range?>> read){
        var check=new Desktop.WordProof(new(41,1,1,1,null),1,"owned",prior,value);
        int n=0;
        string stored=editor.Text;
        int caret=editor.SelectionStart;
        async Task Expect(bool expected){
            if(check.Matches(await read())!=expected)throw new Exception("Incorrect post-edit proof");
            n++;
        }
        await Expect(true);
        editor.Select(caret-1,0);await Expect(false);
        editor.Select(caret-1,1);await Expect(false);
        editor.Text=stored+"!";editor.Select(caret,0);await Expect(false);
        editor.Text="!"+stored[1..];editor.Select(caret,0);await Expect(false);
        editor.Text=stored;editor.Select(caret,0);await Expect(true);
        return n;
    }
    internal static int Run(bool boundaries=false){
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        using var loop=new ApplicationContext();
        int status=2;
        async void Start(object? sender,EventArgs e){
            Application.Idle-=Start;
            try{
                int failures=0;
                foreach(bool rich in new[]{true,false}){
                    using TextBoxBase editor=rich?new RichTextBox{DetectUrls=false}:new TextBox();
                    editor.Multiline=true;
                    editor.Size=new Size(820,160);
                    failures+=await Exercise(editor,boundaries);
                }
                status=failures==0?0:1;
            }catch(Exception ex){Console.Error.WriteLine(ex);}
            finally{loop.ExitThread();}
        }
        Application.Idle+=Start;
        Application.Run(loop);
        return status;
    }
    static async Task<int> Exercise(TextBoxBase editor,bool boundaries){
        int failed=0;
        var hwnd=editor.Handle;
        async Task<Range?> Read(){
            if(editor.Parent!=null||editor.Handle!=hwnd||editor.InvokeRequired)throw new Exception("Fixture changed");
            return await Task.Run(()=>Desktop.ReadWord(AutomationElement.FromHandle(hwnd))).WaitAsync(TimeSpan.FromSeconds(2));
        }
        var cases=new (string,string,string,string,string,string,string,bool)[]{
            ("unique",One,"Go ","north",", ","now","east",true),
            ("wrong-word",One,"Go north then ","south"," ","again","east",false),
            ("ambiguous",One,"Go north then ","north"," ","again","east",false),
            ("case",One,"Go ","North"," ","again","east",false),
            ("second",Second,"Go north then ","north"," ","then north","east ",true),
            ("first-instead",Second,"Go ","north"," ","then north","east",false),
            ("third-instead",Second,"north north ","north"," ","now","east",false),
            ("missing",Second,"Go ","north"," ","again","east",false),
            ("parts",Second,"foo-north northern north_1 north, ","north"," ","now","east",true),
            ("fragment",One,"far-","north"," ","now","east",false),
            ("space",One,"Go ","north","\u00a0","again","east ",true),
            ("wrong-literal",One,"Go ","north"," ","again","Eastern",false),
            ("wrong-case",One,"Go ","north"," ","again","East",false),
            ("trailing",One,"Go ","north","","!","east ",false),
            ("decimal","Replace only the word 35 with 42.","Total 5.","35"," ","units","42",false),
            ("third","Replace the third occurrence of “Lima” with “Porto”.","Lima Lima ","Lima"," ","Lima","Porto",true),
            ("last","Please replace the last occurrence of blue with green.","blue blue ","blue","","!","green",true),
            ("last-wrong","Replace the last occurrence of blue with green.","blue ","blue"," ","blue","green",false),
            ("pt","Troque apenas a palavra Norte por Sul.","Destino ","Norte"," ","hoje","Sul",true),
            ("pt-rank","Substitua a segunda ocorrência de 'Porto' por 'Belém'.","Porto, depois ","Porto"," ","hoje","Belém",true),
            ("pt-wrong","Troque somente a última ocorrência da palavra Sul por Norte.","Ir ao ","Sul"," ","ou Sul","Norte",false),
            ("unicode","Substitua somente a palavra café por chá.","Quero ","cafe\u0301"," ","agora","chá",true),
            ("apostrophe","Replace the word “l’été” with “l’hiver”.","C’est ","l’été"," ","ici","l’hiver",true),
            ("distant",Second,"north "+new string('x',7800)+" ","north"," ","rest","east",true),
            ("distant-wrong",One,"north "+new string('x',7800)+" ","north"," ","rest","east",false)
        };
        if(boundaries){
            const string Number="Replace the word 500 with 620.";
            cases=[
                ("soft-left",One,"far\u00ad","north"," ","road","east",false),
                ("soft-right",One,"go ","north","","\u00adwest","east",false),
                ("word-joiner",One,"go ","north","","\u2060west","east",false),
                ("zero-width-nonjoiner",One,"far\u200c","north","","!","east",false),
                ("zero-width-joiner",One,"far\u200d","north"," ","now","east",false),
                ("connector",One,"far\u203f","north"," ","today","east",false),
                ("soft-ordinal",Second,"far\u00adnorth north ","north"," ","now","east",true),
                ("soft-wrong",Second,"far\u00adnorth ","north"," ","north","east",false),
                ("soft-unique",One,"far\u00adnorth then ","north","","!","east",true),
                ("nbsp",Number,"total 12\u00a0","500"," ","items","620",false),
                ("nnbsp",Number,"total 12\u202f","500"," ","items","620",false),
                ("thin",Number,"total 12\u2009","500"," ","items","620",false),
                ("figure",Number,"cost 12\u2007","500"," ","units","620",false),
                ("right-group",Number,"total ","500","\u202f","000 units","620",false),
                ("arabic",Number,"total 12\u066c","500","","!","620",false),
                ("numeric-index",Number,"12\u202f500, lot ","500","","!","620",true),
                ("ordinary-space",Number,"lot 12 ","500","","!","620",true),
                ("unit",Number,"total ","500","\u00a0","kg","620",true),
                ("real-number",Number,"total ","500",", ","next","620",true),
                ("parentheses",One,"route (","north","), ","next","east",true),
                ("brackets",One,"route [","north","] ","now","east",true),
                ("paired-quotes",One,"go “","north",",” ","today","east",true),
                ("portuguese","Troque a palavra azul por verde.","Cor «","azul","». ","Fim","verde",true),
                ("mismatch",One,"go [","north",") ","now","east",false),
                ("no-opening",One,"go ","north","” ","now","east",false),
                ("extra-space",One,"go (","north",")    ","now","east",false),
                ("wrong-rank-delimiter",Second,"go (","north",") ","north","east",false),
                ("true-rank-delimiter",Second,"north (","north",") ","now","east",true)
            ];
        }
        foreach(var (name,goal,left,token,extra,right,value,wanted) in cases){
            string initial=left+token+extra+right;
            editor.Text=initial;
            editor.Select(left.Length,token.Length+extra.Length);
            int shrinks=0;
            Task Shorten(){
                if(editor.SelectionLength<1)throw new Exception();
                editor.Select(editor.SelectionStart,editor.SelectionLength-1);
                shrinks++;
                return Task.CompletedTask;
            }
            bool allowed=false;
            int inspected=0;
            var timer=Stopwatch.StartNew();
            Range? result=null;
            string literal="";
            try{
                result=supported?await Current(goal,value,Read,Shorten):await Desktop.NarrowSelection(Read,Shorten,true);
                literal=result!.CheckedLiteral(value);
                allowed=true;
            }catch(Reobserve){}
            double ms=timer.Elapsed.TotalMilliseconds;
            if(editor.Text!=initial)throw new Exception("Unexpected entry before validation");
            if(allowed&&wanted){
                for(int j=0;j<literal.Length;j++){
                    SendMessageW(hwnd,0x0102,literal[j],1);
                    var view=await Read();
                    if(view==null||result!.Progress(view,literal,j+1)!=Desktop.EntryStatus.Present||
                        editor.Text!=left+literal[..(j+1)]+extra+right)
                        throw new Exception("Surrounding content changed "+name);
                }
                if(supported)inspected=await Inspect(result!,literal,editor,Read);
            }
            bool ok=allowed==wanted&&(!supported||wanted||shrinks==0);
            if(!ok)failed++;
            Console.WriteLine(JsonSerializer.Serialize(new{kind=editor.GetType().Name,name,supported,wanted,allowed,
                shrinks,inspected,ms,ok}));
        }
        return failed;
    }

    internal static void Rules(){
        foreach(var connector in new[]{"\u00ad","\u200c","\u200d","\u2060","\u203f","\u2040","\uff3f"}){
            var req=WordRequest.Parse(One)!;
            Checks.Check(!req.MatchesSelection(new("far"+connector,"north","."))&&
                !req.MatchesSelection(new("","north",connector+"west"))&&
                req.MatchesSelection(new("far"+connector+"north then ","north","!")),
                "ignore fragments joined across an invisible or connector character");
        }
        foreach(var separator in new[]{",",".","\u00a0","\u202f","\u2007","\u2009","\u066b","\u066c","\uff0c","\uff0e"}){
            const string astral="\U0001D7DB";
            var req=WordRequest.Parse("Replace the word 500 with 20.")!;
            Checks.Check(!req.MatchesSelection(new(astral+separator,"500","!"))&&
                !req.MatchesSelection(new("","500",separator+astral))&&
                !Range.Whole("3"+separator,astral,"")&&!Range.Whole("",astral,separator+"3")&&
                req.MatchesSelection(new("3"+separator+"500 then ","500","!")),
                "count only whole numbers across decimal and grouping separators");
        }
        var delimiters=new Range("See (","north), ","next");
        Checks.Check(delimiters.TrimCount()==-1&&delimiters.TrimCount(true)==3&&
            (delimiters with{Left="See ["}).TrimCount(true)==-1,"paired punctuation needs literal scope and matching opener");
        var drifting=delimiters;
        int adjustments=0;
        bool stopped=false;
        try{
            Desktop.NarrowSelection(()=>Task.FromResult<Range?>(drifting),()=>{
                adjustments++;
                drifting=drifting.Narrowed with{Right=" altered"};
                return Task.CompletedTask;
            },true,WordRequest.Parse(One)).GetAwaiter().GetResult();
        }catch(Reobserve){stopped=true;}
        Checks.Check(stopped&&adjustments==1,"stop narrowing immediately on text or direction change");
        Checks.Check(Range.Whole("12 ","500"," kg")&&Range.Whole("","500","\u00a0kg")&&
            !Range.Whole("a\udc00","north","")&&!Range.Whole("","north","\ud800."),
            "separate units and regular spaces remain distinct while unreadable boundaries fail closed");
        var field=new Desktop.Field(true,false,false,false,12,new(3,5,400,30),"owner",false);
        var cursor=new Range("left","","right");
        Checks.Check(Desktop.WordDrag(field,field,cursor)&&!Desktop.WordDrag(field,field,cursor with{Selected="old"})&&
            !Desktop.WordDrag(field,field with{RuntimeId="other"},cursor)&&!Desktop.WordDrag(field,null,cursor)&&
            !Desktop.WordDrag(field,field,null),"word drag requires one editor with collapsed selection");
        Checks.Check(!Desktop.WordField(field with{Sensitive=true})&&!Desktop.WordField(field with{Link=true})&&
            !Desktop.WordField(field with{Address=true})&&!Desktop.WordField(field with{RuntimeId="window:32"}),
            "word operations require a verified non-sensitive text target");
        var target=new Desktop.WordTarget();
        target.Require(field);
        target.Require(field with{Area=new(8,10,400,30)});
        bool changed=false;
        try{target.Require(field with{RuntimeId="duplicate"});}catch(Handoff){changed=true;}
        Checks.Check(changed,"word selection cannot migrate to a different editor");
        var request=WordRequest.Parse(Second)!;
        var owner=new WindowContext(1,17,2,1,null);
        var frame=new Frame(1,17,new(0,0,800,600),new(800,600),[1,2]);
        var initialWord=new Range("Private north; ","north"," end.");
        var after=new Range("Private north; east",""," end.");
        var proof=new Desktop.WordProof(owner,9,"field",initialWord,"east",request);
        Checks.Check(proof.Matches(after)&&proof.Review(Second,owner,frame,[frame.Jpeg],false)==
            "Replaced the second occurrence of “north” with “east”.","receipt uses instruction only and preserves rank");
        Checks.Check(proof.Review(One,owner,frame,[frame.Jpeg],false)==null&&
            proof.Review(Second,owner,frame,[frame.Jpeg],true)==null&&
            proof.Review(Second,owner,frame,[],false)==null&&
            proof.Review(Second,owner,frame,[frame.Jpeg,frame.Jpeg],false)==null&&
            proof.Review(Second,owner,frame,[[1,2]],false)==null,"require full current observation and same request");
        Checks.Check(proof.Review(Second,owner with{TitleStamp=4},frame,[frame.Jpeg],false)==null&&
            proof.Review(Second,owner,frame with{Pid=15},[frame.Jpeg],false)==null&&
            proof.Review(Second,owner,frame with{Handle=2},[frame.Jpeg],false)==null&&
            proof.Review(Second,owner,frame with{Host=frame.Bounds},[frame.Jpeg],false)==null,"reject changed editor and partial views");
        foreach(var invalid in new[]{
            new Desktop.WordProof(owner,9,"field",initialWord,"east"),
            new Desktop.WordProof(owner,9,"field",initialWord,"west",request),
            new Desktop.WordProof(owner,0,"field",initialWord,"east",request),
            new Desktop.WordProof(owner,9,"",initialWord,"east",request),
            new Desktop.WordProof(owner,9,"field",new("","north"," north"),"east",request),
            new Desktop.WordProof(owner,9,"field",initialWord with{Selected="north "},"east",request)})
            Checks.Check(invalid.Review(Second,owner,frame,[frame.Jpeg],false)==null,"no receipt without matching original range and replacement");
        foreach(var altered in new[]{after with{Right=" end!"},after with{Left="private north; east"},
            after with{Left="Private north; eas",Right="t end."},after with{ValueTail="\r\n"},after with{Selected="X"}})
            Checks.Check(!proof.Matches(altered),"reject text, selection, caret or tail drift at review");
        const string lastPt="Por favor, substitua a última ocorrência de café por chá.";
        var pt=WordRequest.Parse(lastPt)!;
        var local=new Desktop.WordProof(owner,1,"field",new("café ou ","cafe\u0301","?"),"chá",pt);
        Checks.Check(local.Review(lastPt,owner,frame,[frame.Jpeg],false)=="Substituí a última ocorrência de “café” por “chá”.",
            "Portuguese confirmation preserves user spelling for canonical source");
        Checks.Check(request.Mismatch(new("north-","north"," north north"))!.Contains("later")&&
            request.Mismatch(new("north north ","north",""))!.Contains("earlier")&&
            request.MatchesSelection(new("north north-west ","north",""))&&
            WordRequest.Parse(One)!.Mismatch(new("north ","north",""))!.Contains("Multiple"),
            "reject compound fragments and distinguish direction from ambiguity");
        Checks.Check(request.Source=="north"&&request.Replacement=="east"&&request.Occurrence==2,
            "bind source, literal and ordinal for one substitution");
        foreach(string goal in new[]{"Replace one line with another.","Replace the word blue with red and save.",
            "Do not replace the word blue with red.","Replace the prefix blue with red.",
            "Replace the word 'blue with red.","Replace the word blue with red.\nSubmit","Replace the word blue with blue.",
            "Troque a frase de hoje por outra.","Replace the word North with New York."})
            Checks.Check(WordRequest.Parse(goal)==null,"multi-step, partial or unrelated edit outside single-word contract");
        foreach(var action in new VisualAction[]{new("key","ctrl+x"),new("key","delete"),new("key","ctrl+v"),
            new("key","ctrl+z"),new("key","backspace"),new("key","enter"),new("key","ctrl+a"),new("paste"),
            new("type","East"),new("type","east!"),new("type","east  ")}){
            Checks.Check(!request.Allows([action],false),"no substitute shortcut or altered word");
        }
        Checks.Check(request.Allows([new("key","ctrl+shift+right"),new("type","east")],false)&&
            !request.Allows([new("type","east"),new("click")],false)&&!request.Allows([new("type","east")],true)&&
            request.Allows([new("see")],true),"replacement ends batch and is read-only after delivery");
    }
}
