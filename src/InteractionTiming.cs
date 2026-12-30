using System.Diagnostics;
using System.Globalization;

namespace DeskPilot;

// One execution, no keyboard contents, URLs, pixels or coordinates.
// Intervals are elapsed wall time. Overlapping components are not additive.
internal sealed class InteractionTiming
{
    readonly Dictionary<string,List<int>> samples=[];
    long motionStart,previousClick;
    int chars;
    long typingTicks;
    internal static long Now=>Stopwatch.GetTimestamp();
    internal void Record(string kind,long start,long end){
        if(end<start)return;
        Milliseconds(kind,(int)Math.Round(Stopwatch.GetElapsedTime(start,end).TotalMilliseconds));
    }
    internal void Milliseconds(string kind,int elapsed){
        if(!samples.TryGetValue(kind,out var values))samples[kind]=values=[];
        values.Add(elapsed);
    }
    internal void Record(string kind,long start)=>Record(kind,start,Now);
    internal void Motion(bool moved)=>motionStart=moved?Now:0;
    internal void IncludeApproach(long start)=>motionStart=start;
    internal void Clicked(){
        long end=Now;
        if(motionStart!=0)Record("move-click",motionStart,end);
        if(previousClick!=0)Record("click-gap",previousClick,end);
        previousClick=end;
        motionStart=0;
    }
    internal void Typed(int length,long start,bool address){
        long end=Now;
        Record(address?"field-entry":"text-entry",start,end);
        if(!address&&length>0){chars+=length;typingTicks+=end-start;}
    }
    internal string Report(){
        var fields=samples.Select(pair=>$"{pair.Key} [{string.Join(",",pair.Value)}]").ToList();
        if(typingTicks>0){
            double wpm=chars*12d/Stopwatch.GetElapsedTime(0,typingTicks).TotalSeconds;
            fields.Add(FormattableString.Invariant($"{chars} characters {wpm:F1} WPM"));
        }
        return fields.Count==0?"":"Timing (ms)   ·   "+string.Join("   ·   ",fields);
    }
}
internal sealed partial class Desktop
{
    internal InteractionTiming Metrics{get;}=new();
    internal IDisposable ReportTo(Action<string> log)=>new TimingScope(Metrics,log);
    sealed class TimingScope(InteractionTiming timing,Action<string> log):IDisposable
    {
        public void Dispose(){if(timing.Report() is {Length:>0} report)log(report);}
    }
}

internal sealed partial class Desktop
{
    // One scoped click / type / click batch. Keep timestamps only and report
    // only on actual delivery. Never carry times across an interrupted plan.
    FormTiming? formTiming;
    internal IDisposable? MeasureForm(bool bound)=>bound?formTiming=new FormTiming(this):null;
    sealed class FormTiming(Desktop owner):IDisposable
    {
        long released,first,last;
        bool finished;
        internal void Delivered(Input[] events,long now){
            foreach(var e in events){
                if(finished)return;
                if(e.Kind==0){
                    if(released==0&&(e.MouseFlags&4)!=0)released=now;
                    else if(last!=0&&(e.MouseFlags&2)!=0){
                        owner.Metrics.Record("form-active",first,last);
                        owner.Metrics.Record("form-to-button",last,now);
                        finished=true;
                    }
                }else if(released!=0&&e.Kind==1&&(e.KeyFlags&2)==0&&
                    ((e.KeyFlags&4)!=0||e.Key is not (16 or 17 or 18 or >=160 and <=165))){
                    if(first==0){
                        first=now;
                        owner.Metrics.Record("form-to-first",released,first);
                    }
                    last=now;
                }
            }
        }
        public void Dispose(){owner.formTiming=null;}
    }
}
