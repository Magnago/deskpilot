using DeskPilot;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text.Json;
using static Checks;

// No foreground operations. Only the test device can receive these events.
// The private editor reads the real RichEdit text and caret after each digit.
internal static class FormTimingTrial
{
    [UnsafeAccessor(UnsafeAccessorKind.Method,Name="Send")]
    static extern void Dispatch(Desktop motor,Desktop.Input[] events);
    [UnsafeAccessor(UnsafeAccessorKind.Method,Name="SendUnit")]
    static extern void Unit(Desktop motor,char c);
    [UnsafeAccessor(UnsafeAccessorKind.Method,Name="Type")]
    static extern Task Digit(Desktop motor,KeyStroke key,int hold,Action<ushort[]> ready);

    sealed class Sink(TypingDevice.ITextSink editor):IInteractionDevice
    {
        internal int presses,buttons;
        internal bool down,mouse;
        public DeviceSample Sense()=>new(Cursor.Position,true);
        public void MoveTo(Point target,CancellationToken stop)=>throw new Exception("No movement allowed.");
        public int Dispatch(ReadOnlySpan<Desktop.Input> events,CancellationToken stop){
            foreach(var e in events){
                stop.ThrowIfCancellationRequested();
                if(e.Kind==0){
                    if(down||e.MouseFlags!=(mouse?4u:2u))throw new Exception("Unexpected button state.");
                    mouse=!mouse;
                    if(mouse)buttons++;
                }else{
                    if(e.Kind!=1||mouse||buttons!=1||down!=((e.KeyFlags&2)!=0))throw new Exception("Unexpected key state.");
                    down=!down;
                    if(down){
                        presses++;
                        editor.Deliver((e.KeyFlags&4)!=0?e.Character:e.Key,Stopwatch.GetTimestamp());
                    }
                }
            }
            return events.Length;
        }
        public void ReleaseOwned(){down=mouse=false;}
    }

    static Desktop.FormEntry Bound(string literal,int elapsed=220){
        var form=FormReviewChecks.Bound(new WindowContext(1,1,1,1,null),literal);
        form.ApproachMs=elapsed;
        return form;
    }

    internal static void Rules(){
        var s=new SessionBehavior(52);
        s.Begin("Calculate the value",false);
        var h=s.Hands;
        var form=Bound("740");
        Check(InputPacing.FormPreparation(h,form,"740",1000,308)==220&&
            InputPacing.FormPreparation(h,form,"740",1000,75)==75&&
            InputPacing.FormPreparation(h,form,"740",null,75)==0&&
            InputPacing.FormPreparation(h,null,"740",1000,308)==0&&
            InputPacing.FormPreparation(null,form,"740",1000,308)==0,
            "only a known form can overlap unused entry preparation");
        Check(InputPacing.ReleaseAfterEntry(h,158,true,true,form,"740")==0&&
            InputPacing.ReleaseAfterEntry(h,158,true,false,form,"740")==158&&
            InputPacing.ReleaseAfterEntry(h,158,false,true,form,"740")==158&&
            InputPacing.ReleaseAfterEntry(h,158,true,true,null,"740")==158,
            "exact last digit hands off to verification without shortening any interior contact");
        Check(!InputPacing.RoutineForm(h,form,"741")&&!InputPacing.RoutineForm(h,Bound("740",0),"740")&&
            new[]{"", "a b","123,45","A\tB","á","a\n","12345678901234567"}.All(x=>!InputPacing.RoutineForm(h,Bound(x),x)),
            "a mismatch, missing landing, complex value or long answer retains prior timing");
        s.Trouble(RecoveryCause.Control);
        Check(!InputPacing.RoutineForm(h,form,"740"),"a failed control cannot accelerate a form");
        foreach(var goal in new[]{"Calculate exactly","Replace this","Compose a reply","Read this carefully"}){
            s.Begin(goal,false);
            Check(!InputPacing.RoutineForm(h,form,"740"),"no form timing credit for "+goal);
        }
    }

    internal static async Task<int> Run(TypingDevice.ITextSink editor){
        // Keep initialization of the editor and UIA outside both timing arms.
        editor.Start(0,"0");
        editor.Deliver('0',Stopwatch.GetTimestamp());
        await editor.Confirm();
        editor.Finish();
        using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(75));
        int index=0;
        for(int round=1;round<=2;round++)
        foreach(var (seed,goal,literal,lead) in new[]{
            (531,"Compare the inventory","740",245),(183,"Calculate the total cost","62",190),
            (671,"Find a room","308",112),(991,"Calculate a difference","8065",275),
            (809,"Compare exactly","49",220),(321,"Calculate the sum","7",135)}){
            // Alternate the control and candidate to distribute warm-up effects.
            bool controlFirst=(index++ + round)%2==0;
            foreach(var arm in controlFirst?new[]{"prior","new","robot"}:new[]{"new","prior","robot"}){
                bool robot=arm=="robot";
                var pace=robot?Pace.Robot:Pace.Humanized;
                var state=new SessionBehavior(seed);
                state.Begin(goal,false);
                var hand=robot?null:state.Hands;
                var form=Bound(literal,lead);
                var timingForm=arm=="prior"?null:form;
                var rig=new Sink(editor);
                var motor=new Desktop(stop.Token,pace,hand,rig);
                var click=new VisualAction("click",X:12,Y:8);
                var type=new VisualAction("type",literal);
                editor.Start(seed,literal);
                using var scope=motor.MeasureForm(true);
                void Click()=>Dispatch(motor,[new(){MouseFlags=2},new(){MouseFlags=4}]);
                // Start at release. Approach time is a controlled input. Do not
                // claim a measurement of a native click, target check or travel.
                hand?.BeforeClick();hand?.ButtonHold();
                Click();
                long start=InteractionTiming.Now,release=Environment.TickCount64;
                await InputPacing.Transition(pace,hand,click,type,release,null,stop.Token);
                int desired=hand?.TypeStart()??0;
                int remaining=InputPacing.EntryRemaining(desired,release,Environment.TickCount64);
                int credit=InputPacing.FormPreparation(hand,timingForm,literal,release,remaining);
                if(remaining>credit)await Task.Delay(remaining-credit,stop.Token);
                int tail=0;
                using(var precision=motor.TypingTimer(literal.Length)){
                    for(int i=0;i<literal.Length;i++){
                        char c=literal[i];
                        if(hand!=null){
                            var key=new KeyStroke(c,(ushort)(c=='0'?11:2+c-'1'),false,[]);
                            int gap=hand.CharacterGap(literal,i+1,false,key,null,true);
                            int hold=Math.Min(gap-12,hand.KeyHold());
                            await Digit(motor,key,hold,_=>{});
                            int wait=InputPacing.ReleaseAfterEntry(hand,gap-hold,i+1==literal.Length,true,timingForm,literal);
                            if(i+1==literal.Length)tail=wait;
                            if(wait>0)await Task.Delay(wait,stop.Token);
                        }else{
                            Unit(motor,c);
                            if((i+1)%Desktop.YieldEvery(pace)==0||i+1==literal.Length)await Task.Yield();
                        }
                        await editor.Confirm();
                    }
                }
                await InputPacing.Transition(pace,hand,type,click,Environment.TickCount64,null,stop.Token);
                Click();
                double elapsed=Stopwatch.GetElapsedTime(start).TotalMilliseconds;
                editor.Finish();
                string timing=motor.Metrics.Report();
                if(rig.down||rig.mouse||rig.buttons!=2||rig.presses!=literal.Length||
                    !new[]{"form-to-first","form-active","form-to-button"}.All(timing.Contains))
                    throw new Exception("Unexpected delivery or incomplete timing trace.");
                Console.WriteLine(JsonSerializer.Serialize(new{seed,round,arm,lead,desired,credit,tail,elapsed,timing,
                    keys=rig.presses,buttons=rig.buttons,released=true}));
            }
        }
        return 0;
    }
}
