using DeskPilot;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Range=DeskPilot.Desktop.WordRange;
using Status=DeskPilot.Desktop.EntryStatus;

// Offline Chrome transport only. The actual controller plans contact timing
// and evaluates the reported field. Node independently checks the result.
internal static class InlineBrowser
{
    interface ICheck {
        (int Gap,int Hold)? Timing(HumanInput hand,int at,KeyStroke? a,KeyStroke? b)=>null;
        Status? Read(Range? current,int sent,bool first);
        Desktop.WordProof? Finish(WindowContext owner);
        List<KeyCoordination.Contact>? Plan(HumanInput hand,int at,KeyStroke a,KeyStroke b,int gap,int hold);
    }
    sealed class Current(string text):ICheck {
        readonly Desktop.InlineInsertion check=Desktop.InlineInsertion.Plan(
            new(true,false,false,false,1,new(0,0,620,40),"sample",false,PlainEdit:true),text,false,false)!;
        public Desktop.WordProof Finish(WindowContext owner)=>check.Finish(owner,1);
        [MethodImpl(MethodImplOptions.NoInlining)]
        public (int Gap,int Hold)? Timing(HumanInput hand,int at,KeyStroke? a,KeyStroke? b)=>
            hand.InsertionTiming(check,text,at,a,b);
        public Status? Read(Range? current,int sent,bool first)=>check.Check("sample",current,first?null:text,sent);
        public List<KeyCoordination.Contact>? Plan(HumanInput hand,int at,KeyStroke a,KeyStroke b,int gap,int hold)=>
            KeyCoordination.PlanForField(hand,text,at,a,b,gap,hold,j=>TypingDistribution.Letter(text[j]),false,false,check);
    }
    // Use the previous planner only for ordinary timing. Do not send another
    // key into an intentionally corrupted field to demonstrate missing checks.
    sealed class Earlier(string text):ICheck {
        public Desktop.WordProof? Finish(WindowContext owner)=>null;
        public Status? Read(Range? current,int sent,bool first)=>current==null?Status.Lost:Status.Present;
        public List<KeyCoordination.Contact>? Plan(HumanInput hand,int at,KeyStroke a,KeyStroke b,int gap,int hold)=>
            KeyCoordination.Plan(hand,text,at,a,b,gap,hold,j=>TypingDistribution.Letter(text[j]),false);
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    static ICheck Setup(string text)=>new Current(text);
    internal static async Task<int> Run(){
        using var life=new CancellationTokenSource(TimeSpan.FromMinutes(5));
        var ct=life.Token;
        Task<string> Ask(object message)=>WordBrowser.Ask(message,ct);
        bool supported=typeof(Desktop).GetNestedType("InlineInsertion",System.Reflection.BindingFlags.NonPublic)!=null;
        int failures=0;
        string[] tasks=["keep the blue panels", "record the new count", "finish the lab notes", "verify the last item",
            "prepare the samples", "inspect the metal tray", "check the latest order", "review the first chart"];
        bool varied=typeof(HumanInput).GetMethod("InsertionTiming",
            System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance)!=null;
        bool additional=Environment.GetEnvironmentVariable("DESKPILOT_INLINE_SET")=="additional";
        if(additional)tasks=["copy the yellow label","anote o nome da sala","check the glass bottle","rever o lote verde",
            "address the new letter","olhe a mesa da turma","press the brass lever","use a caixa menor"];
        string[] faults=["before","caret","prefix","suffix","selection","focus","late","held","cancel","held-focus","review-caret","review-text"];
        if(additional)faults=[];
        foreach(bool robot in new[]{false,true}){
            for(int i=0;i<tasks.Length+(supported?faults.Length:0);i++){
                string fault=i<tasks.Length?"none":faults[i-tasks.Length];
                if(robot&&fault is "held" or "cancel" or "held-focus")continue;
                bool interrupted=fault=="none"&&i%4==3;
                string text=fault=="none"?tasks[i]:"toalso";
                await Ask(new{op="init",i,interrupted});
                var owner=new WindowContext(1,1,1,1,null);
                var state=robot?null:new SessionBehavior((additional?70921:793)+i);
                state?.Begin("Edit a line",false);
                state?.Observe(owner,await WordBrowser.Capture(ct));
                await Ask(new{op="leave"});
                if(interrupted)state?.InterruptedWrite(owner);
                else state?.Acted(new("key","backspace"),new(960,520));
                state?.Begin("Read the table",false);
                if(state!=null)state.Observe(owner with{Window=2},(await WordBrowser.Capture(ct)) with{Handle=2});
                await Ask(new{op="return"});
                state?.Begin("Type a supplied line after checking the field",false);
                state?.Observe(owner,await WordBrowser.Capture(ct));
                state?.Observe(owner,await WordBrowser.Capture(ct));
                var check=supported?Setup(text):new Earlier(text);
                async Task<Range?> Read(){
                    var r=JsonSerializer.Deserialize<JsonElement>(await Ask(new{op="read"}));
                    return !r[0].GetBoolean()?null:new Range(r[1].GetString()!,r[2].GetString()!,r[3].GetString()!);
                }
                async Task<Status?> Inspect(int count,bool first=false)=>check.Read(await Read(),count,first);
                if(await Inspect(0,true)!=Status.Present)throw new Exception("Initial range");
                var plan=new Queue<KeyCoordination.Contact>();
                int sent=0,timed=0,boundaries=0;
                string? held=null;
                bool changed=false,detected=false,confirmed=false;
                var timer=Stopwatch.StartNew();
                bool review=fault.StartsWith("review-",StringComparison.Ordinal);
                bool linked=fault is "held" or "cancel" or "held-focus";
                int target=review?text.Length:fault switch{"before"=>0,"late"=>text.Length,_=>linked?3:2};
                try{
                    while(sent<=text.Length){
                        if(!review&&fault!="none"&&sent==target){
                            if(linked&&held==null)throw new Exception("Missing held contact");
                            changed=true;
                            if(fault=="cancel"){detected=true;break;}
                            await Ask(new{op="change",fault});
                        }
                        if(await Inspect(sent)!=Status.Present){detected=true;break;}
                        if(sent==text.Length){
                            var proof=check.Finish(owner);
                            if(review){
                                changed=true;
                                await Ask(new{op="change",fault});
                            }
                            confirmed=proof==null||proof.Matches(await Read());
                            detected=!confirmed;
                            break;
                        }
                        var hand=state?.Hands;
                        int gap=0,hold=0,overlap=0;
                        if(hand!=null){
                            if(plan.Count==0){
                                var a=TypingDistribution.Letter(text[sent]);
                                var b=a!=null&&sent+1<text.Length?TypingDistribution.Letter(text[sent+1]):null;
                                if(varied&&check.Timing(hand,sent,text[sent]==' '?new KeyStroke(32,57,false,[]):a,b) is {} timing){
                                    gap=timing.Gap;hold=timing.Hold;timed++;if(text[sent]==' ')boundaries++;
                                }else{
                                    gap=hand.CharacterGap(text,sent+1,false,a,b,false);
                                    hold=hand.EntryHold(text,gap,a,b,false,false);
                                }
                                if(sent==2&&linked){gap=85;hold=74;}
                                if(a!=null&&b!=null&&check.Plan(hand,sent,a,b,gap,hold) is {} seq)
                                    foreach(var step in seq)plan.Enqueue(step);
                            }
                            if(plan.TryDequeue(out var contact)){
                                gap=contact.Gap;hold=contact.Hold;overlap=contact.Overlap;
                            }
                        }
                        if((held!=null)!=(overlap>0))throw new Exception("Contact order");
                        string key=text[sent]==' '?"Space":text[sent].ToString();
                        var clock=Stopwatch.StartNew();
                        await Ask(new{op="down",key});sent++;
                        if(held!=null){
                            await Task.Delay(overlap,ct);
                            await Ask(new{op="up",key=held});held=null;
                        }
                        if(plan.Count>0)held=key;
                        else{
                            await Task.Delay(Math.Max(0,hold-(int)clock.ElapsedMilliseconds),ct);
                            await Ask(new{op="up",key});
                        }
                        if(sent<text.Length)await Task.Delay(Math.Max(0,gap-(int)clock.ElapsedMilliseconds),ct);
                    }
                }finally{
                    if(held!=null)await Ask(new{op="up",key=held});
                }
                double total=timer.Elapsed.TotalMilliseconds;
                var stats=JsonSerializer.Deserialize<JsonElement>(await Ask(new{op="end",text,sent}));
                bool ok=stats.GetProperty("intact").GetBoolean()&&stats.GetProperty("held").GetInt32()==0&&
                    stats.GetProperty("count").GetInt32()==sent&&stats.GetProperty("max").GetInt32()<=2&&
                    (fault=="none"?confirmed&&sent==text.Length:changed&&detected&&!confirmed&&sent==target);
                if(!ok)failures++;
                Console.WriteLine(JsonSerializer.Serialize(new{op="record",robot,supported,additional,varied,timed,boundaries,i,interrupted,fault,sent,changed,detected,confirmed,
                    careful=state?.Careful,approach=state?.AllowApproach,stats,total,ok}));
            }
        }
        return failures==0?0:1;
    }
}
