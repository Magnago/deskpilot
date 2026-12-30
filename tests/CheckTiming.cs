using DeskPilot;
using System.Diagnostics;
using System.Reflection;
using static Checks;

// The same test binary also runs with the archived Windows libraries.
// Bind before the first key. Preview 36 has no adaptive waits.
internal static class CheckTiming
{
    const BindingFlags Flags=BindingFlags.NonPublic|BindingFlags.Instance;
    static readonly Action<Desktop.EntryTiming,string,bool>? prepare=typeof(Desktop.EntryTiming)
        .GetMethod("Prepare",Flags)?.CreateDelegate<Action<Desktop.EntryTiming,string,bool>>();
    static readonly Func<Desktop.EntryTiming,int,int,int>? wait=typeof(Desktop.EntryTiming)
        .GetMethod("BeforeCheck",Flags)?.CreateDelegate<Func<Desktop.EntryTiming,int,int,int>>();
    static readonly Func<HumanInput,int,KeyStroke?,KeyStroke?,bool,bool,int>? contact=typeof(HumanInput)
        .GetMethod("LetterHold",Flags)?.CreateDelegate<Func<HumanInput,int,KeyStroke?,KeyStroke?,bool,bool,int>>();
    static readonly Func<HumanInput,string,int,KeyStroke?,KeyStroke?,bool,bool,int>? entry=typeof(HumanInput)
        .GetMethod("EntryHold",Flags)?.CreateDelegate<Func<HumanInput,string,int,KeyStroke?,KeyStroke?,bool,bool,int>>();
    internal static int Hold(HumanInput hand,int gap,KeyStroke? first,KeyStroke? next,string text="")=>
        entry?.Invoke(hand,text,gap,first,next,true,false)??
        contact?.Invoke(hand,gap,first,next,true,false)??Math.Min(gap-12,hand.KeyHold());
    internal static bool Available=>wait!=null&&prepare!=null;
    internal static void Prepare(Desktop.EntryTiming timing,string text){
        if((wait==null)!=(prepare==null))throw new InvalidOperationException("Incomplete timing API");
        prepare?.Invoke(timing,text,true);
    }
    internal static int Wait(Desktop.EntryTiming? timing,int gap,int delay)=>
        timing==null?delay:wait?.Invoke(timing,gap,delay)??delay;

    internal static void Rules(){
        Check(Available,"readback budget API");
        long T(int ms)=>ms*Stopwatch.Frequency/1000;
        int[] Test(int[] costs,int gap=100,int available=40,string goal="Copy this line",bool exact=true,
            bool robot=false,bool interrupted=false,string? text=null,int[]? gaps=null,int skip=-1){
            var state=new SessionBehavior(5371);
            state.Begin(goal,false);
            if(interrupted)state.Trouble(RecoveryCause.Interrupted);
            var motor=new Desktop(default,robot?Pace.Robot:Pace.Humanized,state.Hands,new FrameTyping());
            using var b=motor.MeasureEntry(0);
            b.Prepare(text??new string('a',costs.Length+1),exact);
            var result=new int[costs.Length+1];
            b.Checked(0,T(30));
            for(int i=0;i<=costs.Length;i++){
                long tick=T((i+1)*150);
                b.Sent([new(){Kind=1,Key=65}],tick);
                int planned=gaps?[i]??gap;
                result[i]=i==skip?available:b.BeforeCheck(planned,available);
                if(i!=skip&&b.BeforeCheck(planned,available)!=available)throw new Exception("Reused reservation");
                if(i<costs.Length)b.Checked(tick,tick+T(costs[i]));
            }
            return result;
        }
        int[] slow=[25,25,25,25,25];
        int[] normal=[40,40,40,40,18,40];
        Check(Test(slow).SequenceEqual(normal),"three compatible waits before adjusting, never on final release");
        Check(Test(slow,goal:"Draft this line").SequenceEqual(normal)&&
            Test(slow,goal:"Search the line",text:"a book").SequenceEqual(normal),"compose and word search");
        Check(Test(slow,text:"edição").SequenceEqual(normal),"letter eligibility across layouts");
        int[] sequence=Enumerable.Repeat(25,10).ToArray();
        int[] plan=[100,100,100,60,100,100,100,100,100,100,100];
        Check(Test(sequence,gaps:plan).SequenceEqual([40,40,40,40,37,37,18,18,18,18,40]),
            "a tight gap bounds just the next two reservations");
        plan[5]=0;
        int[] reset=[40,40,40,40,37,40,40,40,18,18,40];
        Check(Test(sequence,gaps:plan).SequenceEqual(reset)&&Test(sequence,gaps:plan,skip:5).SequenceEqual(reset),
            "missing and ineligible contacts break the run");
        foreach(int dip in new[]{1,50,62}){
            int[] costs=[20,24,24,24,dip,21,22,23,24,25];
            Check(Test(costs).SequenceEqual([40,40,40,40,23,40,40,40,40,22,40]),
                $"readback change resets and recovers after {dip} ms");
        }
        int[] high=[49,49,49,49,49];
        Check(Test(high,60,12)[4]==9&&Test(high,100,12)[4]==6&&
            Test(high,200,140)[4]==115,"minima and cap survive high cost");
        Check(Test([2,3,2,3,2]).All(x=>x==40)&&Test(slow,55).All(x=>x==40)&&
            Test([25,25,25,25]).All(x=>x==40),"ordinary checks, short commands and minimum gaps are unchanged");
        Check(Test(slow,exact:false).All(x=>x==40)&&Test(slow,robot:true).All(x=>x==40)&&
            Test(slow,interrupted:true).All(x=>x==40),"no reserve on Robot, interrupted or nonempty entry");
        foreach(var goal in new[]{"Copy exactly","Edit this line","Search","Compare two items"})
            Check(Test(slow,goal:goal).All(x=>x==40),"exclude "+goal);
        foreach(var text in new[]{"123456","test@local","a\nbcde","a\tbcde","a🟢bcd","box_42"})
            Check(Test(slow,text:text).All(x=>x==40),"exclude structured data or controls");
        var device=new Desktop(default,Pace.Humanized,null,new FrameTyping());
        foreach(int n in new[]{19,20,22}){
            using var timing=device.MeasureEntry(0);
            for(int i=0;i<n;i++)timing.Sent([new(){Kind=1,Key=65}],T(10+100*i+(i>=8?2:0)));
            if(n==20)timing.Complete();
        }
        string report=device.Metrics.Report();
        Check(report.Contains("burst-near [16]")&&report.Contains("partial-near [18]"),
            "adjacent differences below two milliseconds, separately for long complete and partial commands");
    }
}
