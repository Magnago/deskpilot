using DeskPilot;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Input=DeskPilot.Desktop.Input;

internal static class WriteTrial
{
    static readonly WindowContext A=new(41,4,2,8,null),B=A with{Window=42};
    static readonly Desktop.Field Editor=new(true,false,false,false,27,new(2,3,170,36),"practice.field",false,"do not store",PlainEdit:true);
    const string Text="blue lamp";
    const string Request="Type 'blue lamp' in the focused field";
    static Frame Page(){
        using var bmp=new Bitmap(300,180);
        using var draw=Graphics.FromImage(bmp);
        draw.Clear(Color.White);
        draw.FillRectangle(Brushes.Teal,10,8,55,36);
        return Frame.Encode(bmp,A.Window,1,new(0,0,300,180));
    }
    sealed class Sink:IInteractionDevice{
        internal bool fail;
        public DeviceSample Sense()=>new(Cursor.Position,true);
        public void MoveTo(Point p,CancellationToken ct)=>throw new Exception("Unexpected movement");
        public int Dispatch(ReadOnlySpan<Input> inputs,CancellationToken ct)=>fail?0:inputs.Length;
        public void ReleaseOwned(){}
    }
    [UnsafeAccessor(UnsafeAccessorKind.Method,Name="Send")]
    static extern void Send(Desktop d,Input[] events);
    static Input Key(int key,uint flags=0)=>new(){Kind=1,Key=(ushort)key,KeyFlags=flags};
    static void Press(Desktop motor,ushort key)=>Send(motor,[Key(key),Key(key,2)]);
    static JsonElement State(SessionBehavior s)=>JsonSerializer.SerializeToElement(s.Hint());
    static bool Has(SessionBehavior s,string name)=>State(s).GetProperty(name).ValueKind!=JsonValueKind.Null;
    static bool Pending(SessionBehavior s)=>Has(s,"returnVisit")&&State(s).GetProperty("returnVisit").TryGetProperty("unconfirmed",out var count)&&count.GetInt32()==1;
    static readonly VisualAction Tap=new("click",X:16,Y:11);
    static void Prior(SessionBehavior s,Frame a){
        s.Begin("Inspect",false);s.Observe(A,a);s.Acted(Tap,a.ImageSize);s.Observe(A,a);s.Reviewed();
        s.Begin(Request,false);s.Observe(A,a);
        if(!Has(s,"priorReview"))throw new Exception("Missing initial receipt");
    }
    // The earlier controller had no tracker. In both versions the same
    // dispatch happens before cancellation and no Acted callback follows.
    static readonly bool supported=typeof(Desktop).GetMethod("TrackWrite",BindingFlags.Instance|BindingFlags.NonPublic)!=null;
    [MethodImpl(MethodImplOptions.NoInlining)]
    static IDisposable Begin(Desktop d,SessionBehavior s,VisualAction action){
        d.RestrictLiteral(Request);
        var attempt=d.TrackWrite(A,action,l=>s.InterruptedWrite(l.Owner))!;
        if(action.Op=="type")attempt.Arm(Editor,true,Text,0,null);
        return attempt;
    }
    static void Interrupt(SessionBehavior s,string kind){
        using var cancel=new CancellationTokenSource();
        var d=new Desktop(cancel.Token,Pace.Humanized,s.Hands,new Sink());
        var action=kind=="type"?new VisualAction("type",Text):new VisualAction("paste");
        try{
            using var attempt=supported?Begin(d,s,action):null;
            if(kind=="type")Press(d,66);
            else Send(d,[Key(17),Key(86),Key(86,2),Key(17,2)]);
            cancel.Cancel();
            cancel.Token.ThrowIfCancellationRequested();
        }catch(OperationCanceledException)when(cancel.IsCancellationRequested){}
        finally{d.ReleaseDevice();}
    }
    internal static int Returns(){
        var a=Page();var b=a with{Handle=B.Window};
        long time=0;
        var s=new SessionBehavior(4030,()=>time);
        for(int cycle=0;cycle<24;cycle++){
            var kind=cycle%2==0?"type":"paste";
            Prior(s,a);
            Interrupt(s,kind);
            s.Begin(Request,true);s.Observe(A,a);
            bool immediately=Pending(s)&&!s.AllowApproach&&s.ReturnStatus==ReturnCue.UncheckedResult;
            time+=30000;s.Begin("Read other form",false);s.Observe(B,b);
            s.Acted(Tap,b.ImageSize);s.Observe(B,b);s.Reviewed();
            time+=30000;s.Begin("Read",false);s.Observe(A,a);s.Observe(A,a);
            bool stale=Has(s,"priorReview"),pending=Pending(s),approach=s.AllowApproach;
            bool leak=State(s).ToString().Contains(Text)||State(s).ToString().Contains(Editor.RuntimeId);
            time+=30000;s.Begin("Read",false);s.Observe(B,b);
            bool independent=Has(s,"priorReview")&&!Has(s,"returnVisit");
            time+=30000;s.Begin("Read",false);s.Observe(A,a);
            bool expired=!Has(s,"returnVisit")&&!Has(s,"priorReview");
            Console.WriteLine(JsonSerializer.Serialize(new{cycle,kind,time,supported,immediately,stale,pending,approach,leak,independent,expired}));
            if(leak||!independent||!expired||supported&&(!immediately||stale||!pending||approach))return 1;
        }
        return 0;
    }
    // Same test executable for preview 48 and the candidate. No system keys
    // or clipboard operations. The device acknowledges, fails or cancels.
    internal static int Shortcuts(){
        var page=Page();
        int errors=0;
        foreach(var pace in new[]{Pace.Humanized,Pace.Robot})
        foreach(string key in new[]{"ctrl+X","ctrl+v","CTRL+Z","ctrl+y","delete","backspace","ctrl+c","ctrl+a","left","shift+right","ctrl+f","home"})
        foreach(string phase in new[]{"before","modifier","up","unrelated","unicode","ack","lost","success"}){
            bool edit=key.ToLowerInvariant() is "ctrl+x" or "ctrl+v" or "ctrl+z" or "ctrl+y" or "delete" or "backspace";
            var s=new SessionBehavior(97);
            Prior(s,page);
            var sink=new Sink();
            var motor=new Desktop(default,pace,pace==Pace.Robot?null:s.Hands,sink);
            var action=new VisualAction("key",key);
            Desktop.WriteLimit? limit=null;
            ushort vk=Chords.All[key][^1];
            bool tracked;
            try{
                using var write=motor.TrackWrite(A,action,l=>{limit=l;s.InterruptedWrite(l.Owner);});
                tracked=write!=null;
                if(phase=="modifier")Press(motor,17);
                if(phase=="up")Send(motor,[Key(vk,2)]);
                if(phase=="unrelated")Press(motor,65);
                if(phase=="unicode")Send(motor,[Key(vk,4)]);
                if(phase=="lost"){
                    sink.fail=true;
                    try{Press(motor,vk);throw new Exception("Expected feedback failure.");}catch(Handoff){}
                }
                if(phase is "ack" or "success"){
                    if(Chords.All[key].Length==2)Send(motor,[Key(17),Key(vk),Key(vk,2),Key(17,2)]);
                    else Send(motor,[Key(vk,vk==46?1u:0u),Key(vk,vk==46?3u:2u)]);
                    if(phase=="success"){write?.Complete();s.Acted(action,page.ImageSize);}
                }
            }finally{motor.ReleaseDevice();}
            s.Begin("Check the other register",false);s.Observe(B,page with{Handle=B.Window});
            s.Begin("Read the original",false);s.Observe(A,page);s.Observe(A,page);
            bool partial=Pending(s);
            int count=Has(s,"returnVisit")?State(s).GetProperty("returnVisit").GetProperty("edits").GetInt32():0;
            bool expected=edit&&phase is "ack" or "lost";
            bool successful=edit&&phase=="success";
            bool unsafeResume=limit!=null&&(limit.Applies(A,null)||limit.Allows(A,null,[action])||
                limit.Editor!=null||limit.Command!=null||limit.Insertion!=null);
            bool stale=Has(s,"priorReview");
            bool ok=partial==expected&&(limit!=null)==expected&&!unsafeResume&&count==(successful?1:0)&&
                (!(expected||successful)||!stale&&!s.AllowApproach);
            if(!ok)errors++;
            Console.WriteLine(JsonSerializer.Serialize(new{pace=pace.ToString(),key,phase,tracked,partial,count,
                stale,approach=s.AllowApproach,unsafeResume,ok}));
        }
        return errors==0?0:1;
    }

    internal static void Rules(){
        void Check(bool ok,string why)=>Checks.Check(ok,"write / "+why);
        var page=Page();
        foreach(var mode in new[]{Pace.Humanized,Pace.Robot}){
            var sink=new Sink();
            var motor=new Desktop(default,mode,null,sink);
            string? required=motor.RestrictLiteral(Request);
            Check(required==Text,"recognized literal "+mode);
            Desktop.WriteLimit? limit=null;
            var action=new VisualAction("type",Text);
            using(var a=motor.TrackWrite(A,action,l=>limit=l)!){
                Press(motor,37);
                a.Arm(Editor,true,Text,0,null);
                Press(motor,16);
            }
            Check(limit==null,"preflight and modifier are not text "+mode);
            using(var a=motor.TrackWrite(A,action,l=>limit=l)!){
                a.Arm(Editor,true,Text,0,null);
                foreach(char c in "blue")Press(motor,char.ToUpperInvariant(c));
            }
            var bound=limit!;
            Check(bound.Editor is {Text:null}&&bound.Sent==4&&bound.Applies(A,required)&&
                !bound.Applies(B,required)&&!bound.Applies(A with{TitleStamp=44},required)&&!bound.Applies(A,"blue door"),
                "bind exact owner and omit editor value "+mode);
            Check(bound.Allows(A,Text,[new("type"," lamp")])&&
                !bound.Allows(A,Text,[new("type","lamp")])&&!bound.Allows(A,Text,[action])&&
                !bound.Allows(A,Text,[new("type"," lamp"),new("key","enter")])&&
                !bound.Allows(A,Text,[new("key","ctrl+v")])&&!bound.Allows(B,Text,[new("type"," lamp")]),
                "only exact suffix including space "+mode);
            using(var a=motor.TrackWrite(A,action,l=>limit=l)!){
                a.Arm(Editor,true,Text,4,null);
                Send(motor,[new(){Kind=1,Character=32,KeyFlags=4},new(){Kind=1,Character=32,KeyFlags=6}]);
                Press(motor,76);
            }
            Check(limit!.Sent==6&&limit.Allows(A,Text,[new("type","amp")]),"second interruption advances the prefix "+mode);
            using(var a=motor.TrackWrite(A,action,l=>throw new Exception("Completed entry marked interrupted"))!){
                a.Arm(Editor,true,Text,6,null);
                foreach(char c in "amp")Press(motor,char.ToUpperInvariant(c));
                a.ConfirmSuffix();
                var done=a.Complete();
                Check(done?.Sent==Text.Length&&!done.Allows(A,Text,[action])&&a.Recovered,"no replay after completion "+mode);
            }
            foreach(var paste in new VisualAction[]{new("paste"),new("key","ctrl+v")}){
                limit=null;
                using(motor.TrackWrite(A,paste,l=>limit=l)){Press(motor,17);}
                Check(limit==null,"no paste on Ctrl alone "+mode);
                using(motor.TrackWrite(A,paste,l=>limit=l))Send(motor,[Key(17),Key(86),Key(86,2),Key(17,2)]);
                Check(limit!=null&&!limit.Applies(A,Text),"unverified paste cannot resume by replay "+mode);
            }
            foreach(var f in new[]{Editor with{Sensitive=true},Editor with{Address=true},Editor with{RuntimeId=""},Editor with{PlainEdit=false}}){
                limit=null;
                using(var a=motor.TrackWrite(A,action,l=>limit=l)!){a.Arm(f,true,Text,0,null);Press(motor,66);}
                Check(limit!=null&&limit.Editor==null&&limit.Command==null,"unsupported editor remains unbound "+mode);
            }
            sink.fail=true;
            limit=null;
            try{
                using var attempt=motor.TrackWrite(A,action,l=>limit=l)!;
                attempt.Arm(Editor,true,Text,0,null);Press(motor,66);
            }catch(Handoff){}
            Check(limit!=null&&limit.Sent==0&&limit.Editor==null,"uncertain delivery cannot authorize a suffix "+mode);
        }
        long now=1;
        var state=new SessionBehavior(31,()=>now);
        Prior(state,page);
        state.InterruptedWrite(B);
        Check(Has(state,"priorReview")&&!Pending(state),"foreign attempt cannot invalidate owner");
        Interrupt(state,"type");state.Observe(A,page);
        state.Acted(new("scroll",Amount:-2),page.ImageSize);state.Observe(A,page);state.Reviewed();
        Check(Pending(state)&&!Has(state,"priorReview")&&!state.AllowApproach,"scroll review cannot confirm incomplete text");
        state.ResolvedWrite(A);state.Acted(new("type","lamp"),page.ImageSize);state.Observe(A,page);state.Reviewed();
        state.Begin("Check",false);state.Observe(A,page);
        Check(!Pending(state)&&Has(state,"priorReview")&&State(state).GetProperty("priorReview").GetProperty("edits").GetInt32()==1,
            "verified recovery counted once");
        Interrupt(state,"paste");state.Observe(A with{Pid=999},page);state.Observe(A,page);
        Check(!Pending(state)&&!Has(state,"priorReview"),"reused handle cannot recover an uncertain write");
        Prior(state,page);Interrupt(state,"type");now+=600001;state.Begin("Check",false);state.Observe(A,page);
        Check(!Pending(state)&&!Has(state,"priorReview"),"long idle removes pending work");
    }
}
