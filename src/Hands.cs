using System.Runtime.InteropServices;
using System.Windows.Automation;
using System.Text.RegularExpressions;

namespace DeskPilot;
internal sealed class Reobserve(string message):Exception(message);
internal sealed class Handoff(string message):Exception(message);

// An application can stop answering accessibility calls, sometimes for good, while its
// window still draws and takes input. The abandoned call itself reports when it recovers.
internal static class AccessGate
{
    static readonly Lock gate=new();
    static readonly HashSet<uint> answered=[];
    static readonly Dictionary<uint,Task> stuck=[];
    internal static void Answered(uint pid){lock(gate){answered.Add(pid);stuck.Remove(pid);}}
    // Only for an application that answered a full check before. Web pages always need the check.
    internal static bool Abandon(uint pid,bool web,Task call){
        lock(gate){
            if(web||!answered.Contains(pid)||call.IsCompleted)return false;
            stuck[pid]=call;return true;
        }
    }
    internal static bool Stuck(uint pid){
        lock(gate){
            if(!stuck.TryGetValue(pid,out var call))return false;
            if(!call.IsCompleted)return true;
            stuck.Remove(pid);return false;
        }
    }
    internal static bool Seen(uint pid){lock(gate)return answered.Contains(pid);}
}

internal sealed partial class Desktop
{
    internal static bool SameOwner(WindowContext a,WindowContext? b)=>b!=null&&a.Window==b.Window&&a.Pid==b.Pid&&a.ThreadId==b.ThreadId&&a.App==b.App;
    internal static WindowContext Refresh(WindowContext target){
        var current=IdentifyContext(target.Window);
        if(!InFront(target.Window)||current==null||!SameOwner(target,current))
            throw new StaleCapture("The original window is not in front or no longer eligible.");
        return current;
    }
    // Only wait for the same foreground owner to settle. Never activate another
    // window or send input while recovering from a discarded observation.
    internal static async Task<WindowContext> Settle(WindowContext target,
        Func<(WindowContext? Context,Rectangle Bounds)> sample,Func<Task> delay,CancellationToken ct){
        (WindowContext? Context,Rectangle Bounds) last=default;
        for(int i=0;i<10;i++){
            ct.ThrowIfCancellationRequested();
            var next=sample();
            var ctx=next.Context;
            if(ctx!=null&&!SameOwner(target,ctx))break;
            if(ctx!=null&&next.Bounds.Width>=80&&next.Bounds.Height>=80&&next==last)return ctx;
            last=next;
            await delay();
        }
        throw new InteractionChangedException("The original window did not settle in front. Return to it and ask me to continue.");
    }
    internal Task<WindowContext> Recover(WindowContext target){
        var pointer=SharedMouse.At;
        return Settle(target,()=>{
            if(SharedMouse.At!=pointer)throw new OperatorIntervention("Pointer moved during recovery.");
            if(!InFront(target.Window))return default;
            Guard(target.Window);
            return (IdentifyContext(target.Window),Frame.Rect(target.Window));
        },()=>Task.Delay(115,stop),stop);
    }
    internal async Task Activate(WindowContext ctx){
        stop.ThrowIfCancellationRequested();
        // Windows can refuse while the operator is moving the mouse. Ask again.
        for(int i=0;i<4&&SharedMouse.Live!=null&&ctx.Alive&&!InFront(ctx.Window)&&!Raise(ctx.Window);i++)await Task.Delay(40,stop);
        if(!ctx.Valid||!InFront(ctx.Window)&&!Raise(ctx.Window))
            throw new InteractionChangedException("The selected window is unavailable.");
        if(pace!=Pace.Robot||!InFront(ctx.Window))await Task.Delay(125,stop);
        Guard(ctx.Window);Refresh(ctx);
    }
    // Password boxes are painted over before an image leaves this computer.
    internal Rectangle[] Hidden{get;private set;}=[];
    static Rectangle[] ShareCheck(nint h){
        var root=AutomationElement.FromHandle(h);
        var secrets=root.FindAll(TreeScope.Descendants,new AndCondition(
            new PropertyCondition(AutomationElement.IsPasswordProperty,true),
            new PropertyCondition(AutomationElement.IsOffscreenProperty,false)));
        return [..secrets.Cast<AutomationElement>().Select(x=>x.Current.BoundingRectangle)
            .Where(r=>!r.IsEmpty&&r.Width>0&&r.Height>0&&!double.IsInfinity(r.Width+r.Height))
            .Select(r=>Rectangle.Inflate(Rectangle.FromLTRB((int)r.Left,(int)r.Top,(int)Math.Ceiling(r.Right),(int)Math.Ceiling(r.Bottom)),4,4))];
    }
    internal bool HybridViews{get;init;}
    // Keep the capture path consistent across byte-for-byte tab and result checks.
    internal bool ConsistentSnapshots{get;set;}
    // A disputed answer only permits further observations. Live capture and
    // PrintWindow can draw different borders on an otherwise static window.
    // Use one source for the replacement view and its exact confirmation.
    internal void BeginPassiveRetry(WindowContext owner){
        if(human!=null&&HybridViews&&Web(owner))ConsistentSnapshots=true;
    }
    internal async Task<Frame> Look(WindowContext ctx,Rectangle? area=null,bool check=true,bool allowLive=true){
        for(int again=0;;again++){
            await Back(ctx);
            try{return await LookOnce(ctx,area,check,allowLive);}
            catch(StaleCapture)when(again<3&&Interrupted(ctx)){/* Only the picture is taken again. */}
        }
    }
    async Task<Frame> LookOnce(WindowContext ctx,Rectangle? area,bool check,bool allowLive){
        Refresh(ctx);
        try{
            var start=InteractionTiming.Now;
            if(check&&!AccessGate.Stuck(ctx.Pid)){
                var sharing=Task.Run(()=>ShareCheck(ctx.Window),stop);
                bool web=Web(ctx);
                try{
                    Hidden=await sharing.WaitAsync(TimeSpan.FromSeconds(!web&&AccessGate.Seen(ctx.Pid)?2.5:5),stop);
                    AccessGate.Answered(ctx.Pid);
                }catch(TimeoutException)when(AccessGate.Abandon(ctx.Pid,web,sharing)){Blind();}
            }
            var (image,scanned,live)=await Task.Run(()=>{
                long stamp=InteractionTiming.Now;
                stop.ThrowIfCancellationRequested();
                if(HybridViews&&!ConsistentSnapshots&&allowLive&&area==null&&Hidden.Length==0&&Web(ctx)){
                    var bounds=Frame.Rect(ctx.Window);
                    if(Screen.AllScreens.Any(s=>s.Bounds.IntersectsWith(bounds))&&
                       VideoFeed.FreshFrame(ctx,bounds,stop) is {} fresh&&(!InputPacing.EmptyViewport(fresh)||InputPacing.Sparse(fresh)))
                        return (fresh,stamp,true);
                }
                return (Frame.Capture(ctx,area,Hidden),stamp,false);
            },stop).WaitAsync(TimeSpan.FromSeconds(5),stop);
            if(check)Metrics.Record("protected-check",start,scanned);
            Metrics.Record(live?"frame-wgc":"frame-still",scanned);
            Refresh(ctx);
            return image;
        }catch(Exception e)when(e is ElementNotAvailableException or COMException or TimeoutException){
            throw new StaleCapture("View or accessibility data not ready. No image shared.");
        }
    }
    internal static Point Locate(Frame f,int x,int y){
        if(x<0||x>=f.ImageSize.Width||y<0||y>=f.ImageSize.Height)throw new Reobserve("Invalid point.");
        return new(f.Bounds.X+(int)((x+.5)*f.Bounds.Width/f.ImageSize.Width),
            f.Bounds.Y+(int)((y+.5)*f.Bounds.Height/f.ImageSize.Height));
    }
    // Drop-down lists fade in. Wait until an open one has stopped changing.
    internal async Task MenuRest(WindowContext ctx,Action check){
        if(!policy.Browser(ctx))return;
        long until=Environment.TickCount64+120;
        while(Popups(ctx.Window).Count==0){
            if(Environment.TickCount64>=until)return;
            await Task.Delay(20,stop);
        }
        await ScrollRest.Wait(async()=>{check();return (await Look(Refresh(ctx),check:false)).Jpeg;},()=>Environment.TickCount64,stop,600);
    }
    // A browser's first answer for a point can be the panel around the control.
    internal static bool Encloses(System.Windows.Rect panel,System.Windows.Rect control)=>
        !panel.IsEmpty&&!control.IsEmpty&&control.Width>0&&control.Height>0&&panel.Contains(control)&&
        panel.Width*panel.Height>=2*control.Width*control.Height;
    // Right after a click the page itself can hold the keyboard for a moment,
    // before its search box takes over. Wait for the box, then check it as usual.
    async Task AwaitWebEditor(nint h,Action check){
        long until=Environment.TickCount64+650;
        while(Environment.TickCount64<until){
            bool page;
            try{
                page=await Task.Run(()=>{
                    var el=AutomationElement.FocusedElement;
                    if(el==null)return true;
                    var type=el.Current.ControlType;
                    if(type!=ControlType.Document&&type!=ControlType.Pane&&type!=ControlType.Group)return false;
                    return !el.TryGetCurrentPattern(ValuePattern.Pattern,out var raw)||((ValuePattern)raw).Current.IsReadOnly;
                },stop).WaitAsync(TimeSpan.FromMilliseconds(500),stop);
            }catch(Exception e)when(e is TimeoutException or ElementNotAvailableException or InvalidOperationException or COMException){page=true;}
            check();
            if(!page)return;
            await Task.Delay(30,stop);
        }
    }
    internal static bool Stable(Frame previous,Frame current,VisualAction action){
        if(previous.Bounds!=current.Bounds||previous.ImageSize!=current.ImageSize||previous.Handle!=current.Handle||
           previous.Pid!=current.Pid||!action.Fits(previous))return false;
        if(!Frame.Similar(previous.Jpeg,current.Jpeg,maxChanged:action.Pointer||action.Op=="type"?.25:.08))return false;
        if(action.Box is [int l,int t,int r,int b])
            return Frame.Similar(previous.Jpeg,current.Jpeg,Rectangle.FromLTRB(l,t,r,b),.01);
        bool At(int x,int y)=>Frame.Similar(previous.Jpeg,current.Jpeg,new Rectangle(x-38,y-24,76,48),.085);
        return !action.Pointer||At(action.X!.Value,action.Y!.Value)&&(action.Op!="drag"||At(action.X2!.Value,action.Y2!.Value));
    }
    // Hover styling can rename a control or expose its child at the same place.
    static bool SameControl(Field a,Field b){
        if(a==b||a.RuntimeId.Length>0&&a.RuntimeId==b.RuntimeId&&a.Area.IntersectsWith(b.Area))return true;
        if(a.Edit!=b.Edit||a.Area.IsEmpty||b.Area.IsEmpty)return false;
        var shared=System.Windows.Rect.Intersect(a.Area,b.Area);
        return !shared.IsEmpty&&shared.Width*shared.Height>=.6*Math.Max(a.Area.Width*a.Area.Height,b.Area.Width*b.Area.Height);
    }
    static bool Web(WindowContext ctx)=>ctx.App?.IsBrowser==true;
    internal record Field(bool Edit,bool Address,bool Multiline,bool Sensitive,int Identity,System.Windows.Rect Area,string RuntimeId,bool Link,string? Text=null,bool Whole=false,bool PlainEdit=false,bool Button=false){
        internal bool WritableDocument{get;init;}
        internal bool DragItem{get;init;}
    }
    internal bool FollowedLink{get;private set;}
    void Blind(){
        BlindSteps++;
    }
    internal int BlindSteps{get;private set;}
    // Used while an application does not answer. The window, focus and image checks still apply.
    static Field Unread(nint h,Point? point){
        if(point is {} p)return new(false,false,false,false,0,new(p.X-4,p.Y-4,8,8),"",false);
        var focus=KeyFocus(h);
        if(focus==0)throw new Reobserve("Keyboard focus is uncertain. Click the intended field first.");
        var r=Frame.Rect(focus);
        return new(true,false,true,false,0,new(r.X,r.Y,Math.Max(0,r.Width),Math.Max(0,r.Height)),"window:"+focus,false);
    }
    // Moving between cells keeps the keyboard inside the sheet. Reading the application
    // while it commits a cell is slow and can stop it answering altogether.
    internal static bool SheetFocus(string type)=>type is "EXCEL7" or "EXCEL6";
    static bool InSheet(nint h,nint focus)=>focus!=0&&GetAncestor(focus,2)==h&&SheetFocus(ClassOf(focus));
    internal static bool DragItemType(ControlType type)=>type==ControlType.ListItem||
        type==ControlType.TreeItem||type==ControlType.TabItem;
    // A search box with suggestions keeps the keyboard while Chromium reports the
    // highlighted suggestion as focused. Return the box only when exactly one open,
    // writable combo box shares the nearest container. Otherwise keep what was reported.
    internal static int SoleEditor(IReadOnlyList<(bool Open,bool Writable,bool Private)> boxes){
        int found=-1;
        for(int i=0;i<boxes.Count;i++){
            if(!boxes[i].Open)continue;
            if(found>=0||!boxes[i].Writable||boxes[i].Private)return -1;
            found=i;
        }
        return found;
    }
    static AutomationElement? FocusedEditor(bool suggestions){
        var el=AutomationElement.FocusedElement;
        if(!suggestions||el==null||el.Current.ControlType!=ControlType.ListItem||el.Current.FrameworkId!="Chrome")return el;
        var wanted=new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.ComboBox);
        var parent=TreeWalker.ControlViewWalker.GetParent(el);
        for(int i=0;i<8&&parent!=null;i++,parent=TreeWalker.ControlViewWalker.GetParent(parent)){
            var boxes=parent.FindAll(TreeScope.Descendants,wanted).Cast<AutomationElement>().Where(b=>!b.Current.IsOffscreen).ToArray();
            int only=SoleEditor([..boxes.Select(b=>(
                b.TryGetCurrentPattern(ExpandCollapsePattern.Pattern,out var x)&&((ExpandCollapsePattern)x).Current.ExpandCollapseState==ExpandCollapseState.Expanded,
                b.Current.IsEnabled&&b.TryGetCurrentPattern(ValuePattern.Pattern,out var v)&&!((ValuePattern)v).Current.IsReadOnly&&
                    b.TryGetCurrentPattern(TextPattern.Pattern,out _),
                b.Current.IsPassword))]);
            if(only>=0)return boxes[only];
            if(boxes.Length>0||parent.Current.ControlType==ControlType.Document)return el;
        }
        return el;
    }
    // Some pages replace a plain search box with a richer one on the first key.
    // Continue only in a public editor at the same place that already holds
    // exactly the dispatched prefix. Nothing is typed again.
    internal static bool Replaces(Field before,Field after,string? shown,string sent)=>
        sent.Length>0&&shown==sent&&after is {Edit:true,Sensitive:false,Address:false,RuntimeId.Length:>0}&&
        !before.Address&&!before.Sensitive&&before.RuntimeId!=after.RuntimeId&&
        SameEditorRegion(before.Area,after.Area,Rectangle.Empty);
    static Field? ReplacementEditor(nint h,Field before,string sent){
        try{
            var el=FocusedEditor(true);
            if(el==null||el.Current.FrameworkId!="Chrome"||!el.TryGetCurrentPattern(ValuePattern.Pattern,out var raw)||
               ((ValuePattern)raw).Current.IsReadOnly)return null;
            var after=CheckElement(h,null,suggestions:true);
            return after.RuntimeId==string.Join(".",el.GetRuntimeId()??[])&&
                Replaces(before,after,((ValuePattern)raw).Current.Value,sent)?after:null;
        }catch(Exception e)when(e is Reobserve or InvalidOperationException or ElementNotAvailableException or COMException){return null;}
    }
    static Field CheckElement(nint h,Point? point,bool button=false,bool suggestions=false){
        var el=point is {} pt?AutomationElement.FromPoint(new System.Windows.Point(pt.X,pt.Y)):FocusedEditor(suggestions);
        if(el==null)throw new Reobserve("No focused control.");
        var info=el.Current;
        // Some accessibility trees expose the caption rather than its button.
        // Resolve just its direct control parent, retaining the original point.
        if(button&&point.HasValue&&!info.IsPassword&&info.IsEnabled&&
           (info.ControlType==ControlType.Text||info.ControlType==ControlType.Image)){
            var parent=TreeWalker.ControlViewWalker.GetParent(el);
            if(parent!=null&&parent.Current.ControlType==ControlType.Button){
                el=parent;
                info=el.Current;
            }
        }
        string label=info.Name??"";
        bool edit=info.ControlType==ControlType.Edit;
        bool address=edit&&InputRules.Has(label,@"address|endere[Ã§c]o|URL|location bar");
        if(!info.IsEnabled&&!edit)throw new Reobserve("That control is disabled.");
        bool unsafeField=info.IsPassword||edit&&InputRules.Has(label,@"password|passcode|senha|card number|security code|verification code|payment|credit card|api key|one.time code");
        bool link=info.ControlType==ControlType.Hyperlink;
        if(point!=null&&info.ControlType is {} ct&&(ct==ControlType.Text||ct==ControlType.Image)){
            var parent=TreeWalker.ControlViewWalker.GetParent(el);
            link=parent?.Current.ControlType==ControlType.Hyperlink;
        }
        var gui=new GuiInfo{Size=Marshal.SizeOf<GuiInfo>()};
        bool hasCaret=point==null&&GetGUIThreadInfo(0,ref gui)&&gui.Active==h&&gui.Caret!=0;
        string? text=point==null&&address&&el.TryGetCurrentPattern(ValuePattern.Pattern,out var current)&&
            current is ValuePattern shown?shown.Current.Value:null;
        bool valueEditor=point==null&&el.TryGetCurrentPattern(ValuePattern.Pattern,out var pattern)&&
            pattern is ValuePattern v&&!v.Current.IsReadOnly;
        bool canvas=info.ControlType==ControlType.Document||info.ControlType==ControlType.DataItem||
            hasCaret||valueEditor||info.ControlType==ControlType.Pane&&el.TryGetCurrentPattern(TextPattern.Pattern,out _);
        // Controls that do the same thing wherever they are pressed. Text fields, sliders,
        // lists and split buttons are left out because the exact point matters there.
        bool whole=point!=null&&!edit&&!canvas&&(link||info.ControlType==ControlType.Button||
            info.ControlType==ControlType.CheckBox||info.ControlType==ControlType.RadioButton||
            info.ControlType==ControlType.TabItem||info.ControlType==ControlType.MenuItem);
        return new(edit||canvas,address,canvas,unsafeField,HashCode.Combine(info.ControlType.Id,label,info.AutomationId,info.BoundingRectangle),info.BoundingRectangle,string.Join(".",el.GetRuntimeId()??[]),link,text,whole,edit&&!address,info.ControlType==ControlType.Button){
            WritableDocument=info.ControlType==ControlType.Document&&valueEditor,
            DragItem=point!=null&&DragItemType(info.ControlType)
        };
    }
    async Task<Field> Target(WindowContext ctx,Point? point=null,bool dragging=false,bool again=false){
        try{
            Field field;
            if(AccessGate.Stuck(ctx.Pid))field=Unread(ctx.Window,point);
            else{
                bool button=point!=null&&ClickEvidence?.RequiresButton==true;
                var reading=Task.Run(()=>CheckElement(ctx.Window,point,button,policy.Browser(ctx)),stop);
                try{field=await reading.WaitAsync(TimeSpan.FromSeconds(2),stop);}
                catch(TimeoutException)when(AccessGate.Abandon(ctx.Pid,Web(ctx),reading)){Blind();field=Unread(ctx.Window,point);}
            }
            Guard(ctx.Window,dragging);Refresh(ctx);
            if(field.Sensitive)throw new Reobserve("That field takes a password or card detail. Leave it for the user, finish everything else and say what remains.");
            return field;
        }catch(Exception e)when(e is ElementNotAvailableException or COMException or TimeoutException){
            // Read once more. Nothing has been pressed.
            if(!again&&!dragging&&e is not TimeoutException&&policy.Browser(ctx)){
                await Task.Delay(120,stop);
                return await Target(ctx,point,again:true);
            }
            throw new Reobserve("Control changed or not ready.");
        }
    }
    // A browser first answers with the panel around a point, then the control.
    // For a drag, ask until two answers in a row agree. Nothing is pressed here.
    async Task<Field> SettledTarget(WindowContext ctx,Point point,bool dragging=false){
        if(!policy.Browser(ctx))return await Target(ctx,point,dragging);
        long until=Environment.TickCount64+900;
        Field? last=null;
        while(true){
            Field? next=null;
            try{next=await Target(ctx,point,dragging,again:true);}
            catch(Reobserve)when(Environment.TickCount64<until){}
            if(next!=null&&last!=null&&SameDragTarget(last,next)||next!=null&&Environment.TickCount64>=until)return next!;
            last=next;
            await Task.Delay(35,stop);
            Guard(ctx.Window,dragging);
        }
    }
    internal async Task<Frame> VerifyLive(WindowContext ctx,Frame reference,VisualAction action){
        var start=InteractionTiming.Now;
        string kind=action.Op=="scroll"?"wheel":"local";
        var frame=Hidden.Length>0||reference.Host!=null?null:await Task.Run(()=>VideoFeed.FreshFrame(ctx,reference.Bounds,stop),stop);
        stop.ThrowIfCancellationRequested();
        if(frame!=null&&SameOwner(ctx,Refresh(ctx))&&Stable(reference,frame,action)){
            Metrics.Record(kind+"-wgc",start);
            return frame;
        }
        Metrics.Record(frame==null?kind+"-unavailable":kind+"-mismatch",start);
        return await Look(ctx,check:false,allowLive:false);
    }
    // Streamed prefix may start a hover. Never press buttons or keys here.
    // Pointer() still runs the full fresh layout and target checks after completion.
    // Keep speculative state on the decision that started it. A rejected
    // plan must not provide a target or timing to the next decision.
    internal sealed record ApproachResult(WindowContext Owner,Point Point,Field? Target,Point Position,long? Arrived){
        internal long? ArrivalFor(WindowContext owner,Point start,Point end,Field current)=>
            Owner==owner&&Point==end&&Position==end&&start==end&&Target is {Whole:false}&&
            VerifiedLanding(Target,current)?Arrived:null;
    }
    internal static bool VerifiedLanding(Field before,Field after)=>
        before is {Sensitive:false,RuntimeId.Length:>0}&&before==after&&
        !before.Area.IsEmpty&&before.Area.Width>0&&before.Area.Height>0;
    static bool MatchesTarget(Field before,Field after){
        // Overlapping geometry alone cannot prove that a replacement button is safe.
        if(before.RuntimeId.Length>0||after.RuntimeId.Length>0)
            return before.RuntimeId==after.RuntimeId&&SameControl(before,after);
        return before.Identity==after.Identity&&SameControl(before,after);
    }
    async Task ConfirmTarget(WindowContext ctx,Point p,Field before,bool final=false){
        var current=await Target(ctx,p);
        if(final&&before.Button)ClickEvidence?.RequireButton(current,p);
        if(!MatchesTarget(before,current)||final&&before.Identity!=current.Identity)
            throw new Reobserve("Target changed before press. Inspect the replacement.");
    }
    internal async Task<ApproachResult> Approach(WindowContext ctx,Frame reference,VisualAction a,CancellationToken cancel){
        var p=Locate(reference,a.X!.Value,a.Y!.Value);
        Guard(ctx.Window);
        if(!ctx.Alive||!reference.SameWindow()||!Hits(ctx.Window,p))
            throw new Reobserve("Target changed before approach.");
        var resting=SharedMouse.At;
        var before=human!=null&&a.Op is "click" or "doubleClick"?await Target(ctx,p):null;
        cancel.ThrowIfCancellationRequested();
        Guard(ctx.Window);CheckPointer(resting);
        if(before is {Whole:true}||ClickEvidence?.RequiresButton==true){
            // Hover can recolor buttons and open menus. Prefetch the control
            // identity here, then make one aimed movement alongside the fresh
            // layout check once the complete plan has arrived.
            return new(ctx,p,before,resting,null);
        }
        using var mouse=new SharedMouse.Hold();
        await mouse.Take(cancel);
        await Move(ctx.Window,p,wheel:a.Op=="scroll",cancel:cancel,
            feedback:before==null?null:()=>ConfirmTarget(ctx,p,before));
        return new(ctx,p,before,p,before==null?null:Environment.TickCount64);
    }
    // Chooses where inside a control to press. Any doubt keeps the exact requested point.
    // The pixels around it were compared for the request, so stay within that region too.
    internal static (Point End,Rectangle? Room) PlanAim(HumanInput hand,Frame reference,Point p,Point resting,Field? field){
        if(field is not {Whole:true,Sensitive:false,Edit:false}||field.RuntimeId.Length==0||field.Area.IsEmpty||!double.IsFinite(field.Area.Width+field.Area.Height))return (p,null);
        var area=Rectangle.FromLTRB((int)Math.Ceiling(field.Area.Left),(int)Math.Ceiling(field.Area.Top),(int)field.Area.Right,(int)field.Area.Bottom);
        if(!reference.Bounds.Contains(area)||HumanInput.Interior(area) is not {} room||!room.Contains(p))return (p,null);
        var reach=new Size(28*reference.Bounds.Width/reference.ImageSize.Width,16*reference.Bounds.Height/reference.ImageSize.Height);
        var end=room.Contains(resting)&&Math.Abs(resting.X-p.X)<=reach.Width&&Math.Abs(resting.Y-p.Y)<=reach.Height?
            resting:hand.Endpoint(p,room,reach);
        return (end,room);
    }
    async Task<(Point End,Rectangle? Room)> Aim(WindowContext ctx,Frame reference,Point p,Task<Field> hit){
        var resting=SharedMouse.At;
        async Task<Field?> Soon(Task<Field> reading){
            if(await Task.WhenAny(reading,Task.Delay(180,stop))!=reading){stop.ThrowIfCancellationRequested();return null;}
            // The caller awaits the same reading and reports its failure.
            return reading.IsCompletedSuccessfully?reading.Result:null;
        }
        var field=await Soon(hit);
        Guard(ctx.Window);CheckPointer(resting);
        var (end,room)=PlanAim(human!,reference,p,resting,field);
        if(end!=p){
            // A wrapped link or an overlapping control can leave a hole in the bounds.
            var other=Hits(ctx.Window,end)?await Soon(Target(ctx,end)):null;
            Guard(ctx.Window);CheckPointer(resting);
            if(other==null||field==null||!VerifiedLanding(field,other))return (p,null);
        }
        return (end,room);
    }
    // Where to hold the pointer for an automatic reading step, in image coordinates.
    // Another place is used only when it scrolls the same pane as the usual one.
    internal async Task<Point> ReadingPoint(WindowContext ctx,Frame frame){
        var usual=new Point(frame.ImageSize.Width*2/5,frame.ImageSize.Height*2/3);
        if(human==null||AccessGate.Stuck(ctx.Pid))return usual;
        Point[] others=[..Enumerable.Range(0,3).Select(_=>human.ReadingPoint(frame.ImageSize))];
        var search=Task.Run(()=>{
            string? Pane(Point image){
                var at=Locate(frame,image.X,image.Y);
                if(!Hits(ctx.Window,at))return null;
                var el=AutomationElement.FromPoint(new System.Windows.Point(at.X,at.Y));
                for(int i=0;i<40&&el!=null;i++,el=TreeWalker.ControlViewWalker.GetParent(el)){
                    var type=el.Current.ControlType;
                    // The wheel changes the value of these instead of scrolling the page.
                    if(type==ControlType.Edit||type==ControlType.ComboBox||type==ControlType.Slider||type==ControlType.Spinner||type==ControlType.List)return null;
                    if(type==ControlType.Document||el.TryGetCurrentPattern(ScrollPattern.Pattern,out var found)&&
                        found is ScrollPattern scroll&&scroll.Current.VerticallyScrollable)
                        return string.Join(".",el.GetRuntimeId()??[]);
                }
                return null;
            }
            if(Pane(usual) is not {Length:>0} home)return usual;
            foreach(var other in others)if(Pane(other)==home)return other;
            return usual;
        },stop);
        if(await Task.WhenAny(search,Task.Delay(400,stop))!=search||!search.IsCompletedSuccessfully){
            stop.ThrowIfCancellationRequested();return usual;
        }
        return search.Result;
    }
    [DllImport("user32.dll")] static extern uint GetDpiForWindow(nint window);
    // Browsers move 100 page pixels for a standard three-line wheel tick.
    // Zero when Windows is set to scroll whole pages.
    internal static double TickHeight(WindowContext ctx,Frame frame)=>
        Math.Max(0,SystemInformation.MouseWheelScrollLines)*100d/3*GetDpiForWindow(ctx.Window)/96*frame.ImageSize.Height/Math.Max(1,frame.Bounds.Height);
    internal int ReadingTicks(WindowContext ctx,Frame frame)=>human?.ReadingTicks(frame.ImageSize.Height*.82,TickHeight(ctx,frame))??
        // Wheel shortens this to the height of the pane that really scrolls.
        (pace==Pace.Robot&&TickHeight(ctx,frame) is >0 and var tick?(int)Math.Clamp(frame.ImageSize.Height*.82/tick,2,10):5);
    // Set only after a verified landing and release on the original editor.
    internal int RefocusPreparation{get;private set;}
    internal async Task Pointer(WindowContext ctx,Frame reference,VisualAction a,bool liveWheel=false,bool conditional=false,FormEntry? form=null,bool finalButton=false,WordPair? wordPair=null,TransferPlan? transfer=null,ScanPair? scan=null,ApproachResult? prior=null,WheelTrail? trail=null,bool shifted=false){
        await Back(ctx);
        RefocusPreparation=0;EditorPending=false;
        long approachStart=Environment.TickCount64;
        bool simple=policy.Browser(ctx)&&a.Op=="click"&&!conditional&&form==null&&wordPair==null&&transfer==null&&ClickEvidence?.RequiresButton!=true&&RequestedWord==null;
        FollowedLink=false;
        var h=ctx.Window;
        var p=Locate(reference,a.X!.Value,a.Y!.Value);
        if(!Screen.AllScreens.Any(s=>s.Bounds.Contains(p)))throw new Reobserve("Point outside the screen.");
        Guard(h);
        if(!Hits(h,p))throw new Reobserve("Control is occluded.");
        var startPoint=SharedMouse.At;
        Field? plannedDrop=null;
        if(a.Op=="drag"&&policy.Enabled){
            // Bind the destination before entering the source hover state.
            var end=Locate(reference,a.X2!.Value,a.Y2!.Value);
            if(!Hits(h,end))throw new Reobserve("Drag end outside window.");
            plannedDrop=await SettledTarget(ctx,end);
            Guard(h);CheckPointer(startPoint);
        }
        var hit=a.Op is not ("scroll" or "move")?a.Op=="drag"?SettledTarget(ctx,p):Target(ctx,p):null;
        if(a.Op=="click"&&ClickEvidence is {RequiresButton:true} proof){
            proof.RequireButton(await hit!,p);
            Guard(h);CheckPointer(startPoint);
        }
        if(form!=null){
            if(a.Op!="click"||hit==null||form.Owner!=ctx||!SameAnchor(finalButton?form.Button:form.Editor,await hit))
                throw new Reobserve("Form target changed. Inspect the current view before proceeding.");
            if(finalButton)await VerifyForm(ctx,form,true);
            Guard(h);CheckPointer(startPoint);
        }
        if(transfer!=null)transfer.RequireField(ctx,hit==null?null:await hit);
        if(prior is {Target:not null} early&&early.Owner==ctx&&early.Point==p&&hit!=null){
            var current=await hit;
            if(!MatchesTarget(early.Target,current)||early.Target.Whole&&early.Target.Identity!=current.Identity)
                throw new Reobserve("Target replaced during early approach.");
        }
        Rectangle? room=null;
        if(human!=null&&hit!=null&&a.Op=="click")(p,room)=await Aim(ctx,reference,p,hit);
        // The wheel needs the same window without a menu over it. Its picture may have changed.
        bool plainWheel=pace==Pace.Robot&&a.Op=="scroll"&&Web(ctx)&&reference.Host==null&&reference.SameWindow()&&Popups(h).Count==0;
        var verify=plainWheel?Task.FromResult(reference):liveWheel&&a.Op=="scroll"?VerifyLive(ctx,reference,a):Look(ctx,check:false);
        async Task Sample(){await ConfirmTarget(ctx,p,await hit!);}
        // A recoverable browser click must check the page before either
        // hand moves. A shifted target gets one new, fully checked approach.
        bool verifyFirst=policy.Instant||simple;
        long? arrived=null;
        async Task TravelToTarget(){
            await Move(h,p,wheel:a.Op=="scroll",room:room,feedback:human!=null&&hit!=null?Sample:null);
            // Start only once movement and device feedback have completed.
            if(human!=null&&hit!=null)arrived=Environment.TickCount64;
        }
        using var mouse=new SharedMouse.Hold();
        bool moved=false;
        async Task Borrow(){
            // A menu that opens on hover needs the pointer to stay.
            await mouse.Take(stop,giveBack:a.Op!="move");
            // The operator may have taken the pointer away after an early approach.
            moved=SharedMouse.At!=startPoint;
            await Back(ctx);
        }
        if(!verifyFirst)await Borrow();
        await Task.WhenAll(verifyFirst?Task.CompletedTask:TravelToTarget(),verify,hit is null?Task.CompletedTask:hit);
        var actual=await verify;
        if(!Stable(reference,actual,a)){
            // Scrolling needs the same pane, not the same picture. A choice just
            // made in this batch often reveals more of the page.
            bool pane=pace==Pace.Robot&&Web(ctx)&&a.Op=="scroll"&&reference.Host==null&&actual.Host==null&&
                actual.Bounds==reference.Bounds&&actual.ImageSize==reference.ImageSize&&actual.SameWindow();
            // Give a loading page one short pause, then follow a clear vertical shift.
            if(simple&&!shifted){
                await Task.Delay(140,stop);
                Guard(h);CheckPointer(startPoint);
                var settled=await Look(ctx,check:false);
                if(settled.Bounds==reference.Bounds&&settled.ImageSize==reference.ImageSize&&settled.Host==null&&reference.Host==null&&
                   PageShift.Find(reference.Jpeg,settled.Jpeg,a.X.Value,a.Y.Value) is {} dy&&(dy!=0||Stable(reference,settled,a))){
                    var before=await hit!;
                    var next=a with{Y=a.Y.Value+dy};
                    var now=await Target(ctx,Locate(settled,next.X!.Value,next.Y!.Value));
                    if(now.Edit==before.Edit&&now.Link==before.Link||dy!=0){
                        Metrics.Milliseconds("page-shift",Math.Abs(dy));
                        await Pointer(ctx,settled,next,liveWheel,shifted:true);
                        return;
                    }
                }
            }
            if(!pane)throw new Reobserve("Target moved. Remaining commands discarded.");
        }
        if(verifyFirst){
            Guard(h);CheckPointer(startPoint);
            await Borrow();
            await TravelToTarget();
        }
        if(a.Op=="move"){
            if(policy.Enabled){
                // Observe the landed hover, including controls that open a menu.
                await Target(ctx,p);
                Check(ctx,p);
            }
            return;
        }
        var landed=hit==null?null:await Target(ctx,p);
        if(a.Op=="click")ClickEvidence?.RequireButton(landed,p);
        if(hit!=null&&(!(policy.Enabled?MatchesTarget(await hit,landed!):SameControl(await hit,landed!))||
           simple&&(await hit).Identity!=landed!.Identity))
        {
            // Hovering can rebuild a menu row or label. Go on only when the picture
            // is still what was planned and the new control reads the same twice.
            if(!simple)throw new Reobserve("Control changed during approach.");
            var again=await Look(ctx,check:false);
            var settled=await Target(ctx,p);
            CheckPointer(p);
            var planned=await hit;
            if(!Stable(reference,again,a)||settled.Edit!=planned.Edit&&!Encloses(planned.Area,settled.Area)||settled.Address||settled.Identity!=landed!.Identity||
               !MatchesTarget(landed,settled))
                throw new Reobserve("Control changed during approach.");
            landed=settled;hit=Task.FromResult(settled);
        }
        if(plannedDrop!=null&&hit!=null&&!SameDragTarget(await hit,landed!))
            throw new Reobserve("Drag source unavailable or replaced.");
        if(policy.Enabled&&hit!=null&&(await hit).Identity!=landed!.Identity)
            throw new Reobserve("Control identity changed at landing.");
        if(human!=null&&landed!=null&&hit!=null&&a.Op is "click" or "rightClick" or "doubleClick"){
            var expected=await hit;
            arrived=VerifiedLanding(expected,landed)?(moved?null:prior?.ArrivalFor(ctx,startPoint,p,expected))??arrived:null;
        }
        async Task Confirm(){
            transfer?.RequireField(ctx,landed);
            if(form!=null){
                if(landed==null||!SameAnchor(finalButton?form.Button:form.Editor,landed))
                    throw new Reobserve("Form target was replaced. No click sent.");
                if(finalButton)await VerifyForm(ctx,form,true);
            }
            await ConfirmTarget(ctx,p,landed!,true);
            if(conditional&&!await ReturnTarget(ctx,p))
                throw new Reobserve("The interrupted editor changed before the return click.");
            // Latch before the down event. A cancellation during the hold
            // still releases the button and can complete the submission.
            if(RequestedWord!=null)await GuardWordPointer(a,landed,plannedDrop);
            if(wordPair!=null){
                await BindWordPair(wordPair,ctx,landed!,p);
                if(wordPair.Bound)await ConfirmTarget(ctx,p,landed!,true);
            }
            if(landed!=null)RefuseRepeat(ctx,landed,a);
            if(finalButton)form?.OnFinalCommit?.Invoke();
        }
        FollowedLink=hit!=null&&(await hit).Link;
        Check(ctx,p);
        switch(a.Op){
            case "scroll":
                await Wheel(ctx,p,a.Amount!.Value,scan,reference,trail);
                break;
            case "drag":
                var end=Locate(reference,a.X2!.Value,a.Y2!.Value);
                await Drag(ctx,reference,p,end,landed,plannedDrop,Confirm);
                break;
            case "rightClick":
                await Press(ctx,p,8,16,confirm:Confirm,arrived:arrived);
                Metrics.Clicked();break;
            default:
                bool twice=a.Op=="doubleClick";
                await Click(ctx,p,twice,confirm:Confirm,arrived:arrived);
                if(finalButton&&form!=null)form.BeforePress=actual;
                if(form!=null&&!finalButton&&human!=null)
                    form.ApproachMs=(int)Math.Clamp(Environment.TickCount64-approachStart,0,280);
                if(a.Op=="click"&&human?.Behavior is {CanResumeRhythm:true}&&
                   resumeBoundary is {ExactAtReview:true,Sent:>0} work&&ctx==work.Owner&&
                   landed is {Edit:true,Address:false}&&landed.RuntimeId==work.Editor.RuntimeId&&
                   landed.Identity==work.Editor.Identity&&landed.Area==work.Editor.Area)
                    RefocusPreparation=(int)Math.Clamp(Environment.TickCount64-approachStart,0,280);
                if(twice){
                    if(pace!=Pace.Robot)await Task.Delay(human?.DoubleClickGap()??62,stop);
                    Guard(h);CheckPointer(p);
                    if(!ctx.Alive||!Hits(h,p))throw new Reobserve("Second click cancelled.");
                    await Click(ctx,p,twice,second:true,confirm:Confirm);
                    if(wordPair?.Bound==true)await SealWordPair(wordPair,ctx,p);
                }
                if(policy.Enabled&&landed is {Edit:true,Address:false,RuntimeId.Length:>0}&&(Web(ctx)||landed.PlainEdit))
                    await AwaitEditorFocus(ctx,p,landed);
                break;
        }
    }
    // Native controls and browsers may briefly retain capture during a focus
    // change. Only poll the exact editor just clicked. No key is sent here.
    internal bool EditorPending{get;private set;}
    async Task AwaitEditorFocus(WindowContext owner,Point point,Field expected){
        long deadline=Environment.TickCount64+350;
        do{
            Check(owner,point);
            var info=new GuiInfo{Size=Marshal.SizeOf<GuiInfo>()};
            if(!GetGUIThreadInfo(0,ref info)||info.Active!=owner.Window||info.Menu!=0||info.Move!=0)break;
            if(info.Capture==0&&info.Focus!=0){
                var current=await Target(owner);
                Check(owner,point);
                if(current.Edit&&current.RuntimeId==expected.RuntimeId&&current.Area==expected.Area)return;
            }else{
                if(info.Capture!=0&&GetAncestor(info.Capture,2)!=owner.Window)break;
                await Task.Yield();
            }
        }while(Environment.TickCount64<deadline);
        // A page may open its own box instead. The next picture shows it. The
        // caller still refuses any key planned for the original box.
        if(Web(owner)){EditorPending=true;return;}
        throw new Reobserve("Clicked editor did not acquire focus. No keys sent.");
    }
    internal static bool SameEditorRegion(System.Windows.Rect before,System.Windows.Rect after,Rectangle child){
        if(before.IsEmpty||before.Width<=0||before.Height<=0)return false;
        if(before.IntersectsWith(after))return true;
        // A transient accessibility node can lack geometry. Use only a child
        // window entirely inside the last verified field, never the whole app.
        return (after.IsEmpty||after.Width==0||after.Height==0)&&child.Width>0&&child.Height>0&&
            before.Contains(new System.Windows.Rect(child.X,child.Y,child.Width,child.Height));
    }
    // Some editors derive an untitled document's caption from the first line.
    // Accept only a typed prefix, in the same focused editor, never a tab switch.
    internal static bool DraftCaption(string caption,ReadOnlySpan<char> sent){
        int end=sent.IndexOfAny('\n','\t');
        if(end>=0)sent=sent[..end];
        sent=sent.Trim();
        var title=caption.AsSpan().TrimStart('*').TrimStart();
        int split=title.IndexOf(" - ",StringComparison.Ordinal);
        if(split>0)title=title[..split];
        return title.Length>0&&sent.StartsWith(title,StringComparison.Ordinal);
    }
    // Several browser editors can share one native HWND. Reconfirm the actual
    // accessibility node. Values stay local and only for a field known to start empty.
    internal enum EntryStatus { Lost, Empty, Present, Mismatch, Pending }
    internal static EntryStatus EntryProgress(string expected,int count,string actual){
        var dispatched=expected.AsSpan(0,count);
        if(dispatched.SequenceEqual(actual.AsSpan()))return EntryStatus.Present;
        return dispatched.StartsWith(actual.AsSpan(),StringComparison.Ordinal)?EntryStatus.Pending:EntryStatus.Mismatch;
    }
    static EntryStatus ProbeEntry(string id,string? expected,int count,bool inspect,WordRange? range=null,NativeInsertion? insertion=null,InlineInsertion? inline=null,bool suggestions=false,bool adopted=false){
        try{
            var node=FocusedEditor(suggestions);
            if(node==null||string.Join(".",node.GetRuntimeId()??[])!=id||
               !node.Current.IsEnabled||node.Current.IsPassword)return EntryStatus.Lost;
            if(insertion!=null){
                if(!node.Current.HasKeyboardFocus||node.Current.IsOffscreen)return EntryStatus.Lost;
                if(insertion.Inspect(node,expected,count) is {} result)return result;
            }
            if(inline!=null){
                if(!node.Current.HasKeyboardFocus||node.Current.IsOffscreen)return EntryStatus.Lost;
                if(inline.Inspect(node,expected,count) is {} checkedRange)return checkedRange;
            }
            if(range is {Selected.Length:>0}){
                if(!node.Current.HasKeyboardFocus||node.Current.IsOffscreen||ReadWord(node) is not {} current)
                    return EntryStatus.Lost;
                return range.Progress(current,expected,count);
            }
            bool list=(adopted||suggestions)&&node.Current.ControlType==ControlType.ComboBox;
            if(!inspect||node.Current.ControlType!=ControlType.Edit&&!list||
               !node.TryGetCurrentPattern(ValuePattern.Pattern,out var raw)||raw is not ValuePattern value)
                return expected==null?EntryStatus.Present:EntryStatus.Lost;
            var actual=value.Current.Value;
            if(expected==null)return actual==""?EntryStatus.Empty:EntryStatus.Present;
            if(range!=null){
                if(actual==range.Line&&count>0&&range.Selected!=expected[..count])return EntryStatus.Pending;
                if(actual.Length<range.Left.Length+range.Right.Length||!actual.StartsWith(range.Left,StringComparison.Ordinal)||
                   !actual.EndsWith(range.Right,StringComparison.Ordinal))return EntryStatus.Mismatch;
                actual=actual[range.Left.Length..^range.Right.Length];
            }
            // A suggestion list may complete the word after the typed letters.
            if(list&&count>0&&actual.StartsWith(expected[..count],StringComparison.Ordinal))return EntryStatus.Present;
            return EntryProgress(expected,count,actual);
        }catch(Exception ex)when(ex is InvalidOperationException or ElementNotAvailableException or COMException){
            return EntryStatus.Lost;
        }
    }
    internal static string EntryRecovery(bool empty,int sent,int total,bool space)=>
        $"Entry interrupted after {sent} of {total} UTF-16 units dispatched. Check the partial edit. "+
        (space?"The last dispatched character was a space. ":"")+
        (empty?"The field started empty. Verify its current contents and availability. Preserve an intact prefix. Replace only a confirmed incorrect partial entry of your own.":
        "Preserve existing content. Do not repeat the full entry.");
    internal static int YieldEvery(Pace speed)=>speed switch{Pace.Detailed=>1,Pace.Humanized=>1,Pace.Quick=>8,_=>4};
    internal async Task<bool> AddressReady(WindowContext ctx,string expected){
        // Suggestions and accessibility values can lag the final SendInput event.
        // Poll only the same focused field. Never resend text or accept a partial match.
        var pointer=SharedMouse.At;
        var focus=KeyFocus(ctx.Window);
        var start=InteractionTiming.Now;
        for(int i=0;i<3;i++){
            if(i>0)await Task.Delay(i*55,stop);
            Guard(ctx.Window);
            if(SharedMouse.At!=pointer||!ctx.Alive||focus!=KeyFocus(ctx.Window))return false;
            if(await MatchAddress(ctx,expected)){
                Metrics.Record("address-match",start);
                return true;
            }
        }
        Metrics.Record("address-miss",start);
        return false;
    }
    // Accessibility text can lag far behind on heavy pages. The keys were sent to
    // this verified field one by one, and the page that opens is inspected next.
    internal async Task<bool> StillInAddress(WindowContext ctx,string id)=>
        id.Length>0&&await Target(ctx) is {Edit:true,Address:true} field&&field.RuntimeId==id;
    internal string TypedInto=>typedField?.RuntimeId??"";
    async Task<bool> MatchAddress(WindowContext ctx,string expected){
        Guard(ctx.Window);
        var handle=KeyFocus(ctx.Window);
        var field=await Target(ctx);
        if(!Web(ctx)||!field.Address||!field.Edit||typedField==null||typedField.RuntimeId!=field.RuntimeId){
            AddressNote=$"field edit={field.Edit} address={field.Address} same={typedField?.RuntimeId==field.RuntimeId}";
            return false;
        }
        Guard(ctx.Window);
        if(!ctx.Alive||handle!=KeyFocus(ctx.Window)||field.Text==null){AddressNote="focus or value unavailable";return false;}
        // Browsers append a selected suggestion. Enter would open that address
        // instead, so remove the suggestion and read the field again.
        if(field.Text.Length>expected.Length&&field.Text.StartsWith(expected,StringComparison.Ordinal)){
            await Chord(ctx.Window,[46]);
            AddressNote="suggestion removed";
            return false;
        }
        if(field.Text!=expected){
            // Lengths only. Never log what was typed.
            int same=field.Text.AsSpan().CommonPrefixLength(expected);
            AddressNote=$"length {field.Text.Length} of {expected.Length}, first {same} match";
            return false;
        }
        confirmedAddress=field;
        return true;
    }
    internal string AddressNote{get;private set;}="";
    // A fresh, monitored browser edit can end with a blinking caret. Keep
    // only the identity, geometry and signature for read-only final review.
    internal async Task<System.Windows.Rect?> FocusedEditorArea(WindowContext ctx){
        if(!policy.Browser(ctx)||AccessGate.Stuck(ctx.Pid))return null;
        try{
            return await Task.Run<System.Windows.Rect?>(()=>{
                var el=FocusedEditor(true);
                return el!=null&&el.Current is {HasKeyboardFocus:true,IsPassword:false,IsOffscreen:false}&&
                    el.TryGetCurrentPattern(ValuePattern.Pattern,out var raw)&&!((ValuePattern)raw).Current.IsReadOnly?
                    el.Current.BoundingRectangle:null;
            }).WaitAsync(TimeSpan.FromMilliseconds(450),stop);
        }catch(Exception e)when(e is TimeoutException or InvalidOperationException or ElementNotAvailableException or COMException){return null;}
    }
    // After a page repaint, the next key may follow only in the
    // editor that was clicked, or in one holding exactly what was typed.
    internal async Task<bool> EditorReady(WindowContext ctx,Point? clicked,string? typed){
        if(!policy.Browser(ctx)||AccessGate.Stuck(ctx.Pid)||clicked==null&&typed==null)return false;
        try{
            return await Task.Run(()=>{
                var el=FocusedEditor(true);
                return el!=null&&el.Current is {IsPassword:false,IsEnabled:true,IsOffscreen:false}&&
                    el.TryGetCurrentPattern(ValuePattern.Pattern,out var raw)&&raw is ValuePattern v&&!v.Current.IsReadOnly&&
                    (typed!=null?v.Current.Value==typed:el.Current.BoundingRectangle.Contains(new System.Windows.Point(clicked!.Value.X,clicked.Value.Y)));
            }).WaitAsync(TimeSpan.FromMilliseconds(600),stop);
        }catch(Exception e)when(e is TimeoutException or InvalidOperationException or ElementNotAvailableException or COMException){return false;}
    }
    internal sealed record BrowserEdit(WindowContext Owner,string Id,System.Windows.Rect Area,Transfer.TextSignature Content){
        // Chrome's Find field narrows to show the match count. Record that
        // geometry at the last key's readback, never during final approval.
        internal static bool Narrowed(System.Windows.Rect before,System.Windows.Rect after)=>
            !before.IsEmpty&&!after.IsEmpty&&before.Location==after.Location&&before.Height==after.Height&&
            after.Height>0&&after.Width>0&&after.Width<before.Width;
        internal static System.Windows.Rect AfterTyping(Field field){
            try{
                var el=AutomationElement.FocusedElement;
                if(el!=null&&string.Join(".",el.GetRuntimeId()??[])==field.RuntimeId&&
                   el.Current is {FrameworkId:"Chrome",HasKeyboardFocus:true,IsEnabled:true,IsPassword:false,
                       IsOffscreen:false,BoundingRectangle:var area} info&&
                   info.ControlType==ControlType.Edit&&Narrowed(field.Area,area))
                    return area;
            }catch(Exception e)when(e is InvalidOperationException or ElementNotAvailableException or COMException){}
            return field.Area;
        }
        internal bool MatchesFocus(){
            try{
                var el=AutomationElement.FocusedElement;
                return el!=null&&string.Join(".",el.GetRuntimeId()??[])==Id&&
                    el.Current.ControlType==ControlType.Edit&&el.Current.FrameworkId=="Chrome"&&
                    el.Current.HasKeyboardFocus&&el.Current.IsEnabled&&!el.Current.IsOffscreen&&
                    !el.Current.IsPassword&&el.Current.BoundingRectangle==Area&&
                    el.TryGetCurrentPattern(ValuePattern.Pattern,out var raw)&&raw is ValuePattern v&&
                    !v.Current.IsReadOnly&&Content.Matches(v.Current.Value);
            }catch(Exception e)when(e is InvalidOperationException or ElementNotAvailableException or COMException){return false;}
        }
    }
    internal BrowserEdit? LastBrowserEdit{get;private set;}
    internal bool TypedAddress{get;private set;}
    Field? confirmedAddress,typedField;
    internal static bool ScrollKey(VisualAction a)=>a.Op=="key"&&a.Value?.ToLowerInvariant() is "pagedown" or "pageup" or "ctrl+home" or "ctrl+end";
    internal async Task Keyboard(WindowContext ctx,VisualAction a,Bitmap? capture,bool addressOnly=false,long? entryStart=null,bool conditional=false,FormEntry? form=null,int directLead=0,Action<EntryProof>? confirmEntry=null,WordPair? wordPair=null,TransferPlan? transfer=null){
        TextTransferNote=null;LastTransferSite=null;
        TypedAddress=false;typedField=null;LastBrowserEdit=null;
        var expectedAddress=confirmedAddress;
        confirmedAddress=null;
        var h=ctx.Window;
        // A click elsewhere must not move the keyboard focus halfway through a text.
        using var mouse=new SharedMouse.Hold();
        await mouse.Take(stop,move:false);
        await Back(ctx);
        Guard(h);
        BeforeWheel=policy.Enabled&&ScrollKey(a)&&Web(ctx)?Glimpse.Take(Frame.Rect(h)):null;
        var key=a.Value?.ToLowerInvariant();
        if(transfer!=null&&Popups(h).Count>0)throw new Handoff("A menu interrupted the text transfer.");
        if(conditional&&Popups(h).Count>0)throw new Reobserve("A popup interrupted the return to typing.");
        // An open menu holds the keyboard. It has no editable field to verify.
        if(RequestedWord!=null&&Popups(h).Count>0)throw new Reobserve("The original editor is covered by a menu.");
        if(a.Op=="key"&&expectedAddress==null&&MenuKeys.Contains(key!)&&Popups(h).Count>0){await Chord(h,Chords.All[key!]);return;}
        var focus=KeyFocus(h);
        bool navigate=a.Op=="key"&&key is "ctrl+t" or "ctrl+l" or "ctrl+f" or "ctrl+tab" or "ctrl+shift+tab" or "alt+left" or "alt+right" or "tab" or "shift+tab" or "pageup" or "pagedown" or "ctrl+home" or "ctrl+end";
        async Task<Field> FocusedField(){
            for(int attempt=0;attempt<2;attempt++){
                var before=KeyFocus(h);
                var candidate=await Target(ctx);
                if(before==KeyFocus(h)){focus=before;return candidate;}
                if(ctx.App?.LocalEditor!=true)break;
                await Task.Delay(45,stop);
            }
            throw new Reobserve("Editor is still changing. Inspect for partial input.");
        }
        bool transferTab=transfer!=null&&a.Op=="key"&&key is "tab" or "shift+tab";
        if(policy.Browser(ctx)&&a.Op=="type"&&!addressOnly&&!conditional&&form==null&&transfer==null&&!AccessGate.Stuck(ctx.Pid)){
            var resting=SharedMouse.At;
            await AwaitWebEditor(h,()=>{Guard(h);CheckPointer(resting);});
        }
        var field=navigate&&RequestedWord==null&&!transferTab?null:await FocusedField();
        // Ctrl+L can take a moment on a busy or blank page.
        for(int i=0;i<8&&addressOnly&&policy.Enabled&&field is not {Edit:true,Address:true};i++){
            await Task.Delay(50,stop);
            field=await FocusedField();
        }
        if(transferTab){
            transfer!.RequireDeparture(ctx,focus,field,key!);
            Transfers.CheckCopy();
        }else if(transfer!=null&&key is not ("ctrl+x" or "ctrl+c")){
            transfer.RequireField(ctx,field);
            if(key is "home" or "end" or "ctrl+a")transfer.PinPlacement(focus);
        }
        if(RequestedWord!=null)wordTarget.Require(field);
        if(field!=null)RefuseRepeat(ctx,field,a);
        void Ready(){
            Guard(h);
            if(KeyFocus(h)!=focus||!ctx.Alive)throw new Reobserve("Focus changed. Check for partial input.");
        }
        Ready();
        if(conditional){
            if(resumeBoundary is not {ExactAtReview:true} work||work.Owner!=ctx||
               field is not {Edit:true,Address:false}||field.RuntimeId!=work.Editor.RuntimeId||
               field.Identity!=work.Editor.Identity||field.Area!=work.Editor.Area||
               !(PlannedSuffix(a)||a.Op=="key"&&key=="end"&&await ResumeCaret(ctx,work)==CaretState.Elsewhere))
                throw new Reobserve("The original editor or caret is no longer confirmed. No conditional key sent.");
            Ready();
        }
        if(addressOnly&&field is not {Edit:true,Address:true})
            throw new Reobserve("Address bar unavailable. Inspect the window.");
        if(expectedAddress!=null&&(a.Op!="key"||key!="enter"||field?.RuntimeId!=expectedAddress.RuntimeId||field.Text!=expectedAddress.Text))
            throw new Reobserve("Address focus changed. Inspect the active field.");
        if(a.Op=="key"){
            if(resumeBoundary is {} partial&&field?.RuntimeId==partial.Editor.RuntimeId&&
               key is "backspace" or "delete" or "ctrl+x" or "ctrl+v" or "ctrl+z" or "ctrl+y")
                throw new Reobserve("Preserve the interrupted field. Check its text before making another edit.");
            bool copy=key is "ctrl+c" or "ctrl+x";
            if((copy||key=="ctrl+v")&&(AccessGate.Stuck(ctx.Pid)||field==null||field.RuntimeId.StartsWith("window:",StringComparison.Ordinal)))
                throw new Handoff("Clipboard target unverified.");
            if(copy||key=="ctrl+v"){
                await TextShortcut(ctx,field!,focus,key!,Ready,transfer);
                return;
            }
            var atCommand=SharedMouse.At;
            Func<Task>? verifyEnd=null;
            if(key=="end"&&resumeBoundary is {Insertion:not null} native&&ctx==native.Owner){
                verifyEnd=async ()=>{
                    if(field?.RuntimeId!=native.Editor.RuntimeId||
                       await ResumeCaret(ctx,native) is not (CaretState.AtEnd or CaretState.Elsewhere))
                        throw new Reobserve("The partial document changed before End. Inspect the current text.");
                };
            }
            await Chord(h,Chords.All[key!],focus,
                (human?.Behavior!=null||pace==Pace.Robot)&&Web(ctx)&&field is {Edit:true,Address:false}?field.RuntimeId:null,
                null,verifyEnd);
            if(key=="ctrl+a"&&policy.Browser(ctx)&&field is {Edit:true,Address:false,PlainEdit:true}){
                // The browser reports a new selection a moment later. Typing before
                // that would be checked as an insertion instead of a replacement.
                long until=Environment.TickCount64+400;
                while(Environment.TickCount64<until){
                    bool all;
                    try{all=await Task.Run(()=>ReadSelection(field.RuntimeId,true),stop).WaitAsync(TimeSpan.FromMilliseconds(300),stop) is {} now&&
                        now.Selected.Length==now.Line.Length;}
                    catch(Exception e)when(e is Reobserve or TimeoutException){all=false;}
                    Ready();
                    if(all)break;
                    await Task.Delay(20,stop);
                }
            }
            if(policy.Enabled&&key=="end"&&resumeBoundary is {} boundary&&
               ctx==boundary.Owner&&field?.RuntimeId==boundary.Editor.RuntimeId){
                // SendInput may finish before the application applies End.
                // Observe only this explicit key. Never resend or use the
                // observation as a substitute for GuardResumedText.
                long began=InteractionTiming.Now;
                long until=Environment.TickCount64+200;
                bool pendingEnd=false;
                while(true){
                    Ready();CheckPointer(atCommand);
                    var caret=await ResumeCaret(ctx,boundary);
                    Ready();CheckPointer(atCommand);
                    if(caret==CaretState.AtEnd)break;
                    if(caret!=CaretState.Elsewhere||Environment.TickCount64>=until)
                        throw new Reobserve("End could not be confirmed. Inspect the editor before resuming.");
                    pendingEnd=true;
                }
                Metrics.Record("resume-end",began);
                if(pendingEnd)Metrics.Record("resume-end-pending",began);
            }
            return;
        }
        if(a.Op=="paste"){
            if(ctx.App?.LocalEditor!=true||ctx.App.Name=="Notepad"||capture==null||
               field is not {Edit:true,Address:false}||field.RuntimeId.Length==0||
               AccessGate.Stuck(ctx.Pid)||field.RuntimeId.StartsWith("window:",StringComparison.Ordinal))
                throw new Handoff("Paste requires a verified local image editor.");
            await PasteImage(ctx,field,focus,capture);
            return;
        }
        if(field is not {Edit:true})throw new Reobserve("Focus an editable area before typing.");
        var value=a.Value!;
        var origin=entryOrigin;
        if(wordPair!=null){
            wordPair.Require(ctx,focus,field,SharedMouse.At);
            if(!wordPair.Selected||RequestedWord==null||!ctx.Valid||resumeBoundary!=null)
                throw new Handoff("Original selection unavailable. No replacement sent.");
        }
        if(RequestedWord!=null&&(field.Address||!RequestedWord.MatchesInput(value)||resumeBoundary!=null))
            throw new Reobserve("Use only the requested replacement in the selected document text. No text sent.");
        if(human!=null){
            int desired=human.TypeStart();
            int remaining=InputPacing.EntryRemaining(desired,entryStart,Environment.TickCount64);
            int prepared=InputPacing.FormPreparation(human,form,value,entryStart,remaining);
            remaining-=prepared;
            int direct=InputPacing.DirectRemaining(remaining,directLead,
                !entryStart.HasValue&&!conditional&&!addressOnly&&form==null&&resumeBoundary==null&&
                !field.Address&&!field.Sensitive&&field.RuntimeId.Length>0&&(Web(ctx)||field.PlainEdit));
            if(direct<remaining)Metrics.Milliseconds("entry-planned",remaining-direct);
            remaining=direct;
            if(prepared>0)Metrics.Milliseconds("form-preparation",prepared);
            if(entryStart.HasValue){
                Metrics.Milliseconds("entry-overlap",desired-remaining);
                if(resumeBoundary is {} work&&ctx==work.Owner&&field.RuntimeId==work.Editor.RuntimeId&&
                   FollowsPrefix(work.Command,work.Sent,value))
                    Metrics.Milliseconds("resume-overlap",desired-remaining);
            }
            long preparation=InteractionTiming.Now;
            if(remaining>0)await Task.Delay(remaining,stop);
            Metrics.Record("entry-prepare",preparation);
            Ready();
        }
        bool addressInput=field.Address&&Web(ctx);
        if((Web(ctx)||field.Address||!field.Multiline)&&value.IndexOfAny(['\n','\t'])>=0)
            throw new Reobserve("This field requires plain single-line input.");
        var start=InteractionTiming.Now;
        bool separator=false;
        var pointer=SharedMouse.At;
        int sinceBoundary=0;
        bool rebound=false;
        int typed=0;
        // A fast switch after SendInput can run before a native edit control
        // has accepted the final characters. Verify plain, single-field entries
        // using the same focused value readback as browser editors. Do not
        // treat a multi-cell plan or a multiline selection as one value.
        bool nativeDocument=field.WritableDocument&&ctx.App?.LocalEditor==true&&!InSheet(h,focus);
        bool nativeEntry=!Web(ctx)&&(field.PlainEdit||nativeDocument)&&value.IndexOfAny(['\n','\t'])<0;
        bool watch=(human?.Behavior!=null||pace==Pace.Robot)&&(Web(ctx)||nativeEntry)&&!addressInput&&field.RuntimeId.Length>0;
        if(origin!=null&&(!watch||conditional||addressOnly||form!=null))
            throw new Handoff(FocusCheckpoint.Changed);
        WordRange? range=await GuardResumedText(ctx,field,value);
        bool resuming=range!=null;
        if(resuming){watch=true;Ready();}
        if(!resuming&&(PreserveWordEdges||RequestedWord!=null)&&!field.Address&&WordReplacement(value)){
            bool accessible=field.RuntimeId.Length>0&&!field.RuntimeId.StartsWith("window:",StringComparison.Ordinal)&&
                !AccessGate.Stuck(ctx.Pid);
            if(!accessible&&(RequireSelectedWord||RequestedWord!=null))
                throw new Reobserve("Cannot check the selected word in this field. No text sent.");
            var selection=accessible?await CheckWord(ctx,field,focus,Ready,wordPair,value):null;
            if(selection!=null){
                // With a verified separator kept in the document, replacing
                // "old " with "new " needs only the new word. Do not trim any
                // other literal or presume that this separator exists.
                var checkedValue=selection.CheckedLiteral(value);
                if(checkedValue.Length!=value.Length)Metrics.Record("separator-retained",start);
                value=checkedValue;
                range=selection;watch=true;
            }
        }
        if(wordPair!=null&&(range==null||!wordPair.Consumed))
            throw new Handoff("Could not verify the selected word. No replacement sent.");
        bool empty=false;
        var priorNative=resuming&&resumeBoundary?.Insertion!=null?resumeBoundary:null;
        var insertion=priorNative?.Insertion??(watch&&nativeEntry&&range==null&&value.Length<=WordDocumentLimit
            ?new NativeInsertion(nativeDocument):null);
        var inline=InlineInsertion.Plan(field,value,nativeDocument,
            !watch||range!=null||form!=null||focus==0||addressOnly||addressInput||InSheet(h,focus),browser:Web(ctx),hints:policy.Enabled);
        bool suggestions=policy.Browser(ctx),adopted=false;
        System.Windows.Rect? deliveredArea=null;
        using var burst=watch&&!field.Address&&!value.Any(c=>char.IsControl(c)||char.IsSurrogate(c))
            ?MeasureEntry(start):null;
        async Task CheckEntry(int count,bool first=false,bool held=false,bool shifted=false){
            void CheckReady(){
                if(!shifted){Ready();return;}
                Guard(h,own:[KeyLayout.Shift]);
                if(KeyFocus(h)!=focus||!ctx.Alive||!ctx.Valid||GetAsyncKeyState(KeyLayout.Shift)>=0)
                    throw new Reobserve("Editor or Shift changed. Inspect partial input.");
            }
            if(!watch)return;
            var id=field.RuntimeId;
            EntryStatus status;
            System.Windows.Rect? checkedArea=null;
            // A script may move the caret without changing any text. Confirm
            // the current insertion point before every further resumed key,
            // including a second letter while its partner is held.
            var boundary=resuming&&priorNative==null&&resumeBoundary is {} pending&&count>0&&count<value.Length?
                new PausedEdit(ctx,pending.Editor,pending.Command,pending.Sent+count,pointer):null;
            long checkStart=InteractionTiming.Now;
            try{
                long deadline=Environment.TickCount64+(held?85:800);
                do{
                    var probe=Task.Run(()=>{
                        // On a native return the protected range is the entire
                        // original line, including the retained prefix.
                        var result=priorNative!=null?
                            ProbeEntry(id,priorNative.Command,priorNative.Sent+count,true,insertion:insertion):
                            ProbeEntry(id,empty||resuming||inline?.Bound==true||range!=null&&!first?value:null,
                                count,first||empty||range!=null,range,insertion,inline,suggestions,adopted);
                        if(first&&origin!=null){
                            try{origin.Require(ctx,focus,field,ReadSelection(id,true));}
                            catch(Reobserve){throw new Handoff(FocusCheckpoint.Changed);}
                        }
                        if(result==EntryStatus.Present&&boundary!=null&&InspectCaret(boundary)!=CaretState.AtEnd)
                            return EntryStatus.Lost;
                        // The page can disable the editor between reading
                        // IsEnabled and reading the value for the last key.
                        // Confirm focus again *after* the value readback.
                        if((policy.Enabled||insertion?.Bound==true||inline?.Bound==true||range is {Selected.Length:>0})&&(result is EntryStatus.Present or EntryStatus.Empty)&&
                           ProbeEntry(id,null,0,false,suggestions:suggestions)==EntryStatus.Lost)return EntryStatus.Lost;
                        if(human!=null&&suggestions&&empty&&!held&&count==value.Length&&result==EntryStatus.Present&&
                           field is {PlainEdit:true,Address:false,Sensitive:false}&&!resuming&&!conditional&&!addressOnly&&!rebound&&form==null)
                            checkedArea=BrowserEdit.AfterTyping(field);
                        return result;
                    },stop);
                    status=await probe.WaitAsync(TimeSpan.FromMilliseconds(Math.Max(1,deadline-Environment.TickCount64)),stop);
                    if(checkedArea!=null)deliveredArea=checkedArea;
                    CheckReady();
                    if(pointer!=SharedMouse.At)throw new OperatorIntervention("Pointer moved during input verification.");
                    // Accessibility sometimes trails SendInput by a frame. Only
                    // observe an intact shorter prefix. Never resend a character.
                }while(status==EntryStatus.Pending&&!held&&Environment.TickCount64<deadline);
            }catch(TimeoutException){status=EntryStatus.Lost;}
            finally{burst?.Checked(checkStart,InteractionTiming.Now);}
            CheckReady();
            if(pointer!=SharedMouse.At)throw new OperatorIntervention("Pointer moved during input verification.");
            if(first){
                if(wordPair!=null){
                    wordPair.ConfirmFirst(ctx,KeyFocus(h),field,SharedMouse.At,status);
                    if(!ctx.Valid||Popups(h).Count>0)throw new Handoff("Editor changed before replacement.");
                }
                empty=range==null&&status==EntryStatus.Empty;
                if(inline?.Bound!=true)inline=null;
                if(insertion?.Bound!=true){
                    insertion=null;
                    // No readback contract for an existing rich document.
                    // Keep its original focus guards and visual verification.
                    if(nativeDocument&&range==null&&inline==null)watch=false;
                }
            }
            if(status==EntryStatus.Lost&&suggestions&&!held&&!adopted&&empty&&count>0&&!resuming&&range==null&&
               form==null&&transfer==null&&wordPair==null&&insertion==null&&inline==null){
                long until=Environment.TickCount64+700;
                do{
                    var before=field;
                    var next=await Task.Run(()=>ReplacementEditor(h,before,value[..count]),stop).WaitAsync(TimeSpan.FromSeconds(1),stop);
                    CheckReady();
                    if(pointer!=SharedMouse.At)throw new OperatorIntervention("Pointer moved during input verification.");
                    if(next!=null){field=next;adopted=true;return;}
                    await Task.Delay(30,stop);
                }while(Environment.TickCount64<until);
            }
            if(status is EntryStatus.Mismatch or EntryStatus.Lost or EntryStatus.Pending){
                // A held sequence is unwound by Roll's finally before any wait.
                if(resuming&&resumeBoundary is {} prior&&count>0){
                    int totalSent=prior.Sent+count;
                    pausedEdit=new(ctx,field,prior.Command,totalSent,pointer,prior.Insertion);
                    resumeBoundary=null;
                    throw new Reobserve(EntryRecovery(true,totalSent,prior.Command.Length,prior.Command[totalSent-1]==' '));
                }
                if(empty&&count>0)pausedEdit=new(ctx,field,value,count,pointer,insertion);
                throw new Reobserve(EntryRecovery(empty,count,value.Length,count>0&&value[count-1]==' '));
            }
        }
        await CheckEntry(0,first:true);
        entryOrigin=null;
        if(form!=null){
            if(!empty||!SameAnchor(form.Editor,field)||value!=form.Literal)
                throw new Reobserve("The planned editor is not empty or changed. Inspect before entering text.");
            await VerifyForm(ctx,form,false);
            Ready();
        }
        // The planner has selected the exact suffix and GuardResumedText checked
        // the insertion point. Let the first two single presses prove progress
        // before allowing fluent timing for the remainder of this literal only.
        var returning=resuming&&human?.Behavior is {CanResumeRhythm:true}&&!addressInput&&
            resumeBoundary is {ExactAtReview:true,Sent:>0}&&value.Length>2&&
            !value.Any(ch=>char.IsSurrogate(ch)||char.IsControl(ch))?resumeBoundary:null;
        var originalLayout=returning!=null?KeyLayout.Of(focus):default;
        bool originalCaps=returning!=null&&KeyLayout.CapsLock;
        bool recovered=false;
        bool exactField=watch&&empty&&range==null&&!addressInput&&!value.Any(ch=>char.IsControl(ch)||char.IsSurrogate(ch));
        if(resuming&&resumeBoundary is {} originalEntry)
            attempt?.Arm(field,originalEntry.ExactAtReview,originalEntry.Command,originalEntry.Sent,originalEntry.Insertion);
        else attempt?.Arm(field,watch&&range==null&&inline==null&&!addressInput&&!addressOnly,value,0,insertion);
        burst?.Prepare(value,exactField&&form==null&&!resuming);
        int ReleaseDelay(int remaining,int planned=0){
            int delay=InputPacing.ReleaseAfterEntry(human!,remaining,typed==value.Length,exactField,form,value);
            if(delay<remaining)Metrics.Milliseconds("entry-tail-removed",remaining-delay);
            return burst?.BeforeCheck(planned,delay)??delay;
        }
        using var typingPrecision=range==null&&!addressInput?TypingTimer(value,exactField):null;
        DraftCorrection? correction=null;
        nint draftLayout=0;
        if(AllowDraftCorrections&&human?.Behavior!=null&&nativeEntry&&watch&&!resuming&&!conditional&&
           !addressOnly&&form==null&&transfer==null&&wordPair==null&&range==null&&!rebound&&
           focus!=0&&Hidden.Length==0&&!AccessGate.Stuck(ctx.Pid)&&!KeyLayout.CapsLock&&
           (ClassOf(focus)!="Edit"||GetAncestor(focus,1)==h&&ClassOf(h)=="Notepad")&&
           (insertion?.Bound==true||inline?.Bound==true)&&DraftCorrection.Document(ctx.App,field,ClassOf(focus))){
            draftLayout=KeyLayout.Of(focus);
            correction=DraftCorrection.Choose(human,value,c=>KeyLayout.Find(c,draftLayout,false));
        }
        BrowserSlip? slip=null;
        if(AllowBrowserSlips&&human?.Behavior!=null&&correction==null&&exactField&&!resuming&&!conditional&&!addressOnly&&
           transfer==null&&wordPair==null&&!rebound&&!adopted&&requestLiteral==null&&ctx.App?.IsBrowser==true&&
           field is {PlainEdit:true,Edit:true,Address:false,Sensitive:false,Link:false,RuntimeId.Length:>0}&&
           focus!=0&&Hidden.Length==0&&!AccessGate.Stuck(ctx.Pid)&&!KeyLayout.CapsLock){
            draftLayout=KeyLayout.Of(focus);
            slip=BrowserSlip.Choose(human,value,c=>KeyLayout.Find(c,draftLayout,false));
        }
        int beforeEntry=Characters;
        long delivery,deliveredAt;
        try{
            while(typed<value.Length){
                char c=value[typed];
                Guard(h);
                if(pointer!=SharedMouse.At)throw new OperatorIntervention("Pointer moved during typing.");
                if(typed==0&&origin!=null&&(!ctx.Valid||KeyFocus(h)!=focus))
                    throw new Handoff(FocusCheckpoint.Changed);
                if(wordPair!=null&&(KeyFocus(h)!=focus||typed==0&&!ctx.Valid))
                    throw new Handoff("Editor changed during replacement. Check for partial text.");
                if(!ctx.Valid){
                    // A burst may cause several asynchronous caption updates.
                    await Task.Delay(30,stop);
                    Guard(h);
                    var updated=Refresh(ctx);
                    if(focus!=KeyFocus(h)||field.RuntimeId.Length==0)
                        throw new Reobserve($"Window changed after {typed} characters. Inspect partial input.");
                    var same=await Target(updated);
                    if(!same.Edit||same.Address!=field.Address||same.RuntimeId!=field.RuntimeId||focus!=KeyFocus(h))
                        throw new Reobserve("Editor identity changed. Check partial input.");
                    if(!SameEditorRegion(field.Area,same.Area,Rectangle.Empty))
                        throw new Reobserve("Editor region changed. Check partial input.");
                    if(!updated.Alive||pointer!=SharedMouse.At)
                        throw new Reobserve("Editor still changing. Check partial input.");
                    ctx=updated;
                }
                var now=KeyFocus(h);
                if((insertion?.Bound==true||inline!=null||wordPair!=null)&&now!=focus)
                    throw new Reobserve("The bound native editor lost focus. Inspect partial text.");
                if((separator||now!=focus)&&InSheet(h,now)&&InSheet(h,focus)){
                    focus=now;separator=false;sinceBoundary=0;rebound=false;
                }else if(separator||now!=focus){
                    // Some controls create an in-place child editor on the first keystroke.
                    // Verify the new child and its screen region before continuing.
                    var next=await FocusedField();
                    if(!next.Edit||next.Sensitive||next.Address!=field.Address||
                        (!separator&&!(ctx.App?.LocalEditor==true&&!rebound&&sinceBoundary is >=1 and <=4&&
                            SameEditorRegion(field.Area,next.Area,Frame.Rect(focus)))))
                        throw new Reobserve($"Typing focus changed after {typed} characters. Inspect partial input.");
                    if(separator)sinceBoundary=0;
                    rebound=!separator;separator=false;
                    field=next;Ready();
                }
                if((typed>0||inline!=null)&&!char.IsLowSurrogate(c))await CheckEntry(typed);
                if(correction!=null&&typed==correction.At){
                    var planned=correction;
                    correction=null;
                    // A title refresh may be harmless, but do not begin an
                    // optional gesture on stale evidence or a new layout.
                    if(!rebound&&ctx.Valid&&KeyLayout.Of(focus)==draftLayout&&!KeyLayout.CapsLock&&
                       Hidden.Length==0&&!AccessGate.Stuck(ctx.Pid)&&DraftCorrection.Document(ctx.App,field,ClassOf(focus))){
                        await CorrectDraft(planned,value,ctx,field,focus,pointer,draftLayout,inline);
                        typed+=planned.Tail.Length;
                        sinceBoundary+=planned.Tail.Length;
                        continue;
                    }
                }
                if(slip!=null&&typed>=slip.At){
                    var mistake=slip;
                    slip=null;
                    if(typed==mistake.At&&!rebound&&!adopted&&ctx.Valid&&KeyLayout.Of(focus)==draftLayout&&!KeyLayout.CapsLock&&Hidden.Length==0){
                        await PlaySlip(mistake,value,field.RuntimeId,draftLayout,()=>{
                            Ready();
                            if(SharedMouse.At!=pointer)throw new OperatorIntervention("Pointer moved during typing.");
                            if(KeyFocus(h)!=focus||!ctx.Alive||KeyLayout.Of(focus)!=draftLayout)
                                throw new Handoff("The field lost focus while a typing slip was corrected. Inspect the text.");
                        });
                        // A long note can hold more than one.
                        slip=BrowserSlip.Choose(human,value,x=>KeyLayout.Find(x,draftLayout,false),mistake.At+1);
                        // Type the right letter before looking for the next place.
                    }
                }
                int gap=0;
                if(c is '\n' or '\t'){
                    separator=true;
                    await Chord(h,[c=='\n'?(ushort)13:(ushort)9]);
                }else if(human!=null&&!char.IsSurrogate(c)){
                    var state=human.Behavior;
                    var layout=KeyLayout.Of(focus);
                    bool caps=KeyLayout.CapsLock;
                    if(returning!=null&&(originalLayout!=layout||originalCaps!=caps||returning.Owner!=ctx||
                       returning.Editor.RuntimeId!=field.RuntimeId||returning.Editor.Area!=field.Area)){
                        if(typed>0){
                            pausedEdit=new(returning.Owner,returning.Editor,returning.Command,returning.Sent+typed,pointer,returning.Insertion);
                            resumeBoundary=null;
                        }
                        throw new Reobserve("Editor or layout changed during recovery. Recheck the partial entry.");
                    }
                    if(returning!=null&&!recovered&&typed>=2){
                        // CheckEntry(typed) confirmed both the text and caret.
                        recovered=true;
                        Metrics.Record("resume-flow",start);
                    }
                    // A page can rebuild its search box on the very first
                    // character. Release that key before waiting for a match.
                    bool firstSearchKey=typed==0&&suggestions&&exactField&&form==null&&!resuming;
                    bool letters=!firstSearchKey&&state!=null&&(range==null||recovered)&&!addressInput&&field.RuntimeId.Length>0&&
                        typed+1<value.Length&&char.IsAsciiLetterLower(c)&&char.IsAsciiLetterLower(value[typed+1]);
                    var stroke=InSheet(h,focus)?null:KeyLayout.Find(c,layout,caps);
                    var nextKey=letters&&stroke!=null?KeyLayout.Find(value[typed+1],layout,caps):null;
                    int hold;
                    if(!addressInput&&!recovered&&!exactField&&
                       human.InsertionTiming(inline,value,typed,stroke,nextKey) is {} timing){
                        gap=timing.Gap;hold=timing.Hold;
                    }else{
                        gap=addressInput?human.AddressCharacterGap(value,typed+1):
                            human.CharacterGap(value,typed+1,recovered,stroke,nextKey,exactField);
                        hold=state==null?human.CharacterHold(gap):human.EntryHold(value,gap,stroke,nextKey,exactField,recovered);
                    }
                    if(stroke!=null&&nextKey!=null&&state!=null&&ctx.Valid&&
                        KeyCoordination.PlanForField(human,value,typed,stroke,nextKey,gap,hold,
                            index=>KeyLayout.Find(value[index],layout,caps),exactField,recovered,inline) is {} sequence&&
                        (correction==null||typed+sequence.Count<=correction.At)&&(slip==null||typed+sequence.Count<=slip.At)){
                        await Roll(sequence,()=>{
                            Ready();
                            if(SharedMouse.At!=pointer)throw new OperatorIntervention("Pointer moved during entry.");
                            if(!ctx.Valid||KeyLayout.Of(focus)!=layout||KeyLayout.CapsLock!=caps)
                                throw new Reobserve("Layout or editor changed. Check partial text.");
                        },offset=>CheckEntry(typed+offset,held:true));
                        sinceBoundary+=sequence.Count;typed+=sequence.Count;
                        var last=sequence[^1];
                        await Task.Delay(ReleaseDelay(last.Gap-last.Hold,last.Gap),stop);
                        continue;
                    }
                    // Spreadsheets give some plain keys a command meaning, so cells keep Unicode text.
                    if(stroke!=null){
                        var sent=await TypeMapped(value,typed,stroke,gap,hold,layout,caps,
                            exactField&&!firstSearchKey&&ctx.Valid&&!recovered,own=>{
                                Guard(h,own:own);
                                if(pointer!=SharedMouse.At)throw new OperatorIntervention("Pointer moved during typing.");
                                if(KeyFocus(h)!=focus||!ctx.Alive||own.Length>0&&!ctx.Valid)
                                    throw new Reobserve($"Typing destination changed after {typed} characters. Inspect partial input.");
                            },offset=>CheckEntry(typed+offset,held:true,shifted:true),
                            ()=>(KeyLayout.Of(focus),KeyLayout.CapsLock),k=>GetAsyncKeyState(k)<0);
                        sinceBoundary+=sent.Count;typed+=sent.Count;
                        int plainGap=sent.Count==1&&stroke is {Held.Length:0,Extended:false}?gap:0;
                        await Task.Delay(ReleaseDelay(sent.Wait,plainGap),stop);
                        continue;
                    }
                    gap-=hold;
                    await TypeUnicode(c,hold);
                }else SendUnit(c);
                Characters++;sinceBoundary++;typed++;
                // Keep individual SendInput events and all focus checks. Avoid rounding
                // every character delay up to one whole Windows scheduler tick.
                if(human!=null){
                    // A surrogate pair is one character. Never pause inside it.
                    if(gap==0&&!char.IsHighSurrogate(c))gap=human.CharacterGap(value,typed);
                    if(gap>0)await Task.Delay(ReleaseDelay(gap),stop);
                }else if(pace==Pace.Robot){
                    // Pump cancellation and native input without a typing timer.
                    if(!char.IsHighSurrogate(c)&&(separator||typed%YieldEvery(pace)==0||typed==value.Length))await Task.Yield();
                }else if(separator||typed%YieldEvery(pace)==0||typed==value.Length)
                    await Task.Delay(separator?90:pace==Pace.Detailed?28:pace==Pace.Quick?3:6,stop);
            }
            delivery=InteractionTiming.Now;
            deliveredAt=Environment.TickCount64;
            await CheckEntry(typed);
        }catch(Reobserve)when(pausedEdit==null&&Characters>beforeEntry&&
            (insertion?.Bound==true||resuming||exactField&&field.PlainEdit&&!addressOnly)){
            // Layout/focus guards can interrupt a roll before typed advances.
            // Record only dispatched units, after the held keys have unwound.
            // This evidence never authorizes a retry or follows a new owner.
            var interrupted=resuming?resumeBoundary:null;
            var original=interrupted?.Command??value;
            int sent=NativeInsertion.Total(original,interrupted?.Sent??0,Characters-beforeEntry);
            pausedEdit=new(ctx,field,original,sent,pointer,insertion);
            resumeBoundary=null;
            throw new Reobserve(EntryRecovery(true,sent,original.Length,original[sent-1]==' '));
        }
        if(RequestedWord!=null){
            if(range==null||typed!=value.Length||typed!=Characters-beforeEntry)
                throw new Handoff("Could not verify the entire word replacement. Inspect the selected field.");
            WordResult=new WordProof(ctx,focus,field.RuntimeId,range,value,RequestedWord);
        }
        burst?.Complete();
        if(inline?.Bound==true){
            PendingInsertion=inline.Finish(ctx,focus);
            Metrics.Record("inline-caret-confirmed",delivery);
        }
        if(nativeEntry&&empty)Metrics.Record("native-entry-confirmed",delivery);
        if(insertion?.Bound==true)Metrics.Record("native-caret-confirmed",delivery);
        if(resuming){
            attempt?.ConfirmSuffix();
            resumeBoundary=null;
            Metrics.Record("resume-exact",start);
        }
        if(exactField&&!resuming&&!conditional&&!rebound&&!addressOnly&&form==null&&
           !AccessGate.Stuck(ctx.Pid)&&typed==value.Length&&typed==Characters-beforeEntry&&
           field is {PlainEdit:true,Address:false,Sensitive:false}&&focus!=0)
            confirmEntry?.Invoke(new(ctx,field,focus,insertion){DeliveredAt=deliveredAt});
        if(Web(ctx)&&empty&&watch&&!resuming&&!conditional&&!addressOnly&&!rebound&&form==null&&
           field is {PlainEdit:true,Address:false,Sensitive:false}&&typed==value.Length&&focus!=0)
            LastBrowserEdit=new(ctx,field.RuntimeId,deliveredArea??field.Area,new(value));
        TypedAddress=field.Address&&Web(ctx);
        typedField=TypedAddress?field:null;
        Metrics.Typed(value.Length,start,field.Address);
    }
}

