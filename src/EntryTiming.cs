namespace DeskPilot;

// A burst is a single plain text command. Never bridge a recovery, store keys
// or retain a timing trace. Dispatch is not evidence of a painted glyph.
internal sealed partial class Desktop
{
    EntryTiming? entryTiming;
    internal EntryTiming MeasureEntry(long start) => entryTiming=new(this,start);

    internal sealed class EntryTiming(Desktop owner,long start):IDisposable
    {
        long first,last,between,checks;
        int count,shortGaps,nearEqual;
        double mean,m2,longest,priorGap;
        bool complete,disposed;

        // Reserve part of an intended press interval for measured readback.
        // This lives only for one literal. It cannot change delivery, postpone
        // a release, or authorize another press without the next fresh check.
        int length,previous,recent,checkedAt,usedAt,reserved;
        int priorLimit,olderLimit;
        internal void Prepare(string text,bool exact){
            if(count!=0||!exact||text.Length<6||
                owner.Human is not {Behavior:{Careful:false,Rethink:false,Priority:not WorkPriority.Precise} state} hand||
                !(state.Intent is AttentionTask.Transcribe or AttentionTask.Compose||hand.QueryPhrase(text,true))||
                !text.All(c=>char.IsLetter(c)||c is ' ' or '.' or ',' or '!' or '?'))return;
            length=text.Length;
        }
        internal int BeforeCheck(int gap,int wait){
            if(count<3||count>=length||usedAt==count)return wait;
            // A skipped check, unmapped stroke or discontinuity breaks the run.
            // Keep the last two limits, never the amounts actually deducted.
            // Otherwise a single zero would suppress the entire remaining line.
            if(usedAt!=count-1)olderLimit=priorLimit=0;
            usedAt=count;
            if(checkedAt!=count-1||gap<=KeyCoordination.MinimumGap||wait<=6){
                olderLimit=priorLimit=0;
                return wait;
            }
            int room=Math.Min(wait-6,Math.Min(gap/4,(gap-KeyCoordination.MinimumGap)*2/3));
            int limit=Math.Clamp(Math.Min(previous,recent)-3,0,Math.Min(25,room));
            // Removing more time on each slower transition flattens the
            // intended rhythm. Use only the part shared by three intervals.
            int credit=Math.Min(limit,Math.Min(priorLimit,olderLimit));
            olderLimit=priorLimit;
            priorLimit=limit;
            reserved+=credit;
            return wait-credit;
        }

        internal void Sent(ReadOnlySpan<Input> events,long now){
            foreach(var e in events){
                if(e.Kind!=1||(e.KeyFlags&2)!=0||
                    ((e.KeyFlags&4)==0&&e.Key is 16 or 17 or 18 or >=160 and <=165))continue;
                if(++count==1)first=now;
                else{
                    double gap=System.Diagnostics.Stopwatch.GetElapsedTime(last,now).TotalMilliseconds;
                    double delta=gap-mean;
                    mean+=delta/(count-1);
                    m2+=delta*(gap-mean);
                    longest=Math.Max(gap,longest);
                    if(gap<=100)shortGaps++;
                    if(count>2&&Math.Abs(gap-priorGap)<2)nearEqual++;
                    priorGap=gap;
                }
                // Commit only the checks followed by another press.
                between=checks;
                last=now;
            }
        }
        internal void Checked(long from,long to){
            if(count==0||to<from)return;
            checks+=to-from;
            if(count>=length)return;
            double ms=System.Diagnostics.Stopwatch.GetElapsedTime(from,to).TotalMilliseconds;
            previous=checkedAt==count-1&&ms<50?recent:0;
            recent=ms<50?(int)ms:0;
            checkedAt=count;
        }
        internal void Complete()=>complete=true;
        public void Dispose()=>Finish(InteractionTiming.Now);
        internal void Finish(long end){
            if(disposed)return;
            disposed=true;
            owner.entryTiming=null;
            if(count==0)return;
            var m=owner.Metrics;
            string prefix=complete?"burst-":"partial-";
            m.Milliseconds(prefix+"presses",count);
            m.Record(prefix+"first",start,first);
            m.Record(prefix+"span",first,last);
            m.Record(prefix+"checks",0,between);
            m.Record(prefix+"tail",last,end);
            // No distribution for short literals, where a summary could
            // recover the individual intervals.
            if(count<20)return;
            if(reserved>0)m.Milliseconds(prefix+"reserved",reserved);
            m.Milliseconds(prefix+"sd",(int)Math.Round(Math.Sqrt(m2/(count-1))));
            m.Milliseconds(prefix+"max",(int)Math.Round(longest));
            m.Milliseconds(prefix+"fast",shortGaps);
            m.Milliseconds(prefix+"near",nearEqual);
        }
    }
}
