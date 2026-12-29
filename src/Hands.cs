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
        var pointer=Cursor.Position;
        return Settle(target,()=>{
            if(Cursor.Position!=pointer)throw new InteractionChangedException("Pointer moved during recovery.");
            if(!InFront(target.Window))return default;
            Guard(target.Window);
            return (IdentifyContext(target.Window),Frame.Rect(target.Window));
        },()=>Task.Delay(115,stop),stop);
    }
    internal async Task Activate(WindowContext ctx){
        stop.ThrowIfCancellationRequested();
        if(!ctx.Valid||!InFront(ctx.Window)&&!Raise(ctx.Window))
            throw new InteractionChangedException("The selected window is unavailable.");
        await Task.Delay(125,stop);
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
    internal async Task<Frame> Look(WindowContext ctx,Rectangle? area=null,bool check=true,bool allowLive=true){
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
                if(HybridViews&&allowLive&&area==null&&Hidden.Length==0&&Web(ctx)){
                    var bounds=Frame.Rect(ctx.Window);
                    if(Screen.AllScreens.Any(s=>s.Bounds.IntersectsWith(bounds))&&
                       VideoFeed.FreshFrame(ctx,bounds,stop) is {} fresh&&!InputPacing.EmptyViewport(fresh))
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
    record Field(bool Edit,bool Address,bool Multiline,bool Sensitive,int Identity,System.Windows.Rect Area,string RuntimeId,bool Link,string? Text=null);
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
    static Field CheckElement(nint h,Point? point){
        var el=point is {} pt?AutomationElement.FromPoint(new System.Windows.Point(pt.X,pt.Y)):AutomationElement.FocusedElement;
        if(el==null)throw new Reobserve("No focused control.");
        var info=el.Current;
        string label=info.Name??"";
        bool edit=info.ControlType==ControlType.Edit;
        bool address=edit&&InputRules.Has(label,@"address|endere[çc]o|URL|location bar");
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
        return new(edit||canvas,address,canvas,unsafeField,HashCode.Combine(info.ControlType.Id,label,info.AutomationId,info.BoundingRectangle),info.BoundingRectangle,string.Join(".",el.GetRuntimeId()??[]),link,text);
    }
    async Task<Field> Target(WindowContext ctx,Point? point=null){
        try{
            Field field;
            if(AccessGate.Stuck(ctx.Pid))field=Unread(ctx.Window,point);
            else{
                var reading=Task.Run(()=>CheckElement(ctx.Window,point),stop);
                try{field=await reading.WaitAsync(TimeSpan.FromSeconds(2),stop);}
                catch(TimeoutException)when(AccessGate.Abandon(ctx.Pid,Web(ctx),reading)){Blind();field=Unread(ctx.Window,point);}
            }
            Guard(ctx.Window);Refresh(ctx);
            if(field.Sensitive)throw new Reobserve("That field takes a password or card detail. Leave it for the user, finish everything else and say what remains.");
            return field;
        }catch(Exception e)when(e is ElementNotAvailableException or COMException or TimeoutException){
            throw new Reobserve("Control changed or not ready.");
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
    internal async Task<Point> Approach(WindowContext ctx,Frame reference,VisualAction a,CancellationToken cancel){
        var p=Locate(reference,a.X!.Value,a.Y!.Value);
        Guard(ctx.Window);
        if(!ctx.Alive||!reference.SameWindow()||!Hits(ctx.Window,p))
            throw new Reobserve("Target changed before approach.");
        await Move(ctx.Window,p,wheel:a.Op=="scroll",cancel:cancel);
        return p;
    }
    internal async Task Pointer(WindowContext ctx,Frame reference,VisualAction a,bool liveWheel=false){
        FollowedLink=false;
        var h=ctx.Window;
        var p=Locate(reference,a.X!.Value,a.Y!.Value);
        if(!Screen.AllScreens.Any(s=>s.Bounds.Contains(p)))throw new Reobserve("Point outside the screen.");
        Guard(h);
        if(!Hits(h,p))throw new Reobserve("Control is occluded.");
        var hit=a.Op is not ("scroll" or "move")?Target(ctx,p):null;
        var verify=liveWheel&&a.Op=="scroll"?VerifyLive(ctx,reference,a):Look(ctx,check:false);
        await Task.WhenAll(Move(h,p,wheel:a.Op=="scroll"),verify,hit is null?Task.CompletedTask:hit);
        var actual=await verify;
        if(!Stable(reference,actual,a))throw new Reobserve("Target moved. Remaining commands discarded.");
        if(a.Op=="move")return;
        if(hit!=null&&!SameControl(await hit,await Target(ctx,p)))throw new Reobserve("Control changed during approach.");
        FollowedLink=hit!=null&&(await hit).Link;
        Check(ctx,p);
        switch(a.Op){
            case "scroll":
                if(human!=null){
                    await Task.Delay(human.BeforeScroll(),stop);
                    int amount=a.Amount!.Value;
                    for(int tick=0;tick<Math.Abs(amount);tick++){
                        Check(ctx,p);
                        Send(new Input{MouseFlags=0x800,Wheel=Math.Sign(amount)*120});
                        if(tick+1<Math.Abs(amount))await Task.Delay(human.WheelGap(),stop);
                    }
                }else Send(new Input{MouseFlags=0x800,Wheel=a.Amount!.Value*120});
                break;
            case "drag":
                var end=Locate(reference,a.X2!.Value,a.Y2!.Value);
                if(!Hits(h,end))throw new Reobserve("Drag end outside window.");
                await Target(ctx,end);
                if(human!=null){await Task.Delay(human.BeforeClick(),stop);Check(ctx,p);}
                Guard(h);CheckPointer(p);
                Send(new Input{MouseFlags=2});
                try{
                    // Grip before moving and settle before letting go.
                    if(human!=null)await Task.Delay(human.Grip(),stop);
                    await Move(h,end,true);
                    if(human!=null){await Task.Delay(human.Grip(),stop);Guard(h,true);CheckPointer(end);}
                }finally{Send(new Input{MouseFlags=4});}
                break;
            case "rightClick":
                await Press(ctx,p,8,16);
                Metrics.Clicked();break;
            default:
                bool twice=a.Op=="doubleClick";
                await Click(ctx,p,twice);
                if(twice){
                    await Task.Delay(human?.DoubleClickGap()??62,stop);Guard(h);CheckPointer(p);
                    if(!ctx.Alive||!Hits(h,p))throw new Reobserve("Second click cancelled.");
                    await Click(ctx,p,twice,second:true);
                }
                break;
        }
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
    internal static int YieldEvery(Pace speed)=>speed switch{Pace.Detailed=>1,Pace.Humanized=>1,Pace.Quick=>8,_=>4};
    internal async Task<bool> AddressReady(WindowContext ctx,string expected){
        // Suggestions and accessibility values can lag the final SendInput event.
        // Poll only the same focused field. Never resend text or accept a partial match.
        var pointer=Cursor.Position;
        var focus=KeyFocus(ctx.Window);
        var start=InteractionTiming.Now;
        for(int i=0;i<3;i++){
            if(i>0)await Task.Delay(i*55,stop);
            Guard(ctx.Window);
            if(Cursor.Position!=pointer||!ctx.Alive||focus!=KeyFocus(ctx.Window))return false;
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
    internal bool TypedAddress{get;private set;}
    Field? confirmedAddress,typedField;
    internal async Task Keyboard(WindowContext ctx,VisualAction a,Bitmap? capture,bool addressOnly=false){
        TypedAddress=false;typedField=null;
        var expectedAddress=confirmedAddress;
        confirmedAddress=null;
        var h=ctx.Window;
        Guard(h);
        var key=a.Value?.ToLowerInvariant();
        // An open menu holds the keyboard. It has no editable field to verify.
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
        var field=navigate?null:await FocusedField();
        void Ready(){
            Guard(h);
            if(KeyFocus(h)!=focus||!ctx.Alive)throw new Reobserve("Focus changed. Check for partial input.");
        }
        Ready();
        if(addressOnly&&field is not {Edit:true,Address:true})
            throw new Reobserve("Address bar unavailable. Inspect the window.");
        if(expectedAddress!=null&&(a.Op!="key"||key!="enter"||field?.RuntimeId!=expectedAddress.RuntimeId||field.Text!=expectedAddress.Text))
            throw new Reobserve("Address focus changed. Inspect the active field.");
        if(a.Op=="key"){
            await Chord(h,Chords.All[key!]);return;
        }
        if(a.Op=="paste"){
            if(ctx.App?.LocalEditor!=true||capture==null||field is not {Edit:true})throw new Handoff("Paste requires a verified local editable destination.");
            Clipboard.SetImage(capture);var sequence=GetClipboardSequenceNumber();
            await Task.Delay(65,stop);Ready();
            if(sequence==0||sequence!=GetClipboardSequenceNumber()||!Clipboard.ContainsImage())throw new Handoff("Clipboard changed.");
            await Chord(h,[17,86]);return;
        }
        if(field is not {Edit:true})throw new Reobserve("Focus an editable area before typing.");
        var value=a.Value!;
        if(human!=null){await Task.Delay(human.TypeStart(),stop);Ready();}
        bool addressInput=field.Address&&Web(ctx);
        if((Web(ctx)||field.Address||!field.Multiline)&&value.IndexOfAny(['\n','\t'])>=0)
            throw new Reobserve("This field requires plain single-line input.");
        var start=InteractionTiming.Now;
        bool separator=false;
        var pointer=Cursor.Position;
        int sinceBoundary=0;
        bool rebound=false;
        int typed=0;
        foreach(var c in value){
            Guard(h);
            if(pointer!=Cursor.Position)throw new InteractionChangedException("Pointer moved during typing.");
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
                if(!updated.Alive||pointer!=Cursor.Position)
                    throw new Reobserve("Editor still changing. Check partial input.");
                ctx=updated;
            }
            var now=KeyFocus(h);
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
            int gap=0;
            if(c is '\n' or '\t'){
                separator=true;
                await Chord(h,[c=='\n'?(ushort)13:(ushort)9]);
            }else if(human!=null&&!char.IsSurrogate(c)){
                gap=addressInput?human.AddressCharacterGap(value,typed+1):human.CharacterGap(value,typed+1);
                int hold=human.CharacterHold(gap);
                gap-=hold;
                Send(new Input{Kind=1,Character=c,KeyFlags=4});
                try{await Task.Delay(hold,stop);}
                finally{Send(new Input{Kind=1,Character=c,KeyFlags=6});}
            }else Send(new Input{Kind=1,Character=c,KeyFlags=4},new Input{Kind=1,Character=c,KeyFlags=6});
            Characters++;sinceBoundary++;typed++;
            // Keep individual SendInput events and all focus checks. Avoid rounding
            // every character delay up to one whole Windows scheduler tick.
            if(human!=null){
                // A surrogate pair is one character. Never pause inside it.
                if(gap==0&&!char.IsHighSurrogate(c))gap=human.CharacterGap(value,typed);
                if(gap>0)await Task.Delay(gap,stop);
            }else if(separator||typed%YieldEvery(pace)==0||typed==value.Length)
                await Task.Delay(separator?90:pace==Pace.Detailed?28:pace==Pace.Quick?3:6,stop);
        }
        TypedAddress=field.Address&&Web(ctx);
        typedField=TypedAddress?field:null;
        Metrics.Typed(value.Length,start,field.Address);
    }
}

