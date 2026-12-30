using System.Diagnostics;
using System.Text.Json;
using DeskPilot;
using Range=DeskPilot.Desktop.WordRange;

// Planner sees only a local synthetic form and request. Do not send the test
// oracle, simulated fault, DOM range, hashes or operator's clipboard.
internal static class TextRoute
{
    sealed class Port:ITransferPort
    {
        internal uint sequence=1;
        public ClipboardStamp ReadStamp()=>new(sequence,17);
        public ClipboardStamp PutImage(Bitmap b,ClipboardStamp expected,bool temporary)=>throw new Exception();
        public bool ClearTemporary(ClipboardStamp expected)=>throw new Exception();
    }
    internal static async Task<int> Run(bool extra=false,bool changes=false,bool retryTest=false,bool noDraft=false){
        using var lifetime=new CancellationTokenSource(TimeSpan.FromMinutes(5));
        var ct=lifetime.Token;
        int failures=0;
        var values=new[]{"Blue Hills","pão de queijo","Lake  17","São João","green, red","12.75 kg","Porto","Lisboa"};
        if(extra)values=["North 26","Azul","Lápis  84","cafeteria","Olive 3","Niterói"];
        if(changes)values=["fan 82","blue moon","report","Rio Sul","agenda","asset"];
        if(retryTest)values=["Moss","June","Signal"];
        for(int i=0;i<values.Length;i++){
            var port=new Port();
            var transfer=new Transfer(port);
            bool cut=i%2==1;
            var fault=i switch{6=>"wrong",7=>"duplicate",_=>"none"};
            if(extra)fault=i switch{4=>"late-source",5=>"late-caret",_=>"none"};
            if(changes)fault=new[]{"repeat-shift","source-change","focus-change","covered","dest-change","lost-selection"}[i];
            if(retryTest)fault=i switch{0=>"invalid-first",1=>"source-change",_=>"invalid-twice"};
            string left="Keep > ",value=values[i],right=" < Keep";
            if(fault=="repeat-shift")right=" "+value+" < Keep";
            var initial=(i%3) switch{1=>"Code: ",2=>"old",_=>""};
            string goal=(cut?"Cut the selected text in Source with Ctrl+X":"Copy the selected text in Source with Ctrl+C")+
                (initial=="old"?" and replace the entire value of Destination with Ctrl+V.":
                 initial==""?" and paste it once in the empty Destination using Ctrl+V.":
                 " and paste it once at the end of Destination using Ctrl+V. Preserve the prefix.")+
                " Preserve everything else. Verify both fields. Use shortcuts for the text transfer. Leave the form unsubmitted.";
            string from=extra?"Notas":"Source",to=extra?"Resumo":"Destination";
            if(extra){
                goal=(cut?"Recorte o trecho selecionado de Notas":"Copie o trecho selecionado de Notas")+
                    (initial=="old"?" e cole no lugar de todo o conteúdo de Resumo.":
                     initial==""?" e cole uma vez no campo vazio Resumo.":" e cole no final do campo Resumo sem apagar o prefixo.")+
                    " Confira os dois campos sem enviar o formulário.";
            }
            if(InputRules.Observe(goal)||InputRules.NoScreen(goal))throw new Exception("This prompt is observation only.");
            Task<string> Ask(object data)=>WordBrowser.Ask(data,ct);
            await Ask(new{op="init",left,value,right,initial,flip=i%4>=2,fault,from,to});
            async Task<(string field,Range range)> View(){
                var data=JsonSerializer.Deserialize<string[]>(await Ask(new{op="range"}));
                if(data?.Length!=4)throw new Reobserve("Focus one text field first.");
                return (data[0],new(data[1],data[2],data[3]));
            }
            if(await View()!=("source",new Range(left,value,right)))throw new Exception("Incorrect initial range");
            var state=new SessionBehavior(84+i);
            state.Begin(goal,false);
            using var model=new VisualModel(Provider.Terra);
            var timer=Stopwatch.StartNew();
            model.PrepareSession(VisualAction.Instructions,ct);
            object? first=null;
            bool compact=false,bound=false,retry=false;
            TransferPlan? checkpoint=null;
            int malformed=0;
            int reviewRound=2;
            async Task<Desktop.Field> GetField(string id){
                var b=JsonSerializer.Deserialize<double[]>(await Ask(new{op="bounds",id}))!;
                return new(true,false,true,false,id.GetHashCode(),new(b[0],b[1],b[2],b[3]),id,false,PlainEdit:true);
            }
            double? dispatch=null;
            var review=new ResultReview();
            var executed=new List<string>();
            var trace=new List<string>();
            var sent=new List<string>();
            var omitted=new List<string>();
            double inference=0;
            int calls=0,rejected=0;
            string status="limit";
            bool verified=false;
            string? answer=null;
            TextReview? proof=null;
            var owner=new WindowContext(1,1,1,1,null);
            int reads=0;
            bool proposed=false,offered=false,used=false;
            var durations=new List<double>();
            async Task CheckBoth(){
                reads++;
                transfer.CheckCopy();
                var source=JsonSerializer.Deserialize<string>(await Ask(new{op="source"}));
                var dest=await View();
                proof!.Require(source,dest.field==proof.Destination.Field.RuntimeId?dest.range:null);
                transfer.CheckCopy();
            }
            try{
                for(int round=1;round<=8;round++){
                    var frame=await WordBrowser.Capture(ct);
                    state.Observe(new(1,17,1,1,null),frame);
                    if(proof!=null)await CheckBoth();
                    bool eligible=TextReview.Eligible(goal,round!=(retry?2:1));
                    if(eligible&&TransferPlan.Command(goal) is {} key){
                        var initialField=await View();
                        var site=await GetField(initialField.field);
                        if(retry)checkpoint!.RequireShortcut(owner,1,site,key,initialField.range);
                        else checkpoint=TransferPlan.Observe(owner,1,site,initialField.range,key);
                    }
                    var draft=review.Draft??(round==reviewRound?proof?.Draft(owner,frame,[frame.Jpeg],false):null);
                    offered|=eligible;
                    used|=proof!=null&&draft!=null&&review.Draft==null;
                    var packet=JsonSerializer.Serialize(new{goal,round,remainingDecisions=9-round,attention=state.Hint(),
                        transferGuidance=retry||eligible&&checkpoint!=null?TransferPlan.Guidance(goal,retry):eligible?TextReview.Offer:proof?.Guidance(draft),
                        reviewDraft=draft,observeOnly=verified,preserveOthers=true,activeApp="Chrome",
                        image=new[]{960,520},screenAllowed=true,executed,lastImageIsCurrent=true});
                    long began=Stopwatch.GetTimestamp();
                    long delta=0,head=0;
                    var hints=new PlanStream(()=>delta=Stopwatch.GetTimestamp(),_=>head=Stopwatch.GetTimestamp());
                    var raw=await model.AskImages(VisualAction.Instructions,packet,[frame.Jpeg],ct,hints);
                    if(round==1&&model.Meter.LastTerraTiming is {} t){
                        static double Ms(long a,long b)=>Stopwatch.GetElapsedTime(a,b).TotalMilliseconds;
                        first=new{ready=Ms(t.Requested,t.Ready),startup=Ms(t.Startup,t.Initialized),
                            submit=Ms(t.Ready,t.Accepted),awaiting=delta>0?Ms(t.Accepted,delta):-1,
                            writing=delta>0?Ms(delta,t.Completed):-1,prefix=head>0?Ms(head,t.Completed):-1,
                            chars=raw.Length,model.Meter.Last.Output,elapsed=timer.Elapsed.TotalMilliseconds};
                    }
                    durations.Add(Stopwatch.GetElapsedTime(began).TotalMilliseconds);
                    inference+=durations[^1];calls++;
                    // The fault fixture drops the final delimiter before any command is interpreted.
                    if((retryTest&&(round==1||fault=="invalid-twice"&&round==2)||changes&&i==2&&round==1)&&raw.Length>0)raw=raw.TrimEnd()[..^1];
                    VisualAction[] plan;
                    bool shortForm=eligible&&checkpoint!=null&&!retry;
                    try{
                        plan=VisualAction.Parse(raw,false,false,eligible,shortForm,false,retry);
                        if(eligible&&checkpoint!=null)TransferPlan.CheckRoute(goal,plan);
                        compact|=shortForm&&TransferPlan.Expand(raw)!=null;
                        if(retry)TransferPlan.RequireRetry(plan);
                    }catch(JsonException){
                        malformed++;
                        trace.Add("invalid");
                        if(!shortForm)throw new Handoff("Invalid second decision.");
                        retry=true;
                        reviewRound=3;
                        executed.Add(TransferPlan.Guidance(goal,true));
                        if(retryTest)await Ask(new{op="interrupt"});
                        continue;
                    }
                    // Drop provisional wording to exercise ordinary command safety.
                    if(noDraft||changes&&i==5)plan[^1]=plan[^1] with{Proposal=null};
                    var proposal=plan[^1].Proposal;
                    proposed|=proposal!=null;
                    if(proposal!=null)plan[^1]=plan[^1] with{Proposal=null};
                    if(proof!=null&&!FormReview.Passive(plan))throw new Handoff("Unexpected action in review.");
                    TextReview.Site? origin=null;
                    trace.Add(string.Join("+",plan.Select(a=>a.Op=="key"?a.Value:a.Op)));
                    if(plan is [{Op:"done" or "verified"} end]){
                        if(proof!=null)await proof.CheckView(CheckBoth,()=>WordBrowser.Capture(ct),frame,ct);
                        else if(!ResultReview.SameFrame(frame,await WordBrowser.Capture(ct)))continue;
                        if(end.Op=="verified"&&draft==null){status="no draft";break;}
                        if(end.Op=="done"&&review.Defer(end.Value!,true,round,frame))continue;
                        answer=end.Op=="verified"?draft:end.Value;
                        status="reviewed";break;
                    }
                    review.Continued();
                    if(changes&&!bound)await Ask(new{op="interrupt"});
                    if(TransferPlan.ForBatch(plan,eligible?checkpoint:null)!=null&&checkpoint!=null){
                        var point=TransferPlan.Destination(plan[1],frame);
                        var at=JsonSerializer.Deserialize<string[]>(await Ask(new{op="destination",x=point.X,y=point.Y}))!;
                        if(at.Length!=2)throw new Handoff("Missing destination");
                        checkpoint.Bind(owner,frame,plan,await GetField(at[0]),at[1],point);
                        bound=true;
                        retry=false;
                    }
                    foreach(var action in plan){
                        try{
                            if(action.Op is "see" or "wait")break;
                            if(verified)throw new Reobserve("Already pasted. Review only.");
                            string command=action.Value?.ToLowerInvariant()??"";
                            if(action.Op=="key"&&command is "ctrl+c" or "ctrl+x" or "ctrl+v"){
                                var (id,range)=await View();
                                async Task<Range?> Read(){
                                    var next=await View();
                                    return next.field==id?next.range:null;
                                }
                                bool copy=command!="ctrl+v";
                                if(checkpoint!=null&&(copy||checkpoint.Bound))
                                    checkpoint.RequireShortcut(owner,1,await GetField(id),command,range);
                                if(copy&&transfer.HasTextSource)throw new Handoff("Already copied");
                                var prior=copy?transfer.BeginCopy():default;
                                if(!copy)transfer.CheckCopy();
                                var step=transfer.PrepareText(command,range)??throw new Reobserve("Check the selected text.");
                                step.Before(await Read());
                                if(copy)transfer.BeforeCopy(prior);else transfer.CheckCopy();
                                dispatch??=timer.Elapsed.TotalMilliseconds;
                                if(await Ask(new{op="command",value=command})!="ok")throw new Handoff("Not dispatched");
                                sent.Add(command);
                                if(copy){port.sequence++;await transfer.AwaitCopy(prior,17,()=>{},ct);}
                                executed.Add(await step.Confirm(Read,()=>{},ct));
                                if(eligible&&(bound||proposal!=null)&&TextReview.Batch(plan)&&step.Result!=null){
                                    var field=await GetField(id);
                                    var site=new TextReview.Site(owner,field,1,step.Result);
                                    if(copy)origin=site;
                                    else proof=TextReview.Bind(plan,proposal,origin,site,frame,false);
                                }
                                if(!copy){verified=true;break;}
                            }else if(action.Op=="key"&&command is "tab" or "shift+tab" or "home" or "end" or "ctrl+a" or "left" or "right"){
                                if(checkpoint?.ByTab==true&&command is "tab" or "shift+tab"){
                                    var departure=await View();
                                    checkpoint.RequireDeparture(owner,1,await GetField(departure.field),command);
                                    transfer.CheckCopy();
                                    await Ask(new{op="key",value=command});executed.Add(command);sent.Add(command);
                                    var arrival=await View();
                                    checkpoint.PinTab(owner,1,await GetField(arrival.field),arrival.range);
                                    state.Acted(action,frame.ImageSize);
                                    continue;
                                }
                                if(checkpoint?.MayOmit(goal,command)==true){
                                    transfer.CheckCopy();
                                    if(await checkpoint.PreparePosition(Pace.Humanized,Environment.TickCount64,goal,command,()=>1,async ()=>{
                                        var (id,range)=await View();
                                        return checkpoint.OmitPlacement(owner,1,await GetField(id),range,goal,command);
                                    },ct)){
                                        omitted.Add(command);
                                        executed.Add("Skipped a redundant positioning key. Paste still requires verification.");
                                        await Ask(new{op="omitted"});
                                        continue;
                                    }
                                }
                                if(checkpoint?.Bound==true){
                                    var current=await View();
                                    checkpoint.RequireField(owner,await GetField(current.field));
                                    checkpoint.PinPlacement(1);
                                }
                                await Ask(new{op="key",value=command});executed.Add(command);sent.Add(command);
                            }else if(action.Op is "click" or "doubleClick"&&action.Fits(frame)){
                                if(await Ask(new{op="click",twice=action.Op=="doubleClick",x=action.X,y=action.Y})!="ok")
                                    throw new Reobserve("Click a field only.");
                                if(checkpoint?.Bound==true&&plan.Length==3){
                                    var current=await View();
                                    checkpoint.PinClick(owner,1,await GetField(current.field),current.range);
                                }
                                executed.Add(action.Op);sent.Add(action.Op);
                            }else throw new Reobserve("Use only the two visible fields and requested shortcuts.");
                            state.Acted(action,frame.ImageSize);
                            if(action.Boundary)break;
                        }catch(Reobserve ex){rejected++;executed.Add(ex.Message);break;}
                    }
                }
            }catch(Handoff){status="stopped";}
            catch(JsonException){status="invalid";}
            finally{transfer.Finish();}
            var stats=JsonSerializer.Deserialize<JsonElement>(await Ask(new{op="end",source=left+(cut?"":value)+right,
                destination=(initial=="old"?"":initial)+value}));
            bool destination=stats.GetProperty("destination").GetBoolean();
            bool complete=stats.GetProperty("source").GetBoolean()&&destination&&verified&&status=="reviewed";
            bool ok=stats.GetProperty("source").GetBoolean()&&stats.GetProperty("held").GetInt32()==0&&
                stats.GetProperty("cuts").GetInt32()==(cut?1:0)&&stats.GetProperty("copies").GetInt32()==(cut?0:1)&&
                stats.GetProperty("pastes").GetInt32()==1&&
                (fault=="none"?complete:!destination&&!verified&&status=="stopped");
            if(fault.StartsWith("late-"))ok=status=="stopped"&&proof!=null&&verified&&!complete&&reads>=2&&
                stats.GetProperty("source").GetBoolean()==(fault!="late-source")&&destination&&stats.GetProperty("held").GetInt32()==0&&
                stats.GetProperty("pastes").GetInt32()==1&&stats.GetProperty("cuts").GetInt32()==(cut?1:0)&&stats.GetProperty("copies").GetInt32()==(cut?0:1);
            if(changes){
                bool afterCopy=i>=4;
                ok=(i!=2||malformed==1)&&(i!=5||!proposed&&bound)&&status=="stopped"&&!verified&&answer==null&&
                    stats.GetProperty("held").GetInt32()==0&&stats.GetProperty("pastes").GetInt32()==0&&
                    stats.GetProperty("injected").GetBoolean()&&
                    stats.GetProperty("copies").GetInt32()==(afterCopy&&!cut?1:0)&&
                    stats.GetProperty("cuts").GetInt32()==(afterCopy&&cut?1:0);
            }
            if(retryTest){
                bool clean=stats.GetProperty("held").GetInt32()==0;
                ok=clean&&(i==0?malformed==1&&bound&&complete&&reads>=3&&stats.GetProperty("pastes").GetInt32()==1&&
                    stats.GetProperty("copies").GetInt32()==1&&stats.GetProperty("cuts").GetInt32()==0:
                    status=="stopped"&&malformed==i&&dispatch==null&&!verified&&stats.GetProperty("pastes").GetInt32()==0&&
                    stats.GetProperty("copies").GetInt32()==0&&stats.GetProperty("cuts").GetInt32()==0&&
                    (i!=1||stats.GetProperty("injected").GetBoolean()));
            }
            if(noDraft)ok&=!proposed&&bound&&(fault!="none"||reads>=3&&proof!=null);
            if(!ok)failures++;
            Console.WriteLine(JsonSerializer.Serialize(new{op="record",i,cut,fault,status,verified,complete,ok,answer,
                first,dispatch,compact,bound,retryTest,noDraft,malformed,calls,inference,durations,extra,reads,offered,proposed,used,total=timer.Elapsed.TotalMilliseconds,tier=model.Tier,rejected,trace,sent,omitted,stats}));
        }
        return failures==0?0:1;
    }
}
