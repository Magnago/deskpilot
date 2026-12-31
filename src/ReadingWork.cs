namespace DeskPilot;

// Counts are local to this request, including across a pause. A review
// discards the proposed action and never grants permission to execute it.
internal sealed class ReadingWork(AttentionTask intent)
{
    readonly Dictionary<ulong,int> seen=[];
    readonly ulong salt=BitConverter.ToUInt64(System.Security.Cryptography.RandomNumberGenerator.GetBytes(8));
    internal int NewWords{get;private set;}
    internal int Reviews{get;private set;}
    internal int Misses{get;private set;}
    internal Task<TaskCadence.Phrase[]?> Measure(Frame frame,CancellationToken stop)=>
        TaskCadence.Measure(frame,salt,stop);
    internal int Count(TaskCadence.Phrase[]? phrases){
        if(phrases==null){Misses++;return 0;}
        var (words,counts)=TaskCadence.Unseen(phrases,seen);
        if(counts!=null)TaskCadence.Remember(seen,counts);
        NewWords+=words;
        return words;
    }
    internal bool Review(int words,VisualAction[] plan){
        // A comparison or calculation can require checking multiple values
        // in a shorter source. Cap extra model calls per request, not per view.
        int threshold=intent==AttentionTask.Study?100:65;
        if(words<threshold||Reviews>=2||plan.Length==0||
           plan[0].Op is not ("click" or "scroll" or "type" or "switch" or "done"))return false;
        Reviews++;
        return true;
    }
}
