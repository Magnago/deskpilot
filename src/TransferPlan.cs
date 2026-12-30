using System.Text.Json;
using System.Runtime.InteropServices;
using System.Windows.Automation;
using Range=DeskPilot.Desktop.WordRange;
namespace DeskPilot;

internal sealed class TransferPlan
{
    internal const string Offer="If one plain text transfer between two visible fields completes this entire task, use this short JSON array instead of command objects: [\"ctrl+c\",x,y,\"end\",\"ctrl+v\",\"brief provisional reply\"]. Choose ctrl+c for copy or ctrl+x for cut. x,y are the destination click. Replace end with ctrl+a for replacing all, home for the start or an empty string for just the click. Reply in the user's language without quoting fields. Otherwise use ordinary commands. Never guess or add actions.";
    internal const string Retry="Invalid transfer plan. Nothing was sent. Inspect the fresh view. If safe, use ordinary command objects only: one ctrl+c or ctrl+x key as requested, one click in the intended destination field, optionally home, end or ctrl+a, then ctrl+v with a short provisional reply in proposal. No short array this time. If uncertain, stop and explain.";
    internal const string TabOffer="""For one direct keyboard transfer between visible plain fields return this short JSON array instead of command objects: ["ctrl+c","tab",[x,y],"end","ctrl+v","brief provisional reply"]. Choose ctrl+c or ctrl+x and tab or shift+tab as requested. Give a point INSIDE the destination in the current image to check focus, never click. Replace end with home for start, ctrl+a for replace all or "" for empty. Reply in the user's language without quoting field contents. If uncertain, stop and explain with done.""";
    internal const string TabRetry="For a direct keyboard transfer between visible plain fields, return ordinary key command objects in one array. Use ctrl+c or ctrl+x as requested, then a key object like {\"op\":\"key\",\"value\":\"tab\",\"expectedField\":[x,y]} using tab or shift+tab as requested. x,y must be INSIDE the intended destination in the current image. This checks focus without clicking. For nonempty destinations explicitly include a home, end or ctrl+a key as appropriate before ctrl+v. Put a short provisional reply in proposal on ctrl+v. No other actions. If uncertain, stop and explain.";
    static bool RequestedTab(string request)=>InputRules.Has(request,
        @"(?:using|with|via|use|press|usando|com|pressione|tecla)\s+(?:the\s+)?(?:shift\s*\+\s*)?tab")&&
        !InputRules.Has(request,@"(?:without|never|avoid|do not|don't|sem|não|evite)\s+(?:(?:press|pressing|use|using|usar|usar a tecla|pressionar|use a tecla)\s+)?(?:the\s+)?(?:shift\s*\+\s*)?tab");
    internal static string Guidance(string request,bool retry)=>RequestedTab(request)?
        (retry?"Invalid plan. Nothing sent. Check the fresh view. "+TabRetry:TabOffer):retry?Retry:Offer;
    internal static bool TabBatch(VisualAction[] actions)=>TextReview.Batch(actions)&&
        actions[1] is {Op:"key",ExpectedField:[>=0,>=0]};
    internal static void CheckRoute(string request,VisualAction[] actions){
        // An observed direct move must name its destination before cutting.
        // A partial plan cannot postpone choosing a field until after Ctrl+X.
        if(actions.Any(a=>a.ChangeKey==88)&&
           (Command(request)!="ctrl+x"||!TextReview.Batch(actions)))throw new JsonException();
        bool tab=RequestedTab(request);
        if(!tab&&actions.Any(a=>a is {Op:"key"}&&a.Value?.ToLowerInvariant() is "tab" or "shift+tab"))
            throw new JsonException();
        if(tab&&actions.Any(a=>!a.Read)){
            string expected=InputRules.Has(request,@"shift\s*\+\s*tab")?"shift+tab":"tab";
            if(!TabBatch(actions)||actions[1].Value!.ToLowerInvariant()!=expected)throw new JsonException();
            // Explicit placement instructions still govern both plan formats.
            var position=actions.Length==4?actions[2].Value!.ToLowerInvariant():"";
            if(InputRules.Has(request,@"(?:avoid|without|do not|don't|never|sem|não|evite)\s+(?:(?:use|using|press|pressing|usar|pressionar|pressione)\s+)?(?:(?:ctrl|control)\s*\+\s*a|home|end)")||
               InputRules.Has(request,@"(?:ctrl|control)\s*\+\s*a")&&position!="ctrl+a"||
               InputRules.Has(request,@"(?:use|press|using|via|com|usando|pressione)\s+end(?!\s+of\b)")&&position!="end"||
               InputRules.Has(request,@"(?:use|press|using|via|com|usando|pressione)\s+home")&&position!="home")
                throw new JsonException();
        }
        if(TextReview.Batch(actions)&&actions[1].Op=="key"&&!TabBatch(actions))throw new JsonException();
    }
    internal static TransferPlan? ForBatch(VisualAction[] actions,TransferPlan? observed){
        if(!TextReview.Batch(actions))return null;
        if(actions[1].Op=="key"&&(!TabBatch(actions)||observed==null))
            throw new Handoff("The Tab destination is unverified. No clipboard action sent.");
        return observed;
    }
    internal static Point Destination(VisualAction action,Frame frame){
        if(!action.Fits(frame))throw new Handoff("Destination outside the original view.");
        if(action is {Op:"click",X:{} x,Y:{} y})return Desktop.Locate(frame,x,y);
        if(action is {Op:"key",ExpectedField:[var tx,var ty]}&&action.Value?.ToLowerInvariant() is "tab" or "shift+tab")
            return Desktop.Locate(frame,tx,ty);
        throw new Handoff("No visible destination for this transfer.");
    }
    internal static bool ClickBatch(VisualAction[] actions)=>TextReview.Batch(actions)&&actions[1].Op=="click";
    internal static void RequireRetry(VisualAction[] actions){
        if(!(ClickBatch(actions)||TabBatch(actions))||actions[^1].Proposal==null)
            throw new Handoff("No valid replacement plan for the original selection. No shortcut sent.");
    }
    // This form has no implicit shortcut. The model must explicitly
    // choose every key and the point. The ordinary batch rules still run.
    internal static VisualAction[]? Expand(string raw){
        using var doc=JsonDocument.Parse(raw,new JsonDocumentOptions{MaxDepth=5});
        var items=doc.RootElement;
        if(items.ValueKind!=JsonValueKind.Array||items.GetArrayLength()==0||items[0].ValueKind!=JsonValueKind.String)return null;
        if(items.GetArrayLength()!=6||items[0].GetString() is not ("ctrl+c" or "ctrl+x")||
           items[3].ValueKind!=JsonValueKind.String||items[3].GetString() is not ("" or "home" or "end" or "ctrl+a")||
           items[4].ValueKind!=JsonValueKind.String||items[4].GetString()!="ctrl+v"||
           items[5].ValueKind!=JsonValueKind.String)throw new JsonException();
        static int Coordinate(JsonElement n)=>n.ValueKind==JsonValueKind.Number&&n.TryGetInt32(out int v)&&v>=0?v:throw new JsonException();
        VisualAction target;
        if(items[1].ValueKind==JsonValueKind.String){
            if(items[1].GetString() is not ("tab" or "shift+tab")||
               items[2].ValueKind!=JsonValueKind.Array||items[2].GetArrayLength()!=2)throw new JsonException();
            target=new("key",items[1].GetString()){ExpectedField=[Coordinate(items[2][0]),Coordinate(items[2][1])]};
        }else target=new("click",X:Coordinate(items[1]),Y:Coordinate(items[2]));
        var batch=new List<VisualAction>{new("key",items[0].GetString()),target};
        if(items[3].GetString() is {Length:>0} key)batch.Add(new("key",key));
        batch.Add(new("key","ctrl+v",Proposal:items[5].GetString()));
        return batch.ToArray();
    }

    internal readonly WindowContext Owner;
    readonly nint focus;
    readonly Desktop.Field source;
    readonly string command;
    readonly Transfer.TextSignature original;
    readonly int start,length;
    readonly string tail;
    Desktop.Field? destination;
    Transfer.TextSignature? priorValue;
    string? placement;
    internal bool Bound=>destination!=null;
    internal bool IsCut=>command=="ctrl+x";
    Point boundPoint;
    nint checkedFocus;
    string? navigation;
    bool departed,arrived;
    internal bool ByTab=>navigation!=null;
    internal void RequireDeparture(WindowContext owner,nint handle,Desktop.Field? field,string key){
        if(!ByTab||!Bound||departed||owner!=Owner||handle!=focus||field!=source||key!=navigation)
            throw new Handoff("Source focus changed before Tab. Inspect the original transfer.");
        departed=true;
    }
    internal bool StillAtSource(WindowContext owner,nint handle,Desktop.Field field)=>
        ByTab&&departed&&!arrived&&owner==Owner&&handle==focus&&field==source;
    internal void PinTab(WindowContext owner,nint handle,Desktop.Field field,Range? current){
        if(!ByTab||!departed||arrived||checkedFocus!=0)
            throw new Handoff("Unconfirmed field change. No paste sent.");
        var at=DestinationRange(owner,handle,field,current);
        if(placement==""){
            if(at.Line.Length!=0||at.ValueTail.Length!=0)
                throw new Handoff("Tab selected a nonempty field. No paste sent.");
            clickOffset=0;
            clickTail="";
        }
        PinPlacement(handle);
        arrived=true;
    }

    // The request can prescribe a gesture as well as an outcome. Keep those
    // gestures, and never optimize an unbound or click-only transfer.
    internal bool MayOmit(string request,string? key)=>Bound&&!ByTab&&checkedFocus==0&&
        placement is "home" or "end" or "ctrl+a"&&string.Equals(key,placement,StringComparison.OrdinalIgnoreCase)&&
        !InputRules.Has(request,@"home|end(?!\s+of\b)|(?:ctrl|control)[\s+\-]*a|press\w*|hit|tap|keystroke\w*|keys?|atalhos?|teclas?|apert\w*|select all|selecione tudo");

    bool omitted;
    internal void PinPlacement(nint handle){
        if(handle==0||checkedFocus!=0&&handle!=checkedFocus)
            throw new Handoff("The insertion field lost focus. No shortcut sent.");
        checkedFocus=handle;
    }
    // An unchanged empty destination has only one insertion point. The
    // mandatory paste read must still prove the value and selection. For a
    // nonempty destination Robot keeps the planned key without a probe.
    internal async Task<bool> PreparePosition(Pace pace,long released,string request,string key,Func<nint> focus,
        Func<Task<bool>> probe,CancellationToken stop){
        stop.ThrowIfCancellationRequested();
        if(!MayOmit(request,key))return false;
        if(priorValue?.Length==0){
            PinPlacement(focus());
            omitted=true;
            return true;
        }
        if(pace!=Pace.Humanized)return false;
        // Spend the first half of the existing click minimum on delivery.
        // AfterDispatch subtracts all elapsed time, including the UIA check.
        int budget=InputPacing.Delay(new("click"),pace,false)/2;
        int remaining=InputPacing.Remaining(budget,0,Environment.TickCount64-released);
        if(remaining>0)await Task.Delay(remaining,stop);
        stop.ThrowIfCancellationRequested();
        return await probe();
    }
    // A click without a subsequent positioning command specifies one caret,
    // not any empty selection in the field. Keep the offset, not the text.
    int? clickOffset;
    string? clickTail;
    internal void PinClick(WindowContext owner,nint handle,Desktop.Field field,Range? current){
        if(ByTab||placement!=""||checkedFocus!=0||clickOffset!=null)
            throw new Handoff("Unexpected transfer click. No paste sent.");
        var at=DestinationRange(owner,handle,field,current);
        if(at.Selected.Length!=0)throw new Handoff("The click selected text. No paste sent.");
        PinPlacement(handle);
        clickOffset=at.Left.Length;
        clickTail=at.ValueTail;
    }
    bool AtPlacement(Range current)=>placement switch{
        "ctrl+a"=>current.Left.Length==0&&current.Right.Length==0,
        "home"=>current.Left.Length==0&&current.Selected.Length==0,
        "end"=>current.Right.Length==0&&current.Selected.Length==0,
        ""=>current.Selected.Length==0&&clickOffset==current.Left.Length&&clickTail==current.ValueTail,
        _=>false
    };
    Range DestinationRange(WindowContext owner,nint handle,Desktop.Field field,Range? current){
        RequireField(owner,field);
        if(handle==0||current==null||priorValue==null||!priorValue.Matches(current.Line+current.ValueTail)||
           checkedFocus!=0&&handle!=checkedFocus||omitted&&current.ValueTail!="")
            throw new Handoff("The destination changed. No paste sent. Inspect both fields.");
        return current;
    }
    internal bool OmitPlacement(WindowContext owner,nint handle,Desktop.Field field,Range? current,string request,string? key){
        if(!MayOmit(request,key))return false;
        var range=DestinationRange(owner,handle,field,current);
        if(!AtPlacement(range)||range.ValueTail!=""||range.Line.IndexOfAny(['\r','\n','\u2028','\u2029','\ufffc'])>=0)return false;
        // Do not reuse this observation to authorize the later paste.
        PinPlacement(handle);
        omitted=true;
        return true;
    }

    TransferPlan(WindowContext owner,nint handle,Desktop.Field field,Range range,string key){
        Owner=owner;focus=handle;source=field;command=key;
        start=range.Left.Length;length=range.Selected.Length;
        original=new(range.Line);tail=range.ValueTail;
    }
    internal static string? Command(string goal){
        // Narrow the optional vocabulary. Never infer an edit from a
        // field label, earlier request or an incidental shortcut mention.
        if(!TextReview.Eligible(goal,false)||
           InputRules.Has(goal,@"never|don't|do not (?:copy|cut|paste)|não (?:copie|recorte|cole)|sem (?:copiar|recortar|colar)"))return null;
        var verb=System.Text.RegularExpressions.Regex.Match(goal.TrimStart(),
            @"^(?:please |por favor )?(copy|cut|copie|copiar|recorte|recortar)\b",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase|System.Text.RegularExpressions.RegexOptions.CultureInvariant);
        if(!verb.Success)return null;
        bool cut=verb.Groups[1].Value.ToLowerInvariant() is "cut" or "recorte" or "recortar";
        if(InputRules.Has(goal,cut?@"copy|copie|copiar|ctrl\+c":@"cut|recorte|recortar|ctrl\+x"))return null;
        return cut?"ctrl+x":"ctrl+c";
    }
    internal static TransferPlan? Observe(WindowContext owner,nint handle,Desktop.Field field,Range? selected,string key){
        if(handle==0||!Plain(field)||key is not ("ctrl+c" or "ctrl+x")||selected is not {Selected.Length:>0}||
           selected.Line.Length>Desktop.WordDocumentLimit||selected.Selected.Contains('\ufffc'))return null;
        return new(owner,handle,field,selected,key);
    }
    static bool Plain(Desktop.Field f)=>Desktop.WordField(f)&&f.PlainEdit&&f.Text==null&&
        !f.Area.IsEmpty&&f.Area.Width>=4&&f.Area.Height>=4;
    internal void Bind(WindowContext owner,Frame view,VisualAction[] plan,Desktop.Field field,string? value,Point target){
        if(Bound||owner!=Owner||view.Host!=null||view.Handle!=Owner.Window||view.Pid!=Owner.Pid||
           !(ClickBatch(plan)||TabBatch(plan))||plan[0].Value?.ToLowerInvariant()!=command||!plan[1].Fits(view)||
           Destination(plan[1],view)!=target||
           !Plain(field)||source.RuntimeId==field.RuntimeId||source.Area.IntersectsWith(field.Area)||
           !field.Area.Contains(target.X,target.Y)||!view.Bounds.Contains(target)||
           value==null||value.Length>Desktop.WordDocumentLimit+1)
            throw new Handoff("Cannot confirm both fields for this transfer. No shortcut sent.");
        foreach(var area in new[]{source.Area,field.Area})
            if(area.Left<view.Bounds.Left||area.Right>view.Bounds.Right||area.Top<view.Bounds.Top||area.Bottom>view.Bounds.Bottom)
                throw new Handoff("A transfer field is clipped. No shortcut sent.");
        placement=plan.Length==4?plan[2].Value!.ToLowerInvariant():"";
        if(TabBatch(plan)){
            if(placement==""&&value.Length!=0)
                throw new Handoff("Nonempty Tab destination needs an explicit insertion position. No shortcut sent.");
            navigation=plan[1].Value!.ToLowerInvariant();
        }
        if(IsCut&&(placement!="ctrl+a"&&value.Length+length>Desktop.WordDocumentLimit||
            value.Length>Desktop.WordDocumentLimit&&!value.EndsWith('\r')))
            throw new Handoff("The result would exceed the text verification limit. Nothing was cut.");
        boundPoint=target;
        priorValue=new(value);
        destination=field;
    }
    internal Point CutPoint=>IsCut&&Bound?boundPoint:
        throw new Handoff("No confirmed destination. Nothing was cut.");
    internal void CheckCutTarget(WindowContext owner,Point at,Desktop.Field? current,string? value){
        if(at!=CutPoint||owner!=Owner||current!=destination||value==null||
           priorValue==null||!priorValue.Matches(value))
            throw new Handoff("The destination changed before Ctrl+X. Nothing was cut.");
    }
    internal void RecheckCut(WindowContext owner,Point point,AutomationElement? node){
        if(node==null||node.Current.IsOffscreen||destination==null||
           !node.TryGetCurrentPattern(ValuePattern.Pattern,out var data)||data is not ValuePattern v||
           v.Current.IsReadOnly)throw new Handoff("Cannot confirm an editable destination. Nothing was cut.");
        CheckCutTarget(owner,point,destination,Desktop.ReadTransferSource(node,destination));
    }
    internal void RequireField(WindowContext owner,Desktop.Field? field){
        if(owner!=Owner||destination==null||field==null||!Plain(field)||
           field.Identity!=destination.Identity||field.RuntimeId!=destination.RuntimeId||field.Area!=destination.Area)
            throw new Handoff("The planned text destination changed. Inspect both fields before continuing.");
    }
    internal void RequireShortcut(WindowContext owner,nint handle,Desktop.Field field,string key,Range? current){
        if(key!="ctrl+v"){
            if(owner!=Owner||handle!=focus||field!=source||key!=command||current==null||
               current.Left.Length!=start||current.Selected.Length!=length||
               current.ValueTail!=tail||!original.Matches(current.Line))
                throw new Handoff("Source text, selection or focus changed during planning. No shortcut sent.");
            return;
        }
        if(ByTab&&!arrived||!AtPlacement(DestinationRange(owner,handle,field,current)))
            throw new Handoff("The insertion point changed. No paste sent. Inspect both fields.");
    }
}

internal sealed partial class Desktop
{
    internal async Task<TransferPlan?> ObserveTransfer(WindowContext owner,Point pointer,string command,TransferPlan? original=null){
        var focus=KeyFocus(owner.Window);
        if(focus==0||InSheet(owner.Window,focus))return null;
        try{
            Guard(owner.Window);CheckPointer(pointer);
            var field=await Target(owner);
            if(!WordField(field)||!field.PlainEdit)return null;
            var range=await Task.Run(()=>ReadSelection(field.RuntimeId,true,command=="ctrl+c"),stop)
                .WaitAsync(TimeSpan.FromMilliseconds(450),stop);
            Guard(owner.Window);CheckPointer(pointer);
            if(!owner.Valid||KeyFocus(owner.Window)!=focus||Hidden.Length!=0||AccessGate.Stuck(owner.Pid))
                throw new Handoff("The selected field changed before planning. No input sent.");
            original?.RequireShortcut(owner,focus,field,command,range);
            return original??TransferPlan.Observe(owner,focus,field,range,command);
        }catch(Exception ex)when(ex is TimeoutException or Reobserve){
            throw new Handoff("Cannot verify the initial selection. No input sent.");
        }
    }

    internal Task<bool> PrepareTransferKey(TransferPlan plan,WindowContext owner,Point pointer,string request,string key,long released)=>
        plan.PreparePosition(pace,released,request,key,()=>KeyFocus(owner.Window),
            ()=>CheckTransferPosition(plan,owner,pointer,request,key),stop);

    internal Task PinTransferLanding(TransferPlan plan,WindowContext owner,Point pointer)=>
        CheckTransferPosition(plan,owner,pointer,"",null);

    async Task<bool> CheckTransferPosition(TransferPlan plan,WindowContext owner,Point pointer,string request,string? key){
        var h=owner.Window;
        var focus=KeyFocus(h);
        void Check(){
            stop.ThrowIfCancellationRequested();
            Guard(h);CheckPointer(pointer);
            if(!owner.Valid||focus==0||KeyFocus(h)!=focus||Cursor.Position!=pointer||Popups(h).Count!=0||
               Hidden.Length!=0||AccessGate.Stuck(owner.Pid)||InSheet(h,focus))
                throw new Handoff("The transfer was interrupted. Inspect both fields before continuing.");
            Transfers.CheckCopy();
        }
        long began=InteractionTiming.Now;
        try{
            Check();
            var field=await Target(owner);
            if(plan.ByTab){
                // The app can consume Tab after SendInput returns. Poll only
                // while the original source still owns focus. Never resend.
                long until=Environment.TickCount64+220;
                while(plan.StillAtSource(owner,focus,field)&&Environment.TickCount64<until){
                    stop.ThrowIfCancellationRequested();
                    Guard(h);CheckPointer(pointer);
                    if(!owner.Valid||Popups(h).Count!=0||Hidden.Length!=0||AccessGate.Stuck(owner.Pid))
                        throw new Handoff("Transfer interrupted while waiting for focus.");
                    focus=KeyFocus(h);
                    Check();
                    field=await Target(owner);
                }
            }
            plan.RequireField(owner,field);
            var range=await Task.Run(()=>ReadSelection(field.RuntimeId,true),stop)
                .WaitAsync(TimeSpan.FromMilliseconds(400),stop);
            Check();
            if(key!=null)return plan.OmitPlacement(owner,focus,field,range,request,key);
            if(plan.ByTab)plan.PinTab(owner,focus,field,range);
            else plan.PinClick(owner,focus,field,range);
            return false;
        }catch(Exception ex)when(ex is Reobserve or TimeoutException){
            throw new Handoff("Cannot verify the destination selection. No paste sent.");
        }finally{Metrics.Record("transfer-position-check",began);}
    }

    internal async Task BindTransfer(TransferPlan origin,WindowContext owner,Frame frame,VisualAction[] actions,Point pointer){
        var click=actions[1];
        if(!click.Fits(frame)||origin.Owner!=owner||!owner.Valid||Hidden.Length!=0||AccessGate.Stuck(owner.Pid))
            throw new Handoff("The transfer window changed. No shortcut sent.");
        var point=TransferPlan.Destination(click,frame);
        try{
            Guard(owner.Window);CheckPointer(pointer);
            if(!Hits(owner.Window,point))throw new Handoff("The destination is covered. No shortcut sent.");
            var field=await Target(owner,point);
            if(!WordField(field)||!field.PlainEdit)throw new Handoff("Expected an editable destination. No shortcut sent.");
            var value=await Task.Run(()=>{
                var node=AutomationElement.FromPoint(new(point.X,point.Y));
                if(node==null||node.Current.IsOffscreen||
                   !node.TryGetCurrentPattern(ValuePattern.Pattern,out var data)||data is not ValuePattern v||
                   v.Current.IsReadOnly)return null;
                return ReadTransferSource(node,field);
            },stop).WaitAsync(TimeSpan.FromMilliseconds(450),stop);
            Guard(owner.Window);CheckPointer(pointer);
            if(!owner.Valid||!Hits(owner.Window,point)||Hidden.Length!=0||AccessGate.Stuck(owner.Pid))
                throw new Handoff("The destination changed. No shortcut sent.");
            origin.Bind(owner,frame,actions,field,value,point);
        }catch(Exception ex)when(ex is Reobserve or TimeoutException or COMException or ElementNotAvailableException or InvalidOperationException){
            throw new Handoff("Cannot verify the destination before transfer. No shortcut sent.");
        }
    }
}
