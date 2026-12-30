using DeskPilot;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text.Json;

// Private stdio protocol for the synthetic Chrome fixture. No input ever
// targets a desktop application. The only inbound messages are acknowledgments.
internal sealed class FrameTyping:IInteractionDevice
{
    [UnsafeAccessor(UnsafeAccessorKind.Method,Name="Type")]
    static extern Task Single(Desktop motor,KeyStroke key,int hold,Action<ushort[]> ready);
    [UnsafeAccessor(UnsafeAccessorKind.Method,Name="Roll")]
    static extern Task Roll(Desktop motor,List<KeyCoordination.Contact> keys,Action ready,Func<int,Task> confirm);
    [UnsafeAccessor(UnsafeAccessorKind.Method,Name="SendUnit")]
    static extern void Unit(Desktop motor,char c);

    // Const strings inline at build time. Use the compared binary's own
    // instructions, including when the test host is newer than that DLL.
    static readonly string Guide=(string)typeof(VisualAction).GetField("Instructions",
        System.Reflection.BindingFlags.Static|System.Reflection.BindingFlags.NonPublic)!.GetRawConstantValue()!;
    readonly HashSet<char> held=[];
    int delivered;
    public DeviceSample Sense()=>new(Cursor.Position,true);
    public void MoveTo(Point p,CancellationToken stop)=>throw new InvalidOperationException();
    public void ReleaseOwned()=>held.Clear();
    static void Log(object row)=>Console.WriteLine(JsonSerializer.Serialize(row));
    public int Dispatch(ReadOnlySpan<Desktop.Input> inputs,CancellationToken stop){
        foreach(var e in inputs){
            stop.ThrowIfCancellationRequested();
            char c=(e.KeyFlags&4)!=0?(char)e.Character:char.ToLowerInvariant((char)e.Key);
            bool down=(e.KeyFlags&2)==0;
            if(e.Kind!=1||!(c==' '||char.IsAsciiLetterLower(c))||
               !(down?held.Add(c):held.Remove(c))||held.Count>2)throw new Exception("Unexpected input");
            if(down)delivered++;
            Log(new{op=down?"down":"up",c});
        }
        return inputs.Length;
    }
    static async Task Ack(object message,CancellationToken token){
        Log(message);
        if(await Task.Run(Console.ReadLine,token).WaitAsync(TimeSpan.FromSeconds(6),token)!="ok")
            throw new Exception("Fixture did not confirm delivery");
    }
    // Keep the same harness usable against the archived controller, which
    // predates the query-specific overload. Bind before measuring any key.
    static readonly Func<Desktop,string,bool,IDisposable?>? phraseTimer=
        typeof(Desktop).GetMethod("TypingTimer",System.Reflection.BindingFlags.NonPublic|
            System.Reflection.BindingFlags.Instance,null,[typeof(string),typeof(bool)],null)?
            .CreateDelegate<Func<Desktop,string,bool,IDisposable?>>();

    // Explicit opt-in only. This protocol is exclusively for generated,
    // offline study/frame_typing.cjs pages. No OS observation or dispatch.
    static async Task<Frame> StudyPage(CancellationToken token,string? mutation=null){
        Log(new{op="sample",mutation});
        var encoded=await Console.In.ReadLineAsync(token);
        if(encoded is not {Length:>0 and <300000})throw new Exception("Missing study image");
        using var stream=new System.IO.MemoryStream(Convert.FromBase64String(encoded));
        using var b=new Bitmap(stream);
        if(b.Width!=800||b.Height!=200)throw new Exception("Unexpected study image");
        return Frame.Encode(b,1,1,new(0,0,800,200));
    }
    // The browser checks the original DOM element, prefix and caret.
    // This fixture deliberately does not claim Windows UIA coverage.
    internal static async Task<int> Resume(){
        using var stop=new CancellationTokenSource(TimeSpan.FromMinutes(2));
        foreach(bool robot in new[]{false,true})
        foreach(var (seed,text,count) in new[]{(82019,"blue window near the stairs",4),(82021,"mapa da sala verde",5)}){
            var owner=new WindowContext(1,1,1,1,null);
            var field=new Desktop.Field(true,false,false,false,1,new(0,0,800,40),"practice",false,PlainEdit:true);
            string goal=seed==82019?$"Type '{text}' in the focused field. No submit.":$"Digite '{text}' no campo em foco. Sem enviar.";
            var state=new SessionBehavior(seed);
            state.Begin(goal,false);
            var pace=robot?Pace.Robot:Pace.Humanized;
            var device=new FrameTyping();
            await Ack(new{op="start",text,seed,intent=robot?"Robot":"Copy"},stop.Token);
            var frame=await StudyPage(stop.Token);
            if(!robot)state.Observe(owner,frame);
            using var first=CancellationTokenSource.CreateLinkedTokenSource(stop.Token);
            var old=new Desktop(first.Token,pace,state.Hands,device);
            if(old.RestrictLiteral(goal)!=text)throw new Exception("Unexpected entry scope");
            Desktop.WriteLimit? limit=null;
            async Task Enter(Desktop d,string literal){
                var hand=d.Human;
                hand?.TypeStart();
                using var timer=d.TypingTimer(literal,true);
                for(int i=0;i<literal.Length;i++){
                    if(hand==null)Unit(d,literal[i]);
                    else{
                        var key=literal[i]==' '?new KeyStroke(32,57,false,[]):TypingDistribution.Letter(literal[i])!;
                        var next=i+1<literal.Length?TypingDistribution.Letter(literal[i+1]):null;
                        int gap=hand.CharacterGap(literal,i+1,false,key,next,true);
                        int hold=hand.EntryHold(literal,gap,key,next,true,false);
                        await Single(d,key,hold,_=>{});
                        if(i+1<literal.Length)await Task.Delay(gap-hold,stop.Token);
                    }
                    await Ack(new{op="check",count=device.delivered},stop.Token);
                }
            }
            await Ack(new{op="check",count=0},stop.Token);
            try{
                using var track=old.TrackWrite(owner,new("type",text),l=>{
                    limit=l;
                    if(!robot)state.InterruptedWrite(owner);
                })!;
                track.Arm(field,true,text,0,null);
                await Enter(old,text[..count]);
                first.Cancel();first.Token.ThrowIfCancellationRequested();
            }catch(OperationCanceledException)when(first.IsCancellationRequested){}
            finally{old.ReleaseDevice();}
            if(limit==null||limit.Sent!=count||!limit.Applies(owner,text)||device.held.Count!=0)
                throw new Exception("Missing interruption");
            var current=new Desktop(stop.Token,pace,state.Hands,device);
            current.RestrictLiteral(goal);
            var seen=await StudyPage(stop.Token);
            if(!robot){state.Begin(goal,true);state.Observe(owner,seen);}
            using var model=new VisualModel(Provider.Terra);
            model.PrepareSession(Guide,stop.Token);
            var clock=Stopwatch.StartNew();
            var notes=new List<string>{"Resume. Inspect current state for partial edits. No clipboard replay.",
                Desktop.ReturnAdvice(text,count,Desktop.CaretState.AtEnd)};
            VisualAction[] plan=[];
            int rounds=0;
            while(rounds<3){
                var packet=JsonSerializer.Serialize(new{goal,round=++rounds,resume=true,screenAllowed=true,
                    activeApp="Practice form",image=new[]{800,200},lastImageIsCurrent=true,executed=notes,
                    attention=robot?null:state.Hint()});
                plan=VisualAction.Parse(await model.Ask(Guide,packet,seen.Jpeg,stop.Token));
                if(limit.Allows(owner,text,plan)&&plan is [{Op:"type"}])break;
                notes.Add("No input sent. Verify the current field. Only the exact remaining suffix in one type action is allowed. Never repeat a completed entry.");
                plan=[];
            }
            double modelMs=clock.Elapsed.TotalMilliseconds;
            if(plan is not [{Op:"type",Value:{} suffix}]||text[..count]+suffix!=text)
                throw new Exception("No exact suffix proposed");
            await Ack(new{op="boundary",count},stop.Token);
            using(var resumed=current.TrackWrite(owner,plan[0],_=>throw new Exception("Return failed"))!){
                resumed.Arm(field,true,text,count,null);
                await Enter(current,suffix);
                resumed.ConfirmSuffix();
                var done=resumed.Complete();
                if(done==null||done.Sent!=text.Length||done.Allows(owner,text,plan)||device.held.Count!=0)
                    throw new Exception("Replay was not blocked");
                if(!robot){state.ResolvedWrite(owner);state.Acted(plan[0],seen.ImageSize);}
            }
            current.ReleaseDevice();
            await Ack(new{op="done",sessionTiming=new{count,rounds,modelMs,tier=model.Tier,
                leadingSpace=suffix.StartsWith(' '),replayBlocked=true}},stop.Token);
        }
        return 0;
    }

    internal static async Task<int> Run(bool search=false,bool extra=false,bool fresh=false,bool session=false,bool links=false,bool confirm=false,bool alternate=false,bool faults=false,bool follow=false,bool cadence=false,bool variable=false,bool unseen=false,bool passage=false,bool late=false,bool lookup=false,bool receipt=false){
        using var stop=new CancellationTokenSource(TimeSpan.FromMinutes(3));
        using var model=session&&!late?new VisualModel(Provider.Terra):null;
        model?.PrepareSession(Guide,stop.Token);
        foreach(var delay in cadence&&alternate?new[]{25,0}:cadence?new[]{0,25}:new[]{0})
        foreach(var intent in variable?new[]{"Copy","Draft","Robot"}:cadence?new[]{"Copy","Draft","Search"}:session?new[]{lookup?"Search":"Copy","Robot"}:search?new[]{"Search"}:new[]{"Copy","Draft","Robot"})
        foreach(var (seed,text) in receipt?new[]{(80564,"agenda da equipe de campo"),(80565,"campus museum visiting hours")}:lookup?new[]{(24381,"window seat booking rules"),(60498,"mapa da biblioteca central")}:late?new[]{(72010,"green boat"),(72011,"red apple"),(72012,"small tent"),
            (72013,"blue sky"),(72014,"grey roof"),(72015,"new table"),(72016,"black hat")}:passage?new[]{
            (244711,"the yellow butterfly landed on a little flower beside the classroom window"),
            (841063,"o grupo de alunos vai entregar os cadernos para a professora na segunda feira")
            }:unseen?new[]{(94673,"o sol bate na janela do quarto cedo"),
            (77135,"the small bell rings at the door")}:variable?new[]{(508476,"we can move the books to the other room today"),
            (380631,"na tarde de hoje vamos escolher o novo tema")}:cadence&&alternate?new[]{(485161,"a chave nova fica no armario da frente"),
            (162704,"leave a small space between each box")}:cadence?new[]{(36512,"o grupo vai levar as caixas de volta para a sala"),
            (53802,"put a note on the door before the next meeting")}:follow?new[]{(65973,"o livro azul fica perto da janela"),
            (41308,"the concert starts at seven tonight")}:links?new[]{(62471,"a visita ao porto fica para a tarde"),
            (72083,"the keys are in the bag by the door"),(83264,"seis livros e mapas na mesa da sala"),
            (93761,"bring red cups and tea to the hall")}:alternate?new[]{(92503,"reserve duas mesas na varanda"),
            (48109,"move the lamps near the blue wall")}:session?new[]{(90741,"a turma vai montar a ponte na sexta"),(46320,"leave the blue folder by the window")}:fresh?new[]{(394118,"mapa das oficinas de arte no campus"),
            (800392,"where is the nearest train station"),(513924,"lista de materiais para a aula"),
            (294056,"library study room booking rules")}:extra?new[]{(692214,"opening times for the art exhibition"),(13931,"sala de leitura do segundo andar"),
            (629081,"computer engineering lab equipment"),(920173,"calendario da feira de ciencias")}:search?new[]{(258761,"university library opening hours"),(83042,"horarios de visita ao museu da cidade"),
            (574292,"local bus routes near the college"),(400107,"mapa do campus central")}:new[]{(58327,"the team will test the new camera by the main door"),
            (73169,"o aluno leva uma caixa de livros para a outra sala"),(31742,"oak")}){
            bool robot=intent=="Robot";
            var state=new SessionBehavior(seed);
            string goal=$"Copy exactly '{text}' without quotes into the already focused empty practice field. Just type, no click, no submit. After checking the result answer only OK.";
            if(late&&seed>=72015)goal=$"Type '{text}' here. No submit.";
            if(receipt)goal=seed==80564?
                $"Digite '{text}' no campo em foco. Não envie. Verifique o texto e diga apenas pronto.":
                $"Prepare the query '{text}' in the focused field. No submit. Verify the entry and reply only ready.";
            string expected=receipt?(seed==80564?"pronto":"ready"):"OK";
            string? reference=follow?(seed==65973?"AZ472":"RL629"):null;
            if(follow)goal=seed==65973?
                $"Digite '{text}' sem aspas no campo vazio em foco. Apenas digite, sem enviar. Depois informe apenas o código de referência que aparecer abaixo do campo.":
                $"Type '{text}' without quotes into the already focused empty field. No click, no submit. Then report only the reference code that appears below it.";
            if(lookup)goal=seed==24381?
                $"Prepare the search query '{text}' in the already focused empty practice field. No quotes or clicks. Do not submit or browse. Check the text and answer only OK.":
                $"Pesquise no simulador preparando a consulta '{text}' no campo vazio em foco. Sem aspas nem cliques. Apenas coloque o texto, sem enviar nem navegar. Confira o texto e responda apenas OK.";
            state.Begin(session?goal:(robot?"Copy":intent)+" the line",false);
            if(lookup&&state.Intent!=AttentionTask.Locate)throw new Exception("Expected lookup");
            var hand=state.Hands;
            var device=new FrameTyping();
            var motor=new Desktop(stop.Token,robot?Pace.Robot:Pace.Humanized,hand,device);
            await Ack(new{op="start",seed,text,intent,reference},stop.Token);
            var total=Stopwatch.StartNew();
            var times=new List<double>();
            Frame? original=null;
            string? prediction=null;
            bool early=false,blocked=false;
            string? fault=faults?(robot?(seed==90741?"space":"repaint"):(seed==90741?"replace":"blur")):null;
            if(late)fault=seed switch{72011 or 72016=>"replace",72012=>"blur",72013=>"space",72014=>"repaint",_=>null};
            int proofs=0;
            double viewAt=0,reviewAt=0,reviewEnd=0;
            string? reported=null,reviewedDraft=null;
            var permissions=new List<bool>();
            var operations=new List<string>();
            async Task<VisualAction> Ask(Frame? frame,string? draft=null,bool checking=false){
                bool allowed=confirm&&EntryReview.Eligible(goal,times.Count+1,0,false);
                permissions.Add(allowed);
                if(follow&&allowed)throw new Exception("Premature confirmation enabled");
                if(late){
                    // Fixed planner latency isolates the controller. Never report
                    // scripted decisions as model calls.
                    var simulated=times.Count==0?new VisualAction("type",text,Proposal:seed is 72013 or 72014?"OK":null):
                        draft!=null?new VisualAction("verified"):new VisualAction("done","OK");
                    await Task.Delay(310,stop.Token);
                    times.Add(310);operations.Add(simulated.Op);
                    return simulated;
                }
                var request=JsonSerializer.Serialize(new{goal,round=times.Count+1,screenAllowed=true,
                    activeApp="Practice form",image=new[]{800,200},lastImageIsCurrent=true,
                    executed=times.Count==0?Array.Empty<string>():new[]{"Typed the requested line once. Check the current text."},
                    attention=robot?null:state.Hint(),unchangedReview=draft!=null&&!checking,reviewDraft=draft,
                    entryProposalAllowed=allowed,entryReview=checking,observeOnly=checking});
                var watch=Stopwatch.StartNew();
                var reply=await model!.Ask(Guide,request,frame?.Jpeg,stop.Token);
                times.Add(watch.Elapsed.TotalMilliseconds);
                var plan=VisualAction.Parse(reply,allowed);
                operations.Add(string.Join(",",plan.Select(p=>p.Op)));
                if(plan.Length!=1)throw new Exception("Expected one operation");
                return plan[0];
            }
            if(session){
                if(InputRules.Scope(goal,true)!=(false,false))throw new Exception("Unexpected study scope");
                original=await StudyPage(stop.Token);
                var proposal=await Ask(original);
                prediction=proposal.Proposal;
                if(proposal.Op!="type"||proposal.Value!=text)throw new Exception("Typing proposal declined");
            }
            double preparedAt=total.Elapsed.TotalMilliseconds;
            int desired=robot?0:hand.TypeStart();
            int prep=desired;
            if(session&&!robot){
                int lead=InputPacing.DirectLead(hand,goal,[new("type",text)],(int)times[0]);
                prep=InputPacing.DirectRemaining(desired,lead,true);
            }
            if(prep>0)await Task.Delay(prep,stop.Token);
            var plan=new List<int>();
            var costs=new List<int>();
            var waits=new List<int>();
            var precision=phraseTimer==null?motor.TypingTimer(text.Length):phraseTimer(motor,text,true);
            using(precision)
            using(var timing=motor.MeasureEntry(InteractionTiming.Now)){
                CheckTiming.Prepare(timing,text);
                async Task Check(int count){
                    if(count!=device.delivered)throw new Exception("Wrong prefix length");
                    long start=InteractionTiming.Now;
                    await Ack(new{op="check",count},stop.Token);
                    // Controlled extra readback cost on interior prefixes only.
                    int extra=0;
                    if(count>0&&count<text.Length){
                        extra=variable?count switch{>=4 and <=13 or >=28 and <=35=>25,20=>52,_=>0}:delay;
                        if(extra>0)await Task.Delay(extra,stop.Token);
                    }
                    long end=InteractionTiming.Now;
                    timing.Checked(start,end);
                    costs.Add((int)Stopwatch.GetElapsedTime(start,end).TotalMilliseconds);
                    waits.Add(extra);
                }
                KeyStroke? At(int i)=>i>=text.Length?null:text[i]==' '?new KeyStroke(32,57,false,[]):TypingDistribution.Letter(text[i]);
                for(int i=0;i<text.Length;i++){
                    await Check(i);
                    if(robot){Unit(motor,text[i]);continue;}
                    var a=At(i)!;
                    var b=i+1<text.Length&&text[i]!=' '&&text[i+1]!=' '?At(i+1):null;
                    int gap=hand.CharacterGap(text,i+1,false,a,b,true);
                    if(i+1<text.Length)plan.Add(gap);
                    int hold=CheckTiming.Hold(hand,gap,a,b,text);
                    if(b!=null&&KeyCoordination.Plan(hand,text,i,a,b,gap,hold,At,true) is {} seq){
                        plan.AddRange(seq.Skip(1).Take(text.Length-i-2).Select(k=>k.Gap));
                        await Roll(motor,seq,()=>{},offset=>Check(i+offset));
                        i+=seq.Count-1;
                        gap=seq[^1].Gap;hold=seq[^1].Hold;
                    }else await Single(motor,a,hold,_=>{});
                    int wait=InputPacing.ReleaseAfterEntry(hand,gap-hold,i==text.Length-1,true,null,text);
                    wait=CheckTiming.Wait(timing,gap,wait);
                    if(wait>0)await Task.Delay(wait,stop.Token);
                }
                await Check(text.Length);
                if(device.held.Count!=0)throw new Exception("Missing release");
                timing.Complete();
            }
            if(plan.Count!=(robot?0:text.Length-1))throw new Exception("Incomplete typing plan");
            double enteredAt=total.Elapsed.TotalMilliseconds;
            if(session){
                var owner=new WindowContext(1,1,1,1,null);
                var review=new ResultReview();
                Desktop.Field editor=new(true,false,false,false,1,new(0,0,800,40),"study.input",false,PlainEdit:true);
                var evidence=new EntryProof(owner,editor,1,null);
                var binding=ReviewWindowTrial.Bind(goal,text,prediction,evidence,owner,original!,!confirm||follow);
                var guard=binding==null?null:new EntryCheck(binding);
                await ReviewWindowTrial.Start(robot?null:hand,text,guard,stop.Token);
                var entry=guard?.Begin(owner)==true?binding:null;
                viewAt=total.Elapsed.TotalMilliseconds;
                var shown=await StudyPage(stop.Token);
                if(entry!=null&&!entry.CanReview(owner,shown,[shown.Jpeg],false))entry=null;
                reviewAt=total.Elapsed.TotalMilliseconds;
                reviewedDraft=entry?.Proposal;
                var answer=await Ask(shown,reviewedDraft,entry!=null);
                await ReviewWindowTrial.Settle(guard,stop.Token);
                reviewEnd=total.Elapsed.TotalMilliseconds;
                async Task<bool> Exact(){
                    proofs++;
                    Log(new{op="proof",fault=late||proofs>1?null:fault});
                    return await Console.In.ReadLineAsync(stop.Token) switch{
                        "ok"=>true,"changed"=>false,_=>throw new Exception("Unexpected proof")
                    };
                }
                Task<Frame> Capture()=>StudyPage(stop.Token,late?fault:null);
                guard?.RequirePassive([answer]);
                if(entry!=null&&answer.Op=="verified"){
                    // The simulated device has no UIA tree. Ask the page to verify
                    // the exact field, selection and current value after inference.
                    bool valid=await ReviewWindowTrial.Confirm(entry,owner,shown,Exact,Capture,stop.Token);
                    if(entry.Proposal!=expected||(!late&&valid==faults))
                        throw new Exception("Incorrect prediction confirmation");
                    blocked=!valid;
                    early=valid;
                    if(valid)reported=entry.Proposal;
                }else{
                    if(faults)throw new Exception("No proposed result for the fault trial");
                    reported=answer.Value?.Trim();
                    if(answer.Op!="done"||reported!=(reference??expected)||!review.Defer(answer.Value!,true,2,shown))
                        throw new Exception("Unverified entry");
                    var second=await StudyPage(stop.Token);
                    if(!review.Identical(second))throw new Exception("Changed before review");
                    if(guard?.Begin(owner)==true)throw new Exception("Repeated proposal");
                    var check=await Ask(null,review.Draft);
                    guard?.RequirePassive([check]);
                    if(check.Op!="verified")throw new Exception("Final verification failed");
                    if(binding!=null||late){
                        blocked=!await ReviewWindowTrial.Confirm(binding,owner,second,Exact,Capture,stop.Token);
                        if(blocked)reported=null;
                        if(blocked&&!late)throw new Exception("Final editor changed");
                    }else if(!review.Confirm(owner,second,owner,await StudyPage(stop.Token)))
                        throw new Exception("Final verification failed");
                }
            }
            var sessionTiming=session?new{times,desired,preparedAt,enteredAt,viewAt,reviewAt,reviewEnd,proofs,scripted=late,operations,permissions,reference,reported,offered=prediction!=null,reviewedDraft,early,fault,blocked,totalMs=total.Elapsed.TotalMilliseconds,tier=late?"Scripted":model!.Tier?.ToString()}:null;
            await Ack(new{op="done",prep,plan,sessionTiming,delay,costs,waits,budgetAvailable=CheckTiming.Available,precise=precision!=null,phraseTimerAvailable=phraseTimer!=null,timing=motor.Metrics.Report()},stop.Token);
        }
        return 0;
    }

    internal static void Rules(){
        var motor=new Desktop(default,Pace.Humanized,null,new FrameTyping());
        long T(int ms)=>Stopwatch.Frequency*ms/1000;
        var press=new Desktop.Input{Kind=1,Key=65};
        using(var t=motor.MeasureEntry(T(1))){
            t.Checked(T(3),T(19));
            t.Sent([new(){Kind=1,Key=160},press,new(){Kind=1,Key=65,KeyFlags=2}],T(21));
            t.Checked(T(25),T(38));
            t.Sent([new(){Kind=1,Character=65,KeyFlags=4},new(){Kind=1,Character=65,KeyFlags=6}],T(125));
            t.Checked(T(130),T(143));
            t.Finish(T(151));
        }
        using(var t=motor.MeasureEntry(T(301))){
            for(int i=0;i<21;i++)t.Sent([press],T(303+100*i+20*(i%2)));
            t.Complete();
            t.Finish(T(2307));
        }
        using(var t=motor.MeasureEntry(T(3100))){t.Finish(T(3111));}
        var log=motor.Metrics.Report();
        Checks.Check(new[]{"partial-presses [2]","partial-first [20]","partial-span [104]","partial-checks [13]",
            "partial-tail [26]","burst-presses [21]","burst-max [120]","burst-fast [10]","burst-sd [20]","burst-span [2000]"}
            .All(log.Contains)&&!log.Contains("partial-max"),"entry timing separates partial delivery, modifiers, verification, tail and cadence");
    }
}
