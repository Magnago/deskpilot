using DeskPilot;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text.Json;

// Only a recording device is constructed here. Test the actual press/release
// timers without making the private motor functions public or using SendInput.
// By default there is no UI. The optional test sink owns its hidden editor.
// Neither path sends desktop input, captures the screen or calls the planner.
internal static class TypingDevice
{
    [UnsafeAccessor(UnsafeAccessorKind.Method,Name="Type")]
    static extern Task Single(Desktop controller,KeyStroke key,int hold,Action<ushort[]> ready);
#if PREVIEW15
    [UnsafeAccessor(UnsafeAccessorKind.Method,Name="Pair")]
    static extern Task Pair(Desktop controller,KeyStroke a,KeyStroke b,int interval,int hold,int overlap,Action ready,Func<Task> confirm);

#else
    [UnsafeAccessor(UnsafeAccessorKind.Method,Name="Roll")]
    static extern Task Roll(Desktop controller,List<KeyCoordination.Contact> sequence,Action ready,Func<int,Task> confirm);
#endif
    sealed class Recorder:IInteractionDevice
    {
        internal readonly HashSet<ushort> held=[];
        internal readonly List<(ushort code,long tick)> pressed=[];
        internal int released,peak,overlaps;
        internal readonly List<ushort> up=[];
        internal readonly List<double> overlapMs=[];
        internal int consecutive,longest;
        internal int rejectPress,failRelease;
        internal int aborted;
        internal bool ready=true;
        internal Action<int>? onDown;
        public DeviceSample Sense()=>new(Cursor.Position,ready);
        public void MoveTo(Point target,CancellationToken stop)=>throw new InvalidOperationException("No movement permitted.");
        public int Dispatch(ReadOnlySpan<Desktop.Input> inputs,CancellationToken stop){
            foreach(var e in inputs){
                stop.ThrowIfCancellationRequested();
                if(e.Kind!=1)throw new InvalidOperationException("Unexpected event.");
                if((e.KeyFlags&2)==0){
                    if(!held.Add(e.Key))throw new InvalidOperationException("Duplicate press.");
                    pressed.Add((e.Key,Stopwatch.GetTimestamp()));
                    peak=Math.Max(peak,held.Count);
                    if(held.Count==2){
                        overlaps++;
                        consecutive++;
                    }else consecutive=1;
                    longest=Math.Max(longest,consecutive);
                    onDown?.Invoke(pressed.Count);
                    if(rejectPress==pressed.Count)return 0;
                }else{
                    if(failRelease==released+1)return 0;
                    if(!held.Remove(e.Key))throw new InvalidOperationException("Unpaired release.");
                    if(held.Count==1){
                        if(e.Key!=pressed[^2].code)throw new Exception("Wrong release order.");
                        overlapMs.Add(Math.Round(Stopwatch.GetElapsedTime(pressed[^1].tick).TotalMilliseconds,2));
                    }
                    up.Add(e.Key);
                    released++;
                }
            }
            return inputs.Length;
        }
        public void ReleaseOwned(){aborted++;held.Clear();}
    }

    static async Task Fault(string failure){
        using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(3));
        var rig=new Recorder();
        var motor=new Desktop(stop.Token,Pace.Humanized,new HumanInput(91),rig);
        if(failure=="cancel")rig.onDown=n=>{if(n==2)stop.Cancel();};
        Task CheckSecond(){
            if(failure=="feedback")rig.ready=false;
            if(failure=="focus")throw new Reobserve("Simulated focus loss.");
            return Task.CompletedTask;
        }
        bool stopped=false;
        try{
#if PREVIEW15
            await Pair(motor,TypingDistribution.Letter('a')!,TypingDistribution.Letter('l')!,60,80,22,()=>{},CheckSecond);
#else
            await Roll(motor,[new(TypingDistribution.Letter('a')!,60,45,0),new(TypingDistribution.Letter('l')!,92,80,22)],()=>{},_=>CheckSecond());
#endif
        }catch(Exception ex)when(ex is Handoff or Reobserve or OperationCanceledException){stopped=true;}
        if(!stopped||rig.held.Count!=0||rig.pressed.Count!=(failure=="cancel"?2:1))
            throw new InvalidOperationException("Did not unwind simulated "+failure);
        Console.WriteLine($"PASS  {failure} / {rig.pressed.Count} down, none held");
    }

#if !PREVIEW15
    internal static async Task RollChecks(bool timed=false){
        // Exercise the same motor code as production. Keep the failure grid
        // quick by compressing the timer values on this fake device only.
        const string text="alalal";
        var expected=text.ToUpperInvariant().Select(c=>(ushort)c).ToArray();
        var sequence=text.Select((c,i)=>new KeyCoordination.Contact(TypingDistribution.Letter(c)!,timed?78:4,timed?52:3,i==0?0:timed?15:1)).ToList();
        foreach(var fault in new[]{"none","focus","layout","feedback","prefix","pending","cancel","dispatch","release"}){
            foreach(int boundary in Enumerable.Range(2,fault=="none"?1:5)){
                using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(3));
                var rig=new Recorder();
                if(fault=="dispatch")rig.rejectPress=boundary;
                if(fault=="release")rig.failRelease=boundary-1;
                if(fault=="cancel")rig.onDown=n=>{if(n==boundary)stop.Cancel();};
                var state=new SessionBehavior(91);
                state.Begin("Copy this line",false);
                var motor=new Desktop(stop.Token,Pace.Humanized,state.Hands,rig);
                using var timing=timed?motor.MeasureEntry(InteractionTiming.Now):null;
                timing?.Prepare(text,true);
                int confirms=0,checks=0;
                Task Confirm(int count){
                    if(count!=++confirms||count!=rig.pressed.Count||rig.held.Count!=1||
                       !rig.held.Contains(expected[count-1]))throw new Exception("Unexpected prefix or outstanding contacts.");
                    // Deterministic cost sample. No extra work is dispatched.
                    timing?.Checked(0,Stopwatch.Frequency/40);
                    string actual=text[..count];
                    if(count==boundary-1){
                        if(fault=="focus")throw new Reobserve("Simulated loss of focus.");
                        if(fault=="feedback")rig.ready=false;
                        if(fault=="prefix")actual+="x";
                        if(fault=="pending")actual=actual[..^1];
                    }
                    if(Desktop.EntryProgress(text,count,actual)!=Desktop.EntryStatus.Present)
                        throw new Reobserve("Simulated prefix mismatch.");
                    return Task.CompletedTask;
                }
                void Ready(){
                    if(++checks!=confirms+1)throw new Exception("Missing readiness check.");
                    if(fault=="layout"&&checks==boundary)throw new Reobserve("Simulated layout change.");
                }
                bool stopped=false;
                try{await Roll(motor,sequence,Ready,Confirm);}
                catch(Exception e)when(e is Reobserve or Handoff or OperationCanceledException){stopped=true;}
                int delivered=fault switch{"none"=>6,"dispatch" or "release" or "cancel"=>boundary,_=>boundary-1};
                int acknowledged=delivered-(fault=="dispatch"?1:0);
                Checks.Check(stopped==(fault!="none")&&rig.held.Count==0&&rig.peak<=2&&
                    rig.pressed.Select(p=>p.code).SequenceEqual(expected.Take(delivered))&&
                    motor.Characters==acknowledged&&confirms==(fault=="none"?5:boundary-1)&&
                    (rig.aborted>0||rig.up.SequenceEqual(expected.Take(delivered)))&&
                    (fault!="none"||rig.overlaps==5&&rig.aborted==0&&checks==6),
                    $"rolling input {fault} at {boundary} / {acknowledged} confirmed dispatches, none held");
            }
        }
    }
#endif
    internal interface ITextSink {
        void Start(int seed,string sample);
        void Deliver(ushort key,long pressed);
        Task Confirm();
        void Finish();
    }
    internal static async Task<int> Run(ITextSink? sink=null,bool flow=false){
        foreach(string failure in new[]{"feedback","focus","cancel"})await Fault(failure);
        using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(90));
        var original=new[]{(719,"please bring the blue notebook home"),(412,"o trem chegou cedo na cidade"),(92,"we will all meet in the small hall"),(398,"a turma termina o trabalho hoje"),
            // The final two lines were set aside from timing calibration.
            (11049,"the gallery assistant keeps a yellow pencil by the door"),
            (22568,"o primeiro aluno encontrou o livro no corredor")};
        // Use the same strings and seeds across intents so task mix cannot explain a difference.
        var unseen=new[]{(721347,"in a few days we will meet at the station to discuss the next experiment"),
            (846302,"a luz da sala se apaga quando o grupo sai para o intervalo da tarde"),
            (492810,"the coordinator has an updated list of all the instruments in the workshop"),
            (317043,"a pesquisadora abre o caderno e anota os resultados de cada rodada")};
        foreach(var intent in flow?new[]{"Copy","Draft"}:new[]{"Copy"})
        foreach(var (seed,sample) in flow?unseen:original){
            var rig=new Recorder();
            if(sink!=null){
                sink.Start(seed,sample);
                rig.onDown=n=>sink.Deliver(rig.pressed[n-1].code,rig.pressed[n-1].tick);
            }
            var s=new SessionBehavior(seed);
            s.Begin(intent+" the line",false);
            var h=s.Hands;
            var motor=new Desktop(stop.Token,Pace.Humanized,h,rig);
            h.TypeStart();
            List<int> desired=[];
            KeyStroke? At(int i)=>i>=sample.Length?null:sample[i]==' '?new KeyStroke(32,57,false,[]):TypingDistribution.Letter(sample[i]);
            int Interval(int i){
                bool letters=i+1<sample.Length&&sample[i]!=' '&&sample[i+1]!=' ';
#if PREVIEW15
                int raw=h.CharacterGap(sample,i+1);
                return letters?KeyCoordination.Gap(raw,At(i)!.Scan,At(i+1)!.Scan,s):raw;
#else
                return h.CharacterGap(sample,i+1,false,At(i),letters?At(i+1):null,true);
#endif
            }
#if !PREVIEW15
            using var precision=motor.TypingTimer(sample.Length);
#endif
            for(int i=0;i<sample.Length;i++){
                if(sink!=null&&i>0)await sink.Confirm();
                var a=At(i)!;
                int gap=Interval(i);
#if PREVIEW15
                int hold=Math.Min(gap-12,h.KeyHold());
#else
                int hold=CheckTiming.Hold(h,gap,a,i+1<sample.Length?At(i+1):null,sample);
#endif
                desired.Add(gap);
#if PREVIEW15
                if(At(i+1) is {} b&&KeyCoordination.CanOverlap(a,b,gap,hold,s)){
                    gap=Interval(++i);hold=Math.Min(gap-12,h.KeyHold());desired.Add(gap);
                    int overlap=Math.Min(hold/2,h.Between(12,28));
                    await Pair(motor,a,b,desired[^2],hold,overlap,()=>{},()=>sink?.Confirm()??Task.CompletedTask);
                }
#else
                if(At(i+1) is {} b&&KeyCoordination.Plan(h,sample,i,a,b,gap,hold,At,true) is {} sequence){
                    desired.AddRange(sequence.Skip(1).Select(x=>x.Gap));
                    await Roll(motor,sequence,()=>{},offset=>sink?.Confirm()??Task.CompletedTask);
                    i+=sequence.Count-1;
                    gap=sequence[^1].Gap;hold=sequence[^1].Hold;
                }
#endif
                else await Single(motor,a,hold,_=>{});
                int wait=gap-hold;
#if !PREVIEW15
                wait=h.ReleaseDelay(wait,i==sample.Length-1,true);
#endif
                await Task.Delay(wait,stop.Token);
            }
            if(sink!=null)await sink.Confirm();
            var end=Stopwatch.GetTimestamp();
            sink?.Finish();
            bool exact=rig.pressed.Select(t=>t.code).SequenceEqual(sample.ToUpperInvariant().Select(c=>(ushort)c));
            if(!exact||rig.held.Count!=0||rig.released!=sample.Length||rig.peak>2||
                !rig.up.SequenceEqual(rig.pressed.Select(p=>p.code))||rig.overlaps!=rig.overlapMs.Count)
                throw new InvalidOperationException("Unexpected input sequence on the recording device.");
            double Ms(long a,long b)=>Math.Round(Stopwatch.GetElapsedTime(a,b).TotalMilliseconds,2);
            var actual=rig.pressed.Zip(rig.pressed.Skip(1),(x,y)=>Ms(x.tick,y.tick)).ToArray();
            Console.WriteLine(JsonSerializer.Serialize(new{seed,intent,exact,count=rig.pressed.Count,rig.released,rig.peak,rig.overlaps,rig.longest,rig.overlapMs,
                planned=desired.SkipLast(1),actual,lastToEnd=Ms(rig.pressed[^1].tick,end)}));
        }
        return 0;
    }
}
