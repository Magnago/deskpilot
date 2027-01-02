namespace DeskPilot;

internal enum AttentionTask { Orient, Locate, Compare, Study, Transcribe, Compose, Calculate, Edit }
internal enum RecoveryCause { None, Interrupted, Layout, Control, InvalidPlan, Connection, NoEffect, RepeatedRoute }

// Owned by one VisionSession. Never persist screen pixels, text, keystrokes or exact coordinates.
// The planner gets only advisory cues. No remembered action can authorize input or skip a check.
internal sealed class SessionBehavior
{
    sealed class Scene(WindowContext owner,Size size,SceneMap map)
    {
        internal readonly WindowContext Owner=owner;
        internal readonly Size Size=size;
        internal readonly SceneMap Map=map;
        internal int Visits,LastEpisode=-1;
        internal string? Useful;
        internal byte[]? LearnedDigest;
        internal AttentionTask LearnedOn;
        internal bool Matches(WindowContext window,Size size,SceneMap view)=>
            Owner==window&&size==Size&&Map.Matches(view);
    }
    // A coarse sweep and a finer adjustment in the same direction are
    // different attempts. Only repeated wheel amounts count as unchanged.
    readonly record struct Attempt(string Op,int? Region,int Cell,int WheelAmount);
    readonly List<Scene> scenes=[];
    // At most four single-click transitions within one request. Do not store
    // text, pixel positions, or any sequence that can be replayed.
    readonly Queue<(Scene From,Scene To,int Cell)> route=new();
    // Only consecutive, individually observed wheel gestures qualify.
    // Opposite directions can be ordinary fine adjustment. Demand two
    // full round trips to the very same pixels before suggesting a change.
    byte[]? readStart,readEnd;
    int readSteps,readDirection;
    void ForgetScroll(){
        readStart=readEnd=null;
        readSteps=readDirection=0;
    }
    // A single observed wheel transition with changed pixels can inform the
    // next reading interval. Never infer progress from a requested amount.
    internal int ReadingDirection=>Cause==RecoveryCause.None&&!batch&&pending==null?readDirection:0;
    bool AlternatingScroll(byte[]? before,byte[] after,int amount){
        int direction=Math.Sign(amount);
        if(before==null||direction==0||before.AsSpan().SequenceEqual(after)){
            ForgetScroll();return false;
        }
        if(readSteps==0||direction==readDirection||!before.AsSpan().SequenceEqual(readEnd)||
           !after.AsSpan().SequenceEqual(readStart))readSteps=0;
        readStart=before;readEnd=after;readDirection=direction;
        return ++readSteps>=4;
    }
    internal bool NeedsOrientation{get;private set;}
    bool Repeated(Scene from,Scene to,Attempt action){
        if(action.Op!="click"||to==from||action.Cell<0){
            route.Clear();return false;
        }
        if(route.Count>0&&route.Last().To!=from)route.Clear();
        route.Enqueue((from,to,action.Cell));
        if(route.Count>4)route.Dequeue();
        if(route.Count!=4)return false;
        var path=route.ToArray();
        return path[0]==path[2]&&path[1]==path[3];
    }
    readonly Func<long> clock;
    long last;
    Scene? scene;
    readonly SessionEffort effort=new();
    readonly WindowWork work=new();
    readonly WindowVisits visits=new();
    internal ReturnCue ReturnStatus=>visits.Cue;
    bool Returning=>ReturnStatus!=ReturnCue.None;
    internal SessionStyle Style{get;}
    internal WorkPriority Priority{get;private set;}
    internal bool InspectScroll{get;private set;}
    internal bool Reversing(int direction)=>lastDirection*direction<0;
    internal static WorkPriority PriorityOf(string goal)=>
        InputRules.Has(goal,@"exact(?:ly)?|preserve|only the requested part|careful(?:ly)?|verbatim|exatamente|preserv\w*")?WorkPriority.Precise:
        InputRules.Has(goal,@"urgent(?:ly)?|quickly|asap|urgente|rapidamente")?WorkPriority.Prompt:WorkPriority.Normal;
    int strain,failures,unchanged;
    int scrolls,edits,presses;
    bool reassess,checkingEntry;
    // A streaming prefix may propose a click before the full edit review.
    // Keep the cursor still until the complete next decision is available.
    internal bool AllowApproach=>!Careful&&!checkingEntry&&!Returning&&!work.EarlierEdit(lastWindow);
    int lastDirection;
    internal double Effort=>effort.Level;
    Attempt? pending,previous;
    int episode;
    bool batch;
    string feedback="None";
    int[] changed=[];
    int[] examined=[];
    SceneMap? lastMap;
    WindowContext? lastWindow,priorWindow;
    int requestId;
    bool justSwitched;
    internal HumanInput Hands{get;}
    internal AttentionTask Intent{get;private set;}
    internal RecoveryCause Cause{get;private set;}
    internal int Requests=>requestId;
    internal int Stored=>scenes.Count;
    internal int Visits=>scene?.Visits??0;
    internal int Load=>Math.Clamp(strain+effort.Band,0,6);
    internal bool Careful=>Cause!=RecoveryCause.None||Load>=4||reassess;
    // Local motor timing only. Never clear the planner's recovery state.
    internal bool CanResumeRhythm=>Cause is RecoveryCause.Control or RecoveryCause.None&&
        Intent is AttentionTask.Transcribe or AttentionTask.Compose&&Load<4&&!reassess&&!Rethink;
    // Only the timing of an already verified, continuing insertion can
    // settle. Pending work, permission and approach policy remain unchanged.
    bool ReadyForInsertionTiming=>lastWindow!=null&&Cause==RecoveryCause.None&&!Rethink&&
        Intent is AttentionTask.Transcribe or AttentionTask.Compose&&Priority!=WorkPriority.Precise&&
        !work.UnresolvedWrite(lastWindow);
    internal bool CanCoordinateInsertion=>Load<6&&ReadyForInsertionTiming;
    // A stable return can retain the motor rhythm under load. This grants
    // neither permission to write nor permission to overlap two keys.
    internal bool CanTimeBusyReturn=>Load>=4&&Intent==AttentionTask.Transcribe&&
        ReadyForInsertionTiming&&!Returning&&!justSwitched&&!NeedsOrientation&&changed.Length==0&&
        Visits>=2&&work.EarlierEdit(lastWindow);
    internal bool Rethink=>failures>=2||unchanged>=2||Cause==RecoveryCause.RepeatedRoute;
    internal SessionBehavior(int? seed=null,Func<long>? clock=null){
        this.clock=clock??(()=>Environment.TickCount64);
        int chosen=seed??System.Security.Cryptography.RandomNumberGenerator.GetInt32(int.MinValue,int.MaxValue);
        Style=SessionStyle.FromSeed(chosen);
        Hands=new HumanInput(chosen,this.clock){Behavior=this};
    }
    internal static AttentionTask Classify(string goal){
        if(InputRules.Has(goal,@"\b(compare|contrast|differences?|compar\w*|diferenças?)\b"))return AttentionTask.Compare;
        if(InputRules.Has(goal,@"\b(calculate|compute|total cost|multiply|calcule|somar|calcular)\b"))return AttentionTask.Calculate;
        if(InputRules.Has(goal,@"\b(edit|replace|correct|revise|substitua|edite|corrija)\b"))return AttentionTask.Edit;
        if(InputRules.Has(goal,@"\b(summar\w*|read|explain|analys\w*|analyz\w*|leia|resum(?:a|o|ir)|explique)\b"))return AttentionTask.Study;
        if(InputRules.Has(goal,@"\b(copy|transcribe|enter|fill|type|typing|copi\w*|preencha|digite)\b"))return AttentionTask.Transcribe;
        if(InputRules.Has(goal,@"\b(write|draft|compose|escreva|redija)\b"))return AttentionTask.Compose;
        if(InputRules.Has(goal,@"\b(find|locate|search|price|look up|select|choose|selecione|procure|busque|pesquise|pesquisar|preço|encontre)\b"))return AttentionTask.Locate;
        return AttentionTask.Orient;
    }
    internal static bool ReadingGesture(AttentionTask task,string goal)=>
        task is AttentionTask.Study or AttentionTask.Locate or AttentionTask.Compare&&
        !InputRules.Has(goal,@"ticks?|notches?|detents?|exactly \d+|exatamente \d+|\d+ (?:times|vezes|passos|cliques|rolagens|lines|linhas|pages|páginas)");
    internal TaskCadence? Target{get;private set;}
    // Every other page. Kept on resume, so nothing already read is read again.
    internal ScreenReading? Screen{get;private set;}
    internal double RoutineScale=>!Careful&&Priority!=WorkPriority.Precise&&Target!=null?Target.RoutineScale:1;
    // Working through material on screen, even when no verb says "read".
    internal static bool Reads(AttentionTask task,string goal)=>
        task is AttentionTask.Study or AttentionTask.Compare or AttentionTask.Calculate||task==AttentionTask.Orient&&
        InputRules.Has(goal,@"\b(review|evaluate|assess|rate|judge|guidelines?|instructions?|articles?|passages?|documents?|reports?|responses?|essays?|chapters?|questions?|revis(?:e|ar)|avali(?:e|ar)|diretrizes|instruções|artigos?|trechos?|documentos?|relatórios?|respostas?|perguntas?)\b");
    // Needing evidence from a page does not mean reading every word of
    // every visible pane. Reserve document timing for explicit prose reads.
    internal static bool DocumentRead(string goal){
        if(goal.Length is 0 or >4096)return false;
        if(ReadingExtent.Requested(goal,TaskCadence.ReadLength(goal)))return true;
        if(InputRules.Has(goal,@"\b(?:only|skip|skim|excerpt|ignore|look up|find|apenas|somente|pule|ignore|localize|encontre)\b"))return false;
        return TabChecklist.DetailedRead(goal)||InputRules.Has(goal,
            @"\b(?:read|summarize|summarise)\s+(?:(?:the|this|that|a|another|entire|whole|full|complete|following|attached|current|all|both|these)\s+){0,4}(?:articles?|reports?|passages?|documents?|papers?|texts?|chapters?|essays?|manuals?|stories|story|instructions?|guidelines?)\b"+
            @"|\b(?:leia|resuma)\s+(?:(?:o|a|os|as|este|esta|esses|estas|todo|toda|um|uma|outro|outra)\s+){0,4}(?:artigos?|relat[oó]rios?|trechos?|documentos?|textos?|cap[ií]tulos?|ensaios?|instruções|diretrizes)\b");
    }
    // The page turned out to be a long text. Only then does it get document timing.
    internal void StartLongText(string goal)=>Target??=TaskCadence.AtNaturalPace(clock,Intent,goal);
    internal void StartPageReview(AttentionTask kind,string goal){
        Intent=kind;
        InspectScroll=true;
        Target??=TaskCadence.AtNaturalPace(clock,kind,goal);
    }
    internal void Begin(string goal,bool resume,int targetSeconds=0,bool natural=false){
        Rest();
        if(!resume){
            priorWindow=lastWindow;
            requestId++;
            Intent=Classify(goal);
            Priority=PriorityOf(goal);
            InspectScroll=ReadingGesture(natural&&Reads(Intent,goal)?AttentionTask.Study:Intent,goal);
            work.Begin(requestId);
            visits.Begin(requestId);
            failures=unchanged=0;
            Cause=RecoveryCause.None;
            episode++;
            scrolls=edits=presses=lastDirection=0;checkingEntry=false;
            ForgetView();
        }else Trouble(RecoveryCause.Interrupted);
        // A resumed read keeps what was already read in this same request.
        if(!(resume&&natural&&Target is {Natural:true}))
            Target=targetSeconds>0?new(targetSeconds,clock,Intent,resume||!InspectScroll?"":goal)
                :natural&&DocumentRead(goal)?TaskCadence.AtNaturalPace(clock,Intent,goal):null;
        if(!natural)Screen=null;
        else if(!resume||Screen==null)Screen=new(Intent,goal,Style.Patience);
        // Even on resume, a current observation is required.
        scene=null;
    }
    void ForgetView(){
        route.Clear();ForgetScroll();NeedsOrientation=false;
        pending=previous=null;
        changed=[];examined=[];lastMap=null;lastWindow=null;
        feedback="None";batch=justSwitched=reassess=false;
    }
    void Rest(){
        long t=clock();
        long idle=t-last;
        effort.Recover(t);
        if(idle>=60000){strain=0;Hands.Rest();}
        else if(idle>=15000)strain=Math.Max(0,strain-1);
        if(idle>600000){
            work.Clear();visits.Clear();
            scenes.Clear();scene=null;ForgetView();unchanged=0;priorWindow=null;
            presses=edits=scrolls=lastDirection=0;
        }
        last=t;
    }
    internal bool RepeatedPassage{get;private set;}
    // Sample only the opening view or a single downward wheel gesture.
    internal int? ReadingProbe=>Target!=null&&Cause==RecoveryCause.None&&!batch&&
        (pending==null&&Target.CanSample(0)||pending is {Op:"scroll",WheelAmount:<0}&&Target.CanSample(-1))?
        (pending==null?0:-1):null;
    internal void Observe(WindowContext owner,Frame frame,ReadingExtent.Position? position=null){
        Rest();
        work.Observe(owner);
        // Layout familiarity and actionable hints have different lifetimes.
        // An identity change must invalidate the latter even if a handle returns.
        foreach(var known in scenes)
            if(known.Useful!=null&&known.Owner.Window==owner.Window&&known.Owner!=owner){
                known.Useful=null;
                known.LearnedDigest=null;
            }
        var priorDigest=visits.Active?.Digest;
        // A forced "see" can send the identical image again. Keep the
        // ordinary verification glance, without dropping progress or treating
        // a failed wheel gesture as a passive recheck.
        RepeatedPassage=pending==null&&!batch&&Cause==RecoveryCause.None&&frame.Host==null&&
            Target?.SameReadingWindow(owner,frame.Bounds)==true&&
            visits.Active is {} prior&&prior.Owner==owner&&prior.Size==frame.ImageSize&&
            prior.Digest.AsSpan().SequenceEqual(System.Security.Cryptography.SHA256.HashData(frame.Jpeg));
        var from=lastWindow??priorWindow;
        justSwitched=from!=null&&(owner!=from||scene!=null&&frame.ImageSize!=scene.Size);
        var map=visits.Observe(owner,frame,from!=null&&owner!=from);
        var next=scenes.Find(s=>s.Matches(owner,frame.ImageSize,map));
        justSwitched|=Returning;
        bool scrollLoop=false;
        if(!justSwitched&&!batch&&InspectScroll&&pending is {Op:"scroll"} wheel&&scene!=null){
            scrollLoop=AlternatingScroll(priorDigest,visits.Active!.Digest,wheel.WheelAmount);
        }else if(justSwitched||batch||pending!=null||!visits.Active!.Digest.AsSpan().SequenceEqual(priorDigest))
            ForgetScroll();
        priorWindow=null;
        var changes=lastMap==null||justSwitched?[]:map.Changes(lastMap);
        changed=[..changes.Take(3)];
        NeedsOrientation=justSwitched||changes.Length>=4||lastWindow==null&&next==null;
        bool fresh=next==null;
        next??=new Scene(owner,frame.ImageSize,map);
        if(justSwitched||batch||pending==null&&changes.Length>0)route.Clear();
        if(justSwitched){
            if(owner!=from)work.Leave(from);
            examined=[];previous=null;unchanged=0;lastDirection=0;
            reassess=Returning&&ReturnStatus!=ReturnCue.SameView;
            // Switching already costs effort. A familiar, visually matching
            // return warrants orientation, without another uncertainty penalty.
            if(ReturnStatus!=ReturnCue.SameView)strain=Math.Min(4,strain+1);
        }
        lastMap=map;lastWindow=owner;
        if(pending is {} action&&scene!=null&&!justSwitched){
            bool local=action.Region is {} z&&changes.Contains(z);
            bool targeted=action.Op is "click" or "scroll";
            // A repaint elsewhere might be unrelated. A batch gives only one
            // before/after pair, so never credit its last action for the outcome.
            bool relevant=changes.Length>0&&(local||!targeted||changes.Length>=4);
            reassess=targeted&&!batch&&!relevant&&changes.Length>0;
            if(scrollLoop){
                // Both views may share a coarse Scene. Do not reward a
                // redisplay of old content or retain the wheel as a shortcut.
                scene.Useful=next.Useful=null;
                Trouble(RecoveryCause.RepeatedRoute);
                feedback="RepeatedScroll";
            }else if(batch){
                feedback="CheckBatch";
                unchanged=0;previous=null;
            }else if(!relevant&&action.Op=="scroll"&&readDirection==-1&&
                     position is {} observed&&observed.Owner==owner&&observed.Window==frame.Bounds&&
                     observed.ContainsCell(action.Cell)&&Target?.Advanced(observed)==true){
                // Similar paragraphs can have an identical coarse layout.
                // Changed pixels and downward movement in the same pane
                // rule out a stationary wheel, without crediting a result.
                route.Clear();
                feedback="ScrollPositionChanged";
                reassess=false;unchanged=0;previous=null;
            }else if(relevant){
                feedback=local?"TargetRegionChanged":"ViewChanged";
                bool loop=Repeated(scene,next,action);
                if(loop)scene.Useful=null;
                else if(local&&Cause==RecoveryCause.None&&targeted&&!work.EarlierEdit(owner)){
                    scene.Useful=action.Op+" in region "+action.Region;
                    scene.LearnedOn=Intent;
                    scene.LearnedDigest=priorDigest;
                }
                strain=Math.Max(0,strain-1);
                failures=unchanged=0;previous=null;
                Cause=RecoveryCause.None;
                if(loop)Trouble(RecoveryCause.RepeatedRoute);
                else episode++;
            }else{
                route.Clear();
                feedback=changes.Length>0?"ChangeElsewhere":"NoClearChange";
                unchanged=targeted?(action==previous?unchanged+1:1):0;
                previous=action;
                if(targeted&&scene.Useful==action.Op+" in region "+action.Region)scene.Useful=null;
                if(unchanged>=2)Trouble(RecoveryCause.NoEffect);
            }
        }else if(justSwitched)feedback="ContextChanged";
        else if(changes.Length>0){
            // The response can arrive one or more observations later. A late
            // change warrants inspection, not a learned shortcut or a retry.
            if(previous?.Region is {} region&&changes.Contains(region)){
                previous=null;unchanged=0;
                feedback="DelayedChange";reassess=true;
            }else feedback="ViewChanged";
        }
        pending=null;batch=false;
        if(fresh){
            if(scenes.Count==24)scenes.RemoveAt(0);
        }else scenes.Remove(next);
        scenes.Add(next);scene=next;
        // Reviewing an image, failing a click or waiting on an animation is
        // not another learning opportunity.
        if(scene.LastEpisode!=episode){
            scene.Visits=Math.Min(100,scene.Visits+1);
            scene.LastEpisode=episode;
        }
    }
    internal void Acted(VisualAction action,Size size){
        last=clock();
        effort.Record(action,last);
        if(action.Op=="move")return;
        TrackDispatch(action);
        if(action.MayEdit)checkingEntry=true;
        else if(action.Pointer||action.Op is "switch" or "open")checkingEntry=false;
        int? region=null;
        int cell=-1;
        if(action.X is {} x&&action.Y is {} y&&size.Width>0&&size.Height>0){
            region=1+Math.Clamp(x*4/size.Width,0,3)+4*Math.Clamp(y*3/size.Height,0,2);
            cell=Math.Clamp(x*32/size.Width,0,31)+32*Math.Clamp(y*24/size.Height,0,23);
            examined=[..examined.Where(old=>old!=region).Append(region.Value).TakeLast(4)];
        }
        batch|=pending!=null;
        pending=new(action.Op,region,cell,action.Op=="scroll"?action.Amount??0:0);
    }
    void TrackDispatch(VisualAction action){
        work.Add(lastWindow,action.MayEdit?"edit":action.Op);
        visits.Sent(action);
        if(action.Op=="scroll"){
            scrolls++;
            lastDirection=Math.Sign(action.Amount??0);
        }else if(action.MayEdit)edits++;
        else if(action.Op is "click" or "doubleClick" or "rightClick" or "drag")presses++;
    }
    internal void ReadAhead(VisualAction wheel){
        // The intermediate viewport is not an additional verified screen.
        // Record the work without assigning its result to a preceding click.
        last=clock();
        effort.Record(wheel,last);
        TrackDispatch(wheel);
        batch=true;
    }
    // A failed write is neither a completed edit nor a learning example.
    // Keep only an uncertainty flag in the window's current request bucket.
    internal void InterruptedWrite(WindowContext owner){
        if(lastWindow!=owner||visits.Active?.Owner!=owner)return;
        work.Interrupted(owner);
        visits.Interrupted(owner);
        foreach(var known in scenes)if(known.Owner==owner){
            known.Useful=null;
            known.LearnedDigest=null;
        }
        checkingEntry=true;
        pending=previous=null;
        route.Clear();ForgetScroll();batch=false;feedback="Uncertain";
    }
    internal void ReferenceChanged(WindowContext owner){
        if(lastWindow!=owner)return;
        visits.ReferenceChanged(owner);
        reassess=true;
        if(scene!=null){scene.Useful=null;scene.LearnedDigest=null;}
        previous=pending=null;batch=false;route.Clear();ForgetScroll();
    }
    internal void ResolvedWrite(WindowContext owner){
        if(lastWindow==owner&&visits.Active?.Owner==owner)work.Resolved(owner);
    }
    internal void Reviewed(){
        if(lastWindow==null||visits.Active is not {} local||local.Owner!=lastWindow||
            work.OpenWrite(lastWindow)||local.Unseen||local.Presses+local.Edits+local.Scrolls==0)return;
        work.Reviewed(lastWindow);
        local.Reviewed=new(requestId,Intent,local.Presses,local.Edits,local.Scrolls);
        strain=Math.Max(0,strain-1);
    }
    object? PriorReview(){
        if(visits.Active is not {Reviewed:{} r} v||v.Owner!=lastWindow||r.Request>=requestId)return null;
        return new{task=r.Task.ToString(),presses=r.Presses,edits=r.Edits,scrolls=r.Scrolls,requestsAgo=requestId-r.Request,
            caution="Planner reviewed that earlier request only. Verify the current result. Do not repeat an action from memory."};
    }
    internal void Trouble(RecoveryCause cause){
        pending=null;batch=false;route.Clear();ForgetScroll();
        if(cause!=RecoveryCause.NoEffect){previous=null;unchanged=0;feedback="Uncertain";}
        Cause=cause;
        failures=Math.Min(failures+1,8);
        strain=Math.Min(4,strain+2);
        last=clock();
    }
    internal string Advice=>Cause==RecoveryCause.RepeatedRoute&&feedback=="RepeatedScroll"?
        "The wheel alternated twice between the same two views. Check both for the requested detail. Avoid another identical sweep. If needed, inspect the pane or use a smaller step.":
        Cause==RecoveryCause.RepeatedRoute?
        "The same two views alternated twice. Check what is still missing before revisiting either view. Keep both sets of evidence.":
        Rethink?"Change strategy. Check the actual outcome before trying a different visible route. Never repeat an uncertain edit.":
        Cause switch{
            RecoveryCause.Interrupted=>"Check for partial input and continue only what is missing.",
            RecoveryCause.Layout=>"Locate the target again in the current view.",
            RecoveryCause.Control=>"Check the focused field or control and any new dialog.",
            RecoveryCause.InvalidPlan=>"Choose one valid action.",
            RecoveryCause.Connection=>"Reconstruct progress from current evidence and receipts.",
            _ when feedback=="DelayedChange"=>"Inspect the late change before acting again.",
            _ when feedback=="CheckBatch"=>"Check the combined result. A change cannot confirm each step.",
            _ when feedback=="ChangeElsewhere"=>"Check the intended result. Only another region changed.",
            _ when edits>0&&feedback is "NoClearChange" or "Uncertain"=>"Verify existing text and focus. Do not repeat an uncertain edit.",
            _ when Careful=>"Check progress after the next step.",
            _ when Intent==AttentionTask.Calculate=>"Check operands and units against the source, then verify the result.",
            _ when Intent==AttentionTask.Edit=>"Check both boundaries of the change and preserve surrounding text.",
            _ when Intent==AttentionTask.Compare=>"Keep separate evidence for each item and verify differences.",
            _ when Intent==AttentionTask.Study=>"Track unread content and verify that the relevant passages were covered.",
            _=>"Check the goal against current visible evidence."
        };
    internal object Hint()=>new{
        returnVisit=work.ReturnTo(lastWindow),windowComparison=visits.Hint(),
        preference=Style.Method(Careful,Intent,Familiarity>1),
        task=Intent.ToString(),workload=Load,review=Careful,reason=Cause.ToString(),strategy=Advice,
        similarViews=Math.Max(0,Visits-1),lastRegion=examined.Length>0?(int?)examined[^1]:null,feedback,
        recentlyUsedRegions=examined,changedRegions=changed,
        dispatched=new{presses,edits,scrolls,lastDirection,verified=false},priorReview=PriorReview(),
        priority=Returning?"Reorient to this window and verify any earlier work against the current goal":Careful?"Verify unfinished work":checkingEntry?"Inspect the text and surrounding content before moving on":NeedsOrientation?"Orient to the new content":
            feedback=="CheckBatch"?"Verify all dispatched steps":"Continue toward the current goal",
        checkFirst=Careful?"Verify the latest change and any partial entry before proceeding":
            Intent==AttentionTask.Locate?"Scan for the requested item":Intent==AttentionTask.Compare?
            "Confirm each value in its own context":"Inspect relevant changes, then the next unfinished step",
        priorChange=AllowApproach&&scene?.LearnedOn==Intent&&scene.Useful!=null&&
            visits.Active is {Reviewed:null,Unseen:false} current&&current.Digest.AsSpan().SequenceEqual(scene.LearnedDigest)
                ?scene.Useful:null,legend="4 columns x 3 rows numbered 1 to 12. Hints only. Recheck current view."
    };
    int Familiarity=>Careful?0:Math.Clamp(Visits-1,0,4);
    internal double MotionScale=>Math.Clamp(1+.025*(strain+Effort)+(Careful?.075:0)-Familiarity*.018,.90,1.22);
    internal const double ComparisonFactor=1.22;
    // Human mode at the speed of a student at ease with a computer: about 60
    // words per minute and a few seconds to take in a new page. Every live pause
    // for typing, pointing and looking goes through these. Robot has no session.
    internal const double TypingPace=1.42,TravelPace=1,LookPace=1.8;
    internal int Attention(int baseline,double content){
        double factor=Intent switch{
            AttentionTask.Locate=>.68,AttentionTask.Study=>1.38,AttentionTask.Compare=>ComparisonFactor,
            AttentionTask.Transcribe=>.85,AttentionTask.Calculate=>1.28,AttentionTask.Edit=>1.15,_=>1
        };
        double familiarity=1-Familiarity*.065;
        if(!Careful&&Priority==WorkPriority.Prompt)factor*=.92;
        if(Priority==WorkPriority.Precise)factor*=1.08;
        factor*=.94+.12*Style.Patience;
        double duration=baseline*LookPace*factor*familiarity+content*(Load*75+(justSwitched?240:0)+(Careful?230:0));
        return (int)Math.Clamp(duration,450,11000);
    }
}
