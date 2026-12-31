namespace DeskPilot;

// One downward wheel gesture while the rest of a visible passage is read.
// It only divides the amount the planner requested into small steps. Every
// step keeps the usual window, pointer and movement checks of the gesture.
internal sealed class ReadingGlide
{
    readonly TaskCadence owner;
    readonly Random random;
    readonly double[] weights;
    int group;
    internal WheelTick[] Ticks{get;}
    internal double SpentMs{get;private set;}
    internal ReadingGlide(TaskCadence owner,int amount,Random random){
        this.owner=owner;this.random=random;
        var ticks=new List<WheelTick>();
        int groups=0;
        for(int left=-amount;left>0;){
            int size=Math.Min(left,random.NextDouble()<.55?1:2);
            for(int i=0;i<size;i++)ticks.Add(new(-1,i==0?0:random.Next(70,150),i==0));
            left-=size;groups++;
        }
        Ticks=[..ticks];
        // The passage uncovered by the last step belongs to the next view.
        weights=[..Enumerable.Range(0,groups).Select(_=>.7+.6*random.NextDouble())];
    }
    // Before each step except the first. Unused time stays owed to the reader.
    internal int Next(){
        if(++group>=weights.Length)return 0;
        double ms=owner.Owed*weights[group-1]/weights[(group-1)..].Sum();
        return (int)Math.Clamp(ms,0,25000);
    }
    internal void Spent(int ms){SpentMs+=ms;owner.Pay(ms);}
    // An occasional one-step look back at the lines just passed, out of the
    // time already set aside for them. Net travel is unchanged.
    internal bool LooksBack(int ms)=>group>=2&&ms>=5000&&random.NextDouble()<.10;
}
