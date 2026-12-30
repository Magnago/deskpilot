using DeskPilot;
using System.Text.Json;
using static Checks;

internal static class EntryScopeStudy
{
    const string Plain="Copy exactly 'green lamp' without quotes into the already focused empty practice field. Just type, no click, no submit. After checking the result answer only OK.";
    static readonly (string Goal,string Text,bool Eligible,bool Bind)[] Cases=[
        (Plain,"green lamp",true,true),
        ("Prepare the query 'blue sky' in the focused field. No submit. Check the text and reply ready.","blue sky",true,true),
        ("Prepare a consulta 'azul claro' no campo em foco. Sem enviar nem navegar. Confira o texto e responda apenas feito.","azul claro",true,true),
        ("Prepare the title 'blue sky' here. Do not send. Say OK.","sky",true,false),
        ("Type 'open house' in the field. Verify the entry and answer only typed.","open house",true,true),
        ("Prepare the message 'hi all' in the field. Reply OK.","hi all",false,false),
        ("Prepare the query 'blue sky'. No submit. Reply ready.","blue sky",false,false),
        ("Prepare the query 'blue sky' in the focused field. No submit.","blue sky",false,false),
        ("Search for 'blue sky' in the box. No submit. Say OK.","blue sky",false,false),
        ("Prepare the subject 'hi all' in the field. No submit. Check the text and send it.","hi all",false,false),
        ("Prepare a busca 'luz azul' no campo. Sem enviar. Confira o texto e diga o preço.","luz azul",false,false),
        ("Prepare a consulta 'luz azul' no campo. Não envie. Diga OK. Depois procure resultados.","luz azul",false,false),
        ("Type 'green lamp'. Verify the entry and answer only OK if the file exists.","green lamp",false,false),
        ("Type 'green lamp'. No submit or click the next button. Say OK.","green lamp",false,false),
        ("Type 'green lamp'. Answer OK. Reply done.","green lamp",false,false),
        ("Type 'green lamp'. Answer OK or cancel.","green lamp",false,false),
        ("Type “green lamp” here.","green lamp",true,true),
        ("Por favor digite «Luz verde» no campo em foco. Não envie. Responda apenas pronto.","Luz verde",true,true),
        ("Copie a frase ‘ação  42’ sem aspas no campo vazio.","ação  42",true,true),
        ("Enter \"abc\"","abc",true,true),
        ("Transcreva exatamente o texto: 'lua clara'.","lua clara",true,true),
        (Plain,"green",true,false),
        (Plain,"lamp",true,false),
        (Plain,"Green lamp",true,false),
        (Plain,"green  lamp",true,false),
        (Plain,"practice field",true,false),
        ("Type 'green lamp' here and save the file.","green lamp",false,false),
        ("Copy 'green lamp' here. Then tell me the code below.","green lamp",false,false),
        ("Digite 'luz verde' no campo. Informe o código exibido.","luz verde",false,false),
        ("Type 'green lamp', then press Tab and type 'desk'.","green lamp",false,false),
        ("Copie 'luz verde'. Depois copie 'mesa' no campo seguinte.","luz verde",false,false),
        ("Type 'green lamp'. No click. Answer OK. Then close.","green lamp",false,false),
        ("Copy the words green lamp here","green lamp",false,false),
        ("Do not type 'green lamp'.","green lamp",false,false),
        ("Replace 'green lamp' with 'table lamp'","green lamp",false,false),
        ("Copy 'green lamp’","green lamp",false,false),
        ("Copy 'green\nlamp'","green lamp",false,false),
        ("Copy 'green lamp '","green lamp",false,false),
        ("Copy 'green lamp' into the second field","green lamp",false,false),
        ("Copy 'green lamp' into the field, in the box","green lamp",false,false),
        ("Copy 'green lamp'. Answer with the current time.","green lamp",false,false),
        ("Copy 'green lamp' no submit unless asked","green lamp",false,false)
    ];
    static readonly WindowContext Owner=new(1,2,3,4,null);
    static EntryReview? Binding(string goal,string text){
        Desktop.Field editor=new(true,false,false,false,5,new(15,12,200,50),"field",false,PlainEdit:true);
        return EntryReview.Create(goal,[new("type",text)],"OK",new EntryProof(Owner,editor,3,null),Owner,
            new Frame(1,2,new(0,0,640,320),new(640,320),[1,2]),false);
    }
    // Use only interfaces shared with preview 35 for the paired binary comparison.
    internal static int Run(){
        foreach(var (goal,text,expectedScope,expectedBind) in Cases)
            Console.WriteLine(JsonSerializer.Serialize(new{goal,text,expectedScope,expectedBind,
                eligible=EntryReview.Eligible(goal,1,0,false),bound=Binding(goal,text)!=null}));
        return 0;
    }
    internal static void Rules(){
        Check(InputRules.Scope("Digite 'luz verde' no campo vazio em foco. Sem clicar, sem enviar.",true)==(true,false),
            "observation constraint overrides a literal request");
        int n=0;
        foreach(var (goal,text,eligible,bind) in Cases){
            Check(EntryReview.Eligible(goal,1,0,false)==eligible&&(Binding(goal,text)!=null)==bind,
                $"scope {++n} complete line and whole request");
        }
        Check(EntryScope.Parse(Plain)?.Reply=="OK"&&EntryScope.Parse("Digite 'luz verde'. Responda apenas Pronto.")?.Reply=="Pronto"&&
            EntryScope.Parse("Type 'reply OK' here.")?.Reply==null,"receipt comes from the directive and keeps case");
        var scope=EntryScope.Parse(Plain)!;
        VisualAction typed=new("type","green lamp");
        Check(scope.FocusedOnly&&scope.Allows([typed],false,false)&&!scope.Allows([typed],true,false)&&
            !scope.Allows([new("type","lamp")],false,false)&&scope.Allows([new("see")],true,false)&&
            scope.Allows([new("verified")],true,false),"closed receipt accepts only one exact transcription and review");
        Check(new[]{"click","paste","key","scroll"}.All(op=>!scope.Allows([new(op)],false,false)&&
            !scope.Allows([typed,new(op)],false,false)&&!scope.Allows([new(op)],false,true)),
            "no submit, shortcut, pointer or paste in focused-only request, even during recovery");
        Check(EntryScope.Parse("Type 'green lamp' in the field. No submit. Reply OK.")?.FocusedOnly==false&&
            EntryScope.Parse("Type 'green lamp' in the focused field.")?.FocusedOnly==false&&
            EntryScope.Parse("Digite 'luz azul' no campo em foco. Sem enviar. Diga feito.")?.FocusedOnly==true,
            "focus and no-submit restrictions use the instructions outside quotes");
        var literal=EntryScope.Literal(Plain);
        Check(EntryScope.Matches(null,[new("type","green")])&&EntryScope.Matches(literal,[new("see")])&&
            EntryScope.Matches(literal,[new("click"),new("type","green lamp")])&&
            !EntryScope.Matches(literal,[new("click"),new("type","lamp")])&&
            !EntryScope.Matches(literal,[new("type","green lamp"),new("type","green lamp")])&&
            !EntryScope.Matches(literal,[new("type","Green lamp")]),"exact single insertion, including batches");
        static bool Stop(Action act){try{act();return false;}catch(Handoff){return true;}}
        var check=new EntryCheck(Binding(Plain,"green lamp")!);
        int i=0;
        foreach(string op in new[]{"see","wait","done","verified"}){
            Check(check.Begin(Owner)==(i++==0),"proposal shown once "+op);
            check.RequirePassive([new(op)]);
            Check(new[]{"type","click","key","scroll","paste"}.All(action=>Stop(()=>check.RequirePassive([new(action)])))&&
                Stop(()=>check.RequirePassive([new("see"),new("type")])), "read only through "+op);
        }
        Check(Stop(()=>check.Begin(Owner)),"bounded entry review");
        var fresh=new EntryCheck(Binding(Plain,"green lamp")!);
        Check(Stop(()=>fresh.Begin(null))&&Stop(()=>fresh.Begin(Owner with{TitleStamp=9})),"review owner cannot change");
    }
}
