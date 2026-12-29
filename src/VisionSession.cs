using System.Diagnostics;
using System.Text.Json;
namespace DeskPilot;

// Counts for the whole turn are diagnostics. Only consecutive failures
// without a completed interaction should stop an otherwise healthy run.
internal sealed class RecoveryBudget
{
    internal const int Decisions=80,Actions=300;
    internal int StaleTotal{get;private set;}
    internal int RecheckTotal{get;private set;}
    internal int StaleStreak{get;private set;}
    internal int RecheckStreak{get;private set;}
    int invalid;
    public void Completed(string op){
        if(op is "move" or "see" or "wait" or "zoom")return;
        StaleStreak=RecheckStreak=HandbackStreak=invalid=0;
    }
    internal int HandbackTotal{get;private set;}
    internal int HandbackStreak{get;private set;}
    public bool RetryHandback(){HandbackTotal++;return ++HandbackStreak<=6;}
    public bool RetryCapture(){StaleTotal++;return ++StaleStreak<=8;}
    public bool RetryControl(){RecheckTotal++;return ++RecheckStreak<6;}
    public bool RetryInvalid()=>++invalid<=3;
    public static string? Summary(string raw){
        try{
            var plan=VisualAction.Parse(raw);
            return plan is [{Op:"done"} answer]?answer.Value:null;
        }catch(JsonException){return null;}
    }
}

// A provisional result is data, never an instruction. Ask for a second look
// in the same conversation before reporting an on-screen result.
internal sealed class ResultReview
{
    public string? Draft{get;private set;}
    public int Checks{get;private set;}
    Frame? reviewed;
    internal bool Identical(Frame? fresh)=>Draft!=null&&reviewed!=null&&fresh!=null&&
        fresh.Handle==reviewed.Handle&&fresh.Pid==reviewed.Pid&&fresh.Bounds==reviewed.Bounds&&
        fresh.ImageSize==reviewed.ImageSize&&fresh.Jpeg.AsSpan().SequenceEqual(reviewed.Jpeg);
    internal static bool CheckStart(int round,bool auto,bool observeOnly,bool permitScreen,bool hasView,bool resume)=>
        round==1&&auto&&!observeOnly&&permitScreen&&!hasView&&!resume;
    public bool Defer(string answer,bool hasView,int round,Frame? frame=null){
        if(!hasView||Draft!=null||round>=RecoveryBudget.Decisions||Checks>=2)return false;
        reviewed=frame;Draft=answer;Checks++;return true;
    }
    public void Continued(){Draft=null;reviewed=null;}
}

// The model connection failed. The desktop state and action receipts are intact.
internal sealed class ModelLost(Exception cause):Exception(cause.Message,cause);

// Retain only the digest of the most recent full view shared in this Terra thread.
internal sealed record SharedView(WindowContext Owner,Rectangle Bounds,Size Size,byte[] Digest,long At)
{
    internal static SharedView From(WindowContext ctx,Frame f,long now)=>
        new(ctx,f.Bounds,f.ImageSize,System.Security.Cryptography.SHA256.HashData(f.Jpeg),now);
    internal bool Eligible(WindowContext ctx,long now)=>ctx==Owner&&now-At is >=0 and <=90000;
    internal bool Matches(Frame f)=>f.Handle==Owner.Window&&f.Pid==Owner.Pid&&f.Bounds==Bounds&&f.ImageSize==Size&&
        System.Security.Cryptography.SHA256.HashData(f.Jpeg).AsSpan().SequenceEqual(Digest);
}

// One conversation, one visual policy and one executor for the entire session.
// No app or website supplies steps. A slot is an observed local window, never a model-supplied HWND.
internal sealed class VisionSession(Provider mode):IDisposable
{
    // These first steps do not depend on what the page currently looks like.
    internal static bool LayoutFree(VisualAction a)=>a.Op is "open" or "switch" or "see" or "wait" or "done" or "verified"||
        a.Op=="key"&&a.Value?.ToLowerInvariant() is "ctrl+l" or "ctrl+t" or "ctrl+n" or "alt+left" or "alt+right" or "f5" or "ctrl+r";
    readonly VisualModel model=new(mode);
    readonly CancellationTokenSource lifetime=new();
    readonly List<WindowContext> slots=[];
    readonly Queue<string> history=new();
    readonly List<string> receipts=[];
    WindowContext? current;
    (WindowContext Source, Rectangle Bounds, Cue Note)? guide;
    bool uncertainPaste;
    public string? PausedRequest{get;private set;}
    public nint ShowTarget{get;private set;}
    internal TokenUsage Total=>model.Meter.Total;
    internal TimeSpan ModelTime=>model.Meter.ModelTime;
    internal string Usage=>model.Meter.SessionLabel();
    SharedView? lastShared;
    internal void Warm()=>model.Warm(VisualAction.Instructions,lifetime.Token);
    internal bool ReadyFor(Provider choice)=>choice==mode&&!model.Failed;
    internal void Interrupt(){lastShared=null;model.Dispose();}
    public void Dispose(){lifetime.Cancel();model.Dispose();lifetime.Dispose();}
    int Bind(WindowContext target){
        int index=slots.FindIndex(x=>Desktop.SameOwner(x,target));
        if(index<0){
            if(slots.Count>=32)throw new Handoff("Window limit reached.");
            index=slots.Count;slots.Add(target);
        }else slots[index]=target;
        current=target;
        return index+1;
    }
    static readonly string[] launchers=AppSpec.All.Where(a=>a.Installed).Select(a=>a.Name).ToArray();
    internal async Task<string> Run(string request,WindowContext? source,bool resume,bool auto,bool context,bool guides,
        Pace pace,VideoMode video,nint owner,Action<string> log,Action<Cue> show,CancellationToken ct){
        var clock=Stopwatch.StartNew();
        var previousView=lastShared;
        lastShared=null;
        var desktop=new Desktop(ct,pace){HybridViews=mode.IsTerra()&&video==VideoMode.Hybrid};
        var human=pace==Pace.Humanized?new HumanInput():null;
        using var telemetry=desktop.ReportTo(log);
        ShowTarget=0;
        if(!resume){
            if(PausedRequest!=null)Remember(PausedRequest,"Interrupted. Check for partial edits.");
            receipts.Clear();uncertainPaste=false;
        }
        PausedRequest=request;
        var (observeOnly,preserveOthers)=InputRules.Scope(request,auto);
        bool permitScreen=!InputRules.NoScreen(request);
        var active=permitScreen?source??(resume||context?current:null):null;
        if(active?.Valid!=true)active=null;
        var operatorWindow=owner;
        var review=new ResultReview();
        int decisions=0,executed=0;
        long lastDispatch=0;
        VideoFeed? feed=null;
        Rectangle feedBounds=default;
        WindowContext? feedTarget=null;
        Frame? reviewCheck=null;
        bool justNavigated=false,fragment=false,forceImage=false;
        WindowContext? requestedRead=null;
        Frame? detail=null;WindowContext? detailContext=null;
        Bitmap? clip=null;
        bool pasted=uncertainPaste;
        var pointer=Cursor.Position;
        bool recover=false,handback=false,ours=false,restarted=false,sendCatalog=true;
        var known=Desktop.OpenWindows();
        long first=-1;
        var budget=new RecoveryBudget();
        var repeated=new Dictionary<string,int>();
        string Finish(string result){
            Remember(request,result);
            PausedRequest=null;
            return result;
        }
        void Receipt(string s){
            receipts.Add(s);
            if(receipts.Count>36)receipts.RemoveAt(0);
            log(s);
        }
        async Task Release(){
            if(feed!=null){await feed.DisposeAsync();feed=null;}
        }
        async Task<string> ReportLimit(string reason){
            await Release();
            ct.ThrowIfCancellationRequested();
            log("Limit: "+reason);
            // No capture, input or action dispatch is allowed in this branch.
            // The last decision is reserved for a text-only account of prior evidence.
            if(decisions==0||decisions>=RecoveryBudget.Decisions||mode==Provider.Api)return Finish(reason);
            var summaryRequest=JsonSerializer.Serialize(new{
                goal=request,reportOnly=true,observeOnly=true,screenAllowed=false,
                stopReason=reason,executed=receipts.TakeLast(12),lastImageIsCurrent=false
            });
            decisions++;
            var t=InteractionTiming.Now;
            var raw=await model.AskImages(VisualAction.Instructions,summaryRequest,[],ct);
            desktop.Metrics.Record("decision",t);
            ct.ThrowIfCancellationRequested();
            var partial=RecoveryBudget.Summary(raw);
            return Finish(partial==null?reason:reason+"\n\n"+partial);
        }
        try{
            model.PrepareSession(VisualAction.Instructions,lifetime.Token);
            if(active!=null){
                await desktop.Activate(active);
                operatorWindow=active.Window;
            }
            if(resume)Receipt("Resume. Inspect current state for partial edits. No clipboard replay.");
            while(decisions<RecoveryBudget.Decisions-1){
                int round=decisions+1;
                ct.ThrowIfCancellationRequested();
                try{
                    // Recovery runs inside the guarded loop so that a second
                    // interruption is handled the same way as the first.
                    if(handback){
                        handback=false;recover=false;
                        if(active?.Alive!=true){
                            await desktop.Idle(500);
                            // The task window may have closed. Continue with what it left in front.
                            if(active!=null)active=Desktop.Successor(active,known,ours);
                            if(active!=null)Bind(active);
                            operatorWindow=active?.Window??Desktop.Foreground();
                        }else{
                            active=await desktop.Regain(active,known,ours,log);
                            Bind(active);operatorWindow=active.Window;
                        }
                        ours=false;pointer=Cursor.Position;
                    }
                    if(recover){
                        recover=false;
                        // A dialog often appears just after the step that opened it, and
                        // hands focus back when it closes. Follow it without a timeout.
                        if(!Desktop.InFront(active!.Window)&&Desktop.Successor(active,known,ours) is {} opened){
                            active=opened;
                            log("Now in front   \u00b7   "+opened.Hint);
                        }
                        active=await desktop.Recover(active);
                        Bind(active);operatorWindow=active.Window;
                        pointer=Cursor.Position;
                    }
                    Frame? frame=null,priorViewport=null;
                    var readTarget=requestedRead;
                    requestedRead=null;
                    int? slot=null;
                    byte[][] images=[];
                    bool sameAsPrevious=false;
                    if(active!=null){
                        active=Desktop.Refresh(active);
                        slot=Bind(active);
                        var start=InteractionTiming.Now;
                        // The post-plan snapshot was captured after the model replied. If
                        // byte-identical, review in the same session without sending any
                        // new pixels. Changed views always go through the full sharing check.
                        var checkedFrame=reviewCheck;
                        reviewCheck=null;
                        bool reuse=mode.IsTerra()&&review.Identical(checkedFrame)&&
                            Desktop.SameOwner(active,feedTarget)&&checkedFrame!.SameWindow();
                        if(round==1&&!resume&&mode.IsTerra()&&previousView?.Eligible(active,Environment.TickCount64)==true){
                            var local=await desktop.Look(active,check:false);
                            sameAsPrevious=previousView.Matches(local);
                            if(sameAsPrevious)frame=local;
                        }
                        if(justNavigated&&fragment)await Task.Delay(830,ct);
                        frame??=reuse?checkedFrame!:await desktop.Look(active);
                        if(justNavigated){
                            justNavigated=false;
                            // Some pages paint their header before laying out or
                            // jumping to the requested section. Probe locally once.
                            bool empty=InputPacing.EmptyViewport(frame);
                            if(!empty&&readTarget==null){
                                await Task.Delay(165,ct);
                                var probe=await desktop.Look(active,check:false);
                                empty=!Frame.Similar(frame.Jpeg,probe.Jpeg,maxChanged:.025);
                            }
                            if(empty){
                                log("Waiting for page content before planning.");
                                // Waiting locally costs less than asking the model about a blank page.
                                for(int tries=0;tries<12&&empty;tries++){
                                    await Task.Delay(tries==0?220:300,ct);
                                    frame=await desktop.Look(active);
                                    empty=InputPacing.EmptyViewport(frame);
                                }
                            }
                        }
                        // A model-requested reading step is one bounded native wheel event.
                        // Only execute once on the same foreground owner, with fresh evidence
                        // before and after. Never carry it through recovery or to another window.
                        bool eligibleBrowser=auto&&active.App?.IsBrowser==true;
                        if(readTarget!=null&&InputPacing.ReadNext(Desktop.SameOwner(readTarget,active),eligibleBrowser,
                           observeOnly,permitScreen,frame.SameWindow()&&!reuse&&
                           !sameAsPrevious&&detail==null&&!InputPacing.EmptyViewport(frame),fragment,executed)){
                            ct.ThrowIfCancellationRequested();
                            if(Cursor.Position!=pointer)throw new InteractionChangedException("Interrupted before reading ahead.");
                            var wheel=new VisualAction("scroll",X:frame.ImageSize.Width*2/5,Y:frame.ImageSize.Height*2/3,Amount:-5);
                            var sent=InteractionTiming.Now;
                            await desktop.Pointer(active,frame,wheel,video==VideoMode.Hybrid);
                            pointer=Cursor.Position;
                            executed++;budget.Completed("scroll");lastDispatch=sent;
                            desktop.Metrics.Record("scroll",sent);
                            Receipt($"{executed} / scroll -5 ticks for paired reading / {clock.Elapsed.TotalSeconds:F2} s");
                            await InputPacing.Wheel(pace,Environment.TickCount64,null,ct);
                            if(human!=null)await Task.Delay(human.AfterAction(wheel),ct);
                            if(pace is not (Pace.Detailed or Pace.Humanized))await Task.Delay(95,ct);
                            desktop.Metrics.Record("wheel-ready",sent);
                            var second=await desktop.Look(active);
                            if(!Frame.Similar(frame.Jpeg,second.Jpeg,maxChanged:.008))priorViewport=frame;
                            frame=second;
                        }
                        desktop.Metrics.Record("see",start);
                        if(feed==null||!Desktop.SameOwner(active,feedTarget)||feedBounds!=(frame.Host??frame.Bounds)){
                            await Release();
                            var target=active;
                            feedTarget=target;feedBounds=frame.Host??frame.Bounds;
                            feed=new VideoFeed(target.Window,video,log,ct);
                            feed.Begin(feedBounds,target.Hint,()=>Desktop.InFront(target.Window)&&target.Alive);
                        }
                        var packet=reuse||sameAsPrevious||priorViewport!=null||frame.Host!=null||desktop.Hidden.Length>0?VisionPacket.Single(frame,"local review"):feed.Packet(frame,frame);
                        images=video==VideoMode.Sheet&&packet.Kind=="sheet"?[..packet.Images,frame.Jpeg]:packet.Images;
                        if(priorViewport!=null){
                            if(!priorViewport.SameWindow()||!active.Alive)
                                throw new StaleCapture("Window changed during paired reading.");
                            images=[priorViewport.Jpeg,frame.Jpeg];
                            log("Paired reading / two full views");
                        }
                        if(detail!=null&&frame.Bounds.Contains(detail.Bounds)&&detail.Handle==frame.Handle&&detail.Pid==frame.Pid&&Desktop.SameOwner(active,detailContext))
                            images=[detail.Jpeg,frame.Jpeg];
                    }
                    if(active!=null){
                        if(!frame!.SameWindow())throw new StaleCapture("Window changed before sending the observation.");
                        active=Desktop.Refresh(active);Bind(active);
                    }
                    // Never suppress requested detail, new motion or a forced "see" refresh.
                    bool duplicate=mode.IsTerra()&&active!=null&&frame!=null&&detail==null&&
                        images.Length==1&&lastShared?.Eligible(active,Environment.TickCount64)==true&&
                        !forceImage&&lastShared.Matches(frame);
                    forceImage=false;
                    bool unchangedReview=mode.IsTerra()&&review.Identical(frame);
                    if(unchangedReview||sameAsPrevious||duplicate){
                        images=[];
                        log("Fresh frame identical. Reusing the preceding image in this session.");
                    }
                    bool catalog=sendCatalog||!mode.IsTerra();
                    sendCatalog=false;
                    var payload=JsonSerializer.Serialize(new{
                        goal=request,round,remainingDecisions=RecoveryBudget.Decisions-round,resume,sameAsPrevious=sameAsPrevious||duplicate,unchangedReview,reviewDraft=review.Draft,observeOnly,preserveOthers,guideAllowed=guides,screenAllowed=permitScreen,
                        date=DateTime.Today.ToString("yyyy-MM-dd"),launchers=catalog?launchers:null,
                        windows=slots.Select((v,i)=>new{slot=i+1,app=v.Hint,available=v.Valid}).Where(x=>x.available),
                        activeSlot=slot,activeApp=active?.Hint,image=frame==null?null:new[]{frame.ImageSize.Width,frame.ImageSize.Height},
                        pairedViews=priorViewport!=null,detailFirst=detail!=null&&images.Length>1&&images[0]==detail.Jpeg,keys=catalog?Chords.All.Keys:null,
                        captureAllowed=InputRules.Capture(request)&&clip==null&&!pasted,pasteReady=clip!=null&&InputRules.Paste(request),pasted,
                        previousGuide=guide?.Note.Message,previous=catalog||mode==Provider.Api?history.ToArray():null,
                        executed=receipts.TakeLast(16),lastImageIsCurrent=true
                    });
                    detail=null;
                    pointer=Cursor.Position;
                    var planStart=InteractionTiming.Now;
                    decisions++;
                    // Only for exact follow-ups, plan from already shared evidence
                    // while checking the protected fields. No new pixels are sent.
                    // Never act or report unless both tasks succeed.
                    using var approachLife=CancellationTokenSource.CreateLinkedTokenSource(ct);
                    Task<Point>? approach=null;
                    VisualAction? predicted=null;
                    long prefixAt=0;
                    Task<Frame>? validation=sameAsPrevious?desktop.Look(active!):null;
                    var stream=new PlanStream(()=>desktop.Metrics.Record("first-delta",planStart),a=>{
                        prefixAt=InteractionTiming.Now;
                        bool enabled=auto&&!observeOnly&&permitScreen&&video==VideoMode.Hybrid&&
                            (validation==null||validation.IsCompletedSuccessfully&&previousView!.Matches(validation.Result))&&
                            !unchangedReview&&!duplicate&&review.Draft==null&&
                            executed<RecoveryBudget.Actions&&!ct.IsCancellationRequested;
                        if(active==null||frame==null||!PlanStream.CanApproach(a,enabled,frame)||
                           !Desktop.InFront(operatorWindow)||Cursor.Position!=pointer)return;
                        predicted=a;
                        approach=desktop.Approach(active,frame,a,approachLife.Token);
                    });
                    async Task<string> Plan(){
                        string result;
                        try{
                            result=await model.AskImages(VisualAction.Instructions,payload,images,ct,stream);
                        }catch(Exception e){
                            approachLife.Cancel();
                            if(approach!=null)await ((Task)approach).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
                            if(e is TimeoutException or InvalidOperationException or IOException or JsonException&&
                               !ct.IsCancellationRequested)throw new ModelLost(e);
                            throw;
                        }
                        long complete=InteractionTiming.Now;
                        desktop.Metrics.Record("decision",planStart,complete);
                        if(prefixAt!=0)desktop.Metrics.Record("prefix-lead",prefixAt,complete);
                        if(approach!=null){
                            // An approach is only a head start. If it was interrupted, the
                            // ordinary checked movement below starts again.
                            await ((Task)approach).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
                            pointer=approach.IsCompletedSuccessfully?approach.Result:Cursor.Position;
                            desktop.Metrics.Record("approach-lead",prefixAt,complete);
                        }
                        if(decisions==1&&model.Tier!=null)log("Codex inference / "+model.Tier);
                        return result;
                    }
                    Task? reading=human!=null&&frame!=null&&active?.App?.IsBrowser==true&&
                        !duplicate&&!unchangedReview&&!sameAsPrevious&&review.Draft==null
                        ?Task.Delay(human.ReadingMilliseconds(frame),ct):null;
                    var planning=Plan();
                    // Never leave the plan running unobserved if the pause is cancelled.
                    if(reading!=null)await Task.WhenAll(planning,reading);
                    if(validation!=null){
                        await Task.WhenAll(planning,validation);
                        if(!previousView!.Matches(await validation))
                            throw new StaleCapture("Screen changed during follow-up validation.");
                    }
                    var reply=await planning;
                    if(mode.IsTerra()&&frame!=null&&images.Length>0&&images[^1]==frame.Jpeg)
                        lastShared=SharedView.From(active!,frame,Environment.TickCount64);
                    ct.ThrowIfCancellationRequested();
                    if(Cursor.Position!=pointer){
                        // The user nudged the mouse while the model was thinking. Wait for
                        // them, then keep the plan if the screen still matches it.
                        await desktop.Idle(350);
                        pointer=Cursor.Position;
                    }
                    if(!Desktop.InFront(operatorWindow))throw new InteractionChangedException("Focus changed while planning.");
                    if(active!=null){
                        if(!active.Alive||!frame!.SameWindow())throw new StaleCapture("View changed while planning. Discarded the plan.");
                        active=Desktop.Refresh(active);Bind(active);
                    }
                    VisualAction[] actions;
                    try{
                        actions=VisualAction.ExpandVisit(VisualAction.Parse(reply),active?.App?.IsBrowser==true);
                        if(predicted!=null&&predicted!=actions[0])
                            throw new Reobserve("Plan changed during approach. No click or key sent.");
                        if(actions[0].Op=="verified"&&(review.Draft==null||frame==null))throw new JsonException();
                    }
                    catch(JsonException){
                        if(!budget.RetryInvalid())return await ReportLimit("Stopped after repeated invalid plans. No further input sent.");
                        Receipt("Invalid batch. No command committed. Choose ONE command in a JSON array. Check the allowed keys, field names and numeric ranges.");continue;
                    }
                    if(unchangedReview&&actions.Any(a=>!a.Read)){
                        review.Continued();
                        Receipt("Inspect a fresh shared view before continuing. No input sent.");
                        continue;
                    }
                    if(actions.Any(a=>!a.Read)&&(observeOnly||!permitScreen))
                        throw new Handoff("Observation only. No changes made.");
                    Frame? checkedAfterPlan=null;
                    if(active!=null){
                        if(!frame!.SameWindow())throw new StaleCapture("View changed before action.");
                        // Navigation shortcuts and finished answers survive an advert or a repaint.
                        if(actions[0].Op=="done"&&review.Draft==null)checkedAfterPlan=await desktop.Look(active,check:false);
                        else if(!actions[0].Pointer&&!LayoutFree(actions[0])){
                            // WGC is local validation only. Never use its pixels as new model evidence.
                            bool live=video==VideoMode.Hybrid&&actions[0].Op is ("key" or "type");
                            var fresh=live?await desktop.VerifyLive(active,frame,actions[0]):await desktop.Look(active,check:false);
                            checkedAfterPlan=fresh;
                            if(!Desktop.Stable(frame,fresh,actions[0]))throw new Reobserve("Layout changed while planning.");
                        }
                    }
                    log($"Decision {decisions}   ·   {actions.Length} actions   ·   {model.Meter.Last.Total:N0} tokens");
                    if(actions[0].Op=="verified")return Finish(review.Draft!);
                    if(actions[0].Op=="done"){
                        if(ResultReview.CheckStart(round,auto,observeOnly,permitScreen,frame!=null,resume)){
                            Receipt("No action attempted yet. If the request needs research or computer work, start with an available launcher now. Use safe assumptions. If the user only needs a direct answer, prior evidence suffices or interaction is inappropriate, return done.");
                            continue;
                        }
                        if(!review.Defer(actions[0].Value!,frame!=null,round,frame))return Finish(actions[0].Value!);
                        reviewCheck=checkedAfterPlan;
                        Receipt(executed==0&&auto&&!observeOnly?
                            "Nothing has been done on the computer yet. If the goal asks for work or current information, start it now with an available launcher. Never report failure before trying. Finish only if the visible evidence already answers the goal.":
                            "Verify the proposed answer against fresh evidence. Correct errors or continue looking for missing evidence.");
                        continue;
                    }
                    review.Continued();
                    bool launchAddress=false;
                    known=Desktop.OpenWindows();
                    ours=false;
                    for(int i=0;i<actions.Length;i++){
                        var a=actions[i];
                        ct.ThrowIfCancellationRequested();
                        if(!Desktop.InFront(operatorWindow)||Cursor.Position!=pointer)throw new InteractionChangedException("Input interrupted.");
                        if(a.Op=="see"){forceImage=true;break;}
                        if(preserveOthers&&active?.App?.LocalEditor==true&&a.Op=="key"&&
                           string.Equals(a.Value,"ctrl+a",StringComparison.OrdinalIgnoreCase))
                            throw new Reobserve("Select only the requested part. Keep all unrelated content intact.");
                        if(a.Op=="wait"){
                            if(frame==null||active==null)await Task.Delay(a.Amount!.Value,ct);
                            else{
                                long until=clock.ElapsedMilliseconds+a.Amount!.Value;
                                var before=VideoFeed.Thumbnail(frame);
                                do{
                                    await Task.Delay(70,ct);
                                    if(!active.Valid||frame.Host==null&&feed?.LatestCheck(frame.Bounds) is {} shot&&
                                       !Frame.Similar(before.Jpeg,shot.Jpeg,maxChanged:.018))break;
                                }while(clock.ElapsedMilliseconds<until);
                            }
                            break;
                        }
                        if(!a.Read&&executed>=RecoveryBudget.Actions)return await ReportLimit("Action limit reached. Check partial results.");
                        if(!a.Read&&first<0)first=clock.ElapsedMilliseconds;
                        if(a.Op is "open" or "switch"){
                            await Release();
                            if(a.Op=="open"){
                                var app=AppSpec.ByName(a.Value)!;
                                if(!launchers.Contains(app.Name))throw new Reobserve("Launcher unavailable.");
                                if(app.Name=="Microsoft Store"&&!InputRules.Software(request))
                                    throw new Reobserve("The goal does not ask to install software. Use what is available, or finish the rest and say what is missing.");
                                if(repeated.ContainsKey("open:"+app.Name))throw new Reobserve("Already launched. Use an existing slot.");
                                nint h;
                                try{h=await desktop.OpenApp(app,operatorWindow);}
                                catch(InvalidOperationException e)when(e is not (InteractionChangedException or ControlLostException)){
                                    repeated["open:"+app.Name]=1;
                                    throw new Reobserve(app.Name+" could not be opened. Use another available program, or finish the rest and say so.");
                                }
                                active=Desktop.IdentifyContext(h)??throw new Reobserve("Could not verify this window.");
                                repeated["open:"+app.Name]=1;
                            }else{
                                if(a.Slot!.Value>slots.Count||!slots[a.Slot.Value-1].Valid)throw new Reobserve("Slot unavailable.");
                                active=slots[a.Slot.Value-1];
                                await desktop.Activate(active);
                            }
                            operatorWindow=active.Window;
                            Receipt($"{a.Op}   ·   {active.Hint}   ·   slot {Bind(active)}   ·   {clock.Elapsed.TotalSeconds:F2} s");
                            executed++;budget.Completed(a.Op);
                            if(i!=0||!desktop.NewWindow||active.App?.IsBrowser!=true||!InputPacing.LaunchAddress(actions))break;
                            // No blind pointer steps or unrestricted text after a launch. Verify
                            // a fresh normal browser window and the real address field first.
                            frame=await desktop.Look(active);
                            launchAddress=true;
                            continue;
                        }
                        if(active==null||frame==null)throw new Reobserve("No active view. Choose a launcher or available window.");
                        if(!a.Fits(frame))throw new Reobserve("Point outside image.");
                        if(a.Op is "highlight" or "tint"){
                            if(!guides)return Finish("Visual guides are off.");
                            Cue note;
                            if(a.Op=="tint"&&InputRules.Guide(request)&&guide is {} old&&old.Source==active&&old.Bounds==frame.Bounds)
                                note=old.Note with{Background=Geometry.Tint(a.Color)};
                            else if(a.Op=="highlight"&&InputRules.Guide(request))
                                note=new(Geometry.Zone(frame,a.Box)!.Value,a.Value!,Animate:true,Background:Geometry.Tint(a.Color));
                            else throw new Reobserve("No matching guide request.");
                            guide=(active,frame.Bounds,note);show(note);ShowTarget=active.Window;
                            Receipt($"Guide   ·   {note.Target}   ·   {note.Background?.Name??"default"}");
                            return Finish(note.Message);
                        }
                        if(a.Op is "capture" or "zoom"){
                            var box=Geometry.Zone(frame,a.Box)!.Value;
                            var region=await desktop.Look(active,box);
                            if(a.Op=="zoom"){detail=region;detailContext=active;Receipt("Inspect enlarged detail and full view.");break;}
                            if(clip!=null||pasted||!InputRules.Capture(request))throw new Handoff("No capture authorized.");
                            using var bitmap=new Bitmap(new MemoryStream(region.Jpeg));
                            clip=new Bitmap(bitmap);Receipt($"Captured   ·   {clip.Width} × {clip.Height}");
                            if(!InputRules.Paste(request)){
                                Clipboard.SetImage(clip);clip.Dispose();clip=null;pasted=uncertainPaste=true;
                                Receipt("Copied capture to clipboard.");
                            }
                            continue;
                        }
                        if(a.Op=="paste"&&(!InputRules.Paste(request)||clip==null||pasted))throw new Handoff("No pending image transfer.");
                        if(!active.Alive||!frame.SameWindow())throw new Reobserve("Window changed before action.");
                        // A later pointer action still has to match its original image. Hands.Pointer
                        // compares the whole layout and the exact next target during approach.
                        if(a.Op=="paste")uncertainPaste=true;
                        var stamp=InteractionTiming.Now;
                        if(lastDispatch>0)desktop.Metrics.Record("action-gap",lastDispatch,stamp);
                        lastDispatch=stamp;
                        ours=true;
                        if(a.Pointer)await desktop.Pointer(active,frame,a,video==VideoMode.Hybrid);
                        else await desktop.Keyboard(active,a,clip,a.Op=="type"&&(launchAddress||
                            active.App?.IsBrowser==true&&InputPacing.AddressSequence(actions,i-1)));
                        if(a.Op=="paste"){clip!.Dispose();clip=null;pasted=true;}
                        if(a.Pointer)pointer=Cursor.Position;
                        executed++;budget.Completed(a.Op);
                        desktop.Metrics.Record(a.Op,stamp);
                        if(a.ReadAhead)log("Paired reading requested");
                        string extra=a.Op switch{
                            "key"=>a.Value!, "type"=>a.Value!.Length+" chars", "scroll"=>a.Amount+" ticks", _=>""
                        };
                        Receipt($"{executed}   ·   {a.Op} {extra}   ·   {clock.Elapsed.TotalSeconds:F2} s");
                        bool consecutive=i+1<actions.Length&&a.Op=="click"&&actions[i+1].Op=="click";
                        long sentAt=Environment.TickCount64;
                        if(a.Op=="scroll"){
                            await InputPacing.Wheel(pace,sentAt,feed,ct);
                            if(human!=null)await Task.Delay(human.AfterAction(a),ct);
                            desktop.Metrics.Record("wheel-ready",stamp);
                        }else{
                            await Task.Delay(InputPacing.Delay(a,pace,consecutive),ct);
                            if(human!=null)await Task.Delay(human.AfterAction(a),ct);
                        }
                        if(!Desktop.InFront(operatorWindow)){
                            if(Cursor.Position==pointer&&Desktop.Successor(active,known,true) is {} next){
                                active=next;operatorWindow=active.Window;
                                Receipt($"Now in front   ·   {next.Hint}   ·   slot {Bind(next)}");
                                break;
                            }
                            throw new InteractionChangedException("Focus changed. Check partial work.");
                        }
                        if(a.Boundary||i+1==actions.Length){
                            if(a.Op=="key"&&a.Value=="enter"&&active.App?.LocalEditor==true&&i+1<actions.Length&&
                               actions[i+1].Op=="type"&&active.Alive&&frame.SameWindow())continue;
                            if(a.Boundary&&a.Op=="key")await Task.Delay(170,ct);
                            if(active.App?.IsBrowser==true&&InputPacing.Navigation(a)){
                                // An address commit often replaces the tab title twice (URL, then title).
                                // Give it a short settling window before spending a model turn on a placeholder.
                                justNavigated=true;
                                fragment=InputPacing.FragmentBefore(actions,i);
                                await InputPacing.NavigationReady(active,pointer,sentAt,ct);
                                if(a.ReadAhead&&InputPacing.AddressSequence(actions,i-2)&&
                                   Uri.TryCreate(actions[i-1].Value,UriKind.Absolute,out var address)&&address.Scheme=="https")
                                    requestedRead=Desktop.Refresh(active);
                            }else if(active.App?.IsBrowser==true&&a.Op=="click"){
                                await InputPacing.SettleClick(active,pointer,sentAt,a.ReadAhead||desktop.FollowedLink,ct);
                                var settled=Desktop.Refresh(active);
                                fragment=false;
                                justNavigated=settled!=active;
                                active=settled;Bind(active);
                                if(a.ReadAhead&&justNavigated)requestedRead=settled;
                            }
                            break;
                        }
                        if(!active.Valid&&a.Op=="key"&&a.Value=="ctrl+t"){
                            active=Desktop.Refresh(active);Bind(active);
                                frame=await desktop.Look(active);
                        }
                        if(!active.Alive||!frame.SameWindow())throw new StaleCapture("Window changed after input. Check the result before doing anything else.");
                        // An address bar changes the suggestions panel on focus.
                        // The next type must prove address-field focus and the following
                        // Enter requires an exact readback even if the page looks unchanged.
                        if(active.App?.IsBrowser==true&&InputPacing.AddressSequence(actions,i))continue;
                        if(a.Op=="type"&&(launchAddress||active.App?.IsBrowser==true&&InputPacing.AddressSequence(actions,i-1))){
                            if(!desktop.TypedAddress||!await desktop.AddressReady(active,a.Value!)){
                                log($"Address read-back differs ({desktop.AddressNote}).");
                                if(!desktop.TypedAddress||!await desktop.StillInAddress(active,desktop.TypedInto))
                                    throw new Reobserve("Inspect the typed address before navigating.");
                                // Remove any appended suggestion, then open what was typed.
                                await desktop.Keyboard(active,new("key","delete"),null);
                            }
                        }else if(!actions[i+1].Pointer&&frame.Host==null&&feed?.LatestCheck(frame.Bounds) is {} live&&
                           !Frame.Similar(VideoFeed.Thumbnail(frame).Jpeg,live.Jpeg,maxChanged:.15))
                        {
                            // Suggestions can repaint the page. Only proceed with an address-bar commit
                            // after independently verifying the exact value, owner and focus.
                            if(!desktop.TypedAddress||!InputPacing.AddressCommit(a,actions[i+1])||
                                !await desktop.AddressReady(active,a.Value!))
                                throw new Reobserve("Screen changed during batch.");
                        }
                    }
                }catch(StaleCapture ex)when(active!=null){
                    // This path only reacquires evidence. Action receipts and paste state survive.
                    detail=null;detailContext=null;
                    await Release();
                    bool retry=budget.RetryCapture();
                    log($"Capture recovery {budget.StaleStreak} since last action. Total {budget.StaleTotal}.");
                    if(!retry)return await ReportLimit("Window unstable for nine checks without progress. Partial results only.");
                    Receipt("Reobserve   \u00b7   "+ex.Message);
                    recover=true;
                }catch(InteractionChangedException ex){
                    // A moved mouse or a new window interrupts the step, not the task.
                    ct.ThrowIfCancellationRequested();
                    detail=null;detailContext=null;requestedRead=null;reviewCheck=null;
                    await Release();
                    if(!budget.RetryHandback())return await ReportLimit("Interrupted repeatedly without progress. "+ex.Message);
                    Receipt("Interrupted   ·   "+ex.Message+" Check for partial input before continuing.");
                    handback=true;
                }catch(ModelLost ex){
                    ct.ThrowIfCancellationRequested();
                    if(restarted||!model.Restart(lifetime.Token))
                        throw new InvalidOperationException(ex.Message,ex);
                    restarted=sendCatalog=true;
                    lastShared=null;reviewCheck=null;review.Continued();
                    Receipt("Model connection restarted. Earlier images are unavailable. Continue from the current screen and these receipts.");
                }catch(Reobserve ex){
                    if(!budget.RetryControl())return await ReportLimit("Repeated checks without progress. "+ex.Message);
                    Receipt("Recheck   ·   "+ex.Message);
                    await Task.Delay(210,ct);
                }
            }
            return await ReportLimit("Decision limit reached. Partial results only.");
        }catch(Handoff ex){return Finish(ex.Message);}
        finally{
            clip?.Dispose();await Release();
            log($"Run   ·   {decisions} decisions   ·   {executed} actions   ·   {budget.RecheckTotal} rechecks, {budget.StaleTotal} stale views, {budget.HandbackTotal} interruptions, {desktop.BlindSteps} unread   ·   first dispatch {(first<0?"n/a":first+" ms")}");
        }
    }
    void Remember(string request,string result){
        history.Enqueue(request+" → "+result[..Math.Min(1100,result.Length)]);
        while(history.Count>5)history.Dequeue();
    }
}

