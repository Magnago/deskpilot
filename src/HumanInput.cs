using System.Security.Cryptography;

namespace DeskPilot;

// Humanized input is deliberately stateful: successive samples are not a fixed
// preset, and a session never shares its random sequence with another session.
// All coordinates still come from the checked image; this only shapes motion.
internal sealed class HumanInput
{
    internal sealed class Path
    {
        // The longest slice of stroke time one sample may consume. A stalled or
        // late timer then pauses the pointer instead of making it leap ahead.
        const double Slice=16;
        readonly Point[] points=new Point[257];
        readonly double[] length=new double[257];
        internal Point Start=>points[0];
        internal Point End=>points[^1];
        internal double Milliseconds{get;}
        internal Path(Point start,Point end,Point first,Point second,double milliseconds)
        {
            Milliseconds=milliseconds;
            for(int i=0;i<points.Length;i++){
                double t=i/(points.Length-1d),u=1-t;
                double Curve(double a,double b,double c,double d)=>
                    u*u*u*a+3*u*u*t*b+3*u*t*t*c+t*t*t*d;
                points[i]=new((int)Math.Round(Curve(start.X,first.X,second.X,end.X)),
                    (int)Math.Round(Curve(start.Y,first.Y,second.Y,end.Y)));
                if(i>0)length[i]=length[i-1]+Math.Sqrt(Math.Pow(points[i].X-points[i-1].X,2)+Math.Pow(points[i].Y-points[i-1].Y,2));
            }
        }
        // Position by distance travelled, from rest to rest. The speed peaks
        // early and leaves a longer deceleration into the target.
        internal Point At(double t)
        {
            if(t<=0)return Start;
            if(t>=1)return End;
            t=Math.Pow(t,.75);
            double travelled=t*t*t*(10+t*(-15+6*t))*length[^1];
            int i=Array.BinarySearch(length,travelled);
            if(i>=0)return points[i];
            i=~i;
            if(i>=points.Length)return End;
            double part=(travelled-length[i-1])/(length[i]-length[i-1]);
            return new((int)Math.Round(points[i-1].X+(points[i].X-points[i-1].X)*part),
                (int)Math.Round(points[i-1].Y+(points[i].Y-points[i-1].Y)*part));
        }
        double clock,spent;
        // elapsed is the real time since the stroke began.
        internal Point Next(double elapsed)
        {
            spent+=Math.Clamp(elapsed-clock,0,Slice);
            clock=elapsed;
            return At(spent/Math.Max(1,Milliseconds));
        }
    }
    readonly Random random;
    internal HumanInput(int? seed=null)=>random=seed is {} value?new Random(value):new Random(RandomNumberGenerator.GetInt32(int.MinValue,int.MaxValue));
    double Unit()=>random.NextDouble();
    internal int Between(int minimum,int maximum)=>random.Next(minimum,maximum+1);
    double Normal(double mean,double deviation)
    {
        double u=Math.Max(1e-12,Unit()),v=Unit();
        return mean+deviation*Math.Sqrt(-2*Math.Log(u))*Math.Cos(2*Math.PI*v);
    }
    internal Path Pointer(Point start,Point end,bool dragging=false)
    {
        double dx=end.X-start.X,dy=end.Y-start.Y;
        double distance=Math.Sqrt(dx*dx+dy*dy);
        if(distance<1)return new(start,end,start,end,0);
        double bend=Math.Clamp(Normal(0,distance*.045),-Math.Min(48,distance*.15),Math.Min(48,distance*.15));
        double nx=-dy/distance,ny=dx/distance;
        double first=Between(18,34)/100d,second=Between(64,82)/100d;
        Point Control(double along,double side)=>new(
            (int)Math.Round(start.X+dx*along+nx*side),(int)Math.Round(start.Y+dy*along+ny*side));
        double ms=Math.Clamp((175+(distance+Math.Abs(bend)*.75)*.63)*Math.Exp(Normal(0,.13)),230,1900);
        // Long strokes get enough time to keep every sample a short step.
        ms=Math.Max(ms,distance*1.2);
        if(dragging)ms*=1.45;
        return new(start,end,Control(first,bend),Control(second,bend*.58),ms);
    }
    internal int MotionTick(double fraction)=>
        fraction>.35&&fraction<.8&&Unit()<.018?Between(20,38):Between(7,13);
    internal int ButtonHold()=>Between(48,142);
    // Both halves of a double click must land within the Windows time limit.
    internal int DoubleClickHold()=>Between(45,90);
    internal int DoubleClickGap()=>Between(70,140);
    internal int KeyHold()=>Between(38,128);
    // A key is released before the next one starts, whatever the typing speed.
    internal int CharacterHold(int gap)=>Math.Min(Between(24,82),gap*2/3);
    internal int Grip()=>Between(70,190);
    internal int BeforeClick()=>Between(45,210);
    internal int BeforeScroll()=>Between(120,620);
    internal int WheelGap()=>(int)Math.Clamp(Normal(115,48),45,310);
    internal int AfterAction(VisualAction action)=>action.Op switch{
        "scroll"=>Between(450,1600),
        "open" or "switch"=>Between(450,1350),
        "key"=>Between(170,720),
        "type"=>Between(150,650),
        _=>Between(120,520)
    };
    internal int TypeStart()=>Between(220,1050);
    internal int CharacterGap(string text,int index)
    {
        if(index<=0)return 0;
        if(index>=text.Length)return Between(150,650);
        char c=text[index];
        char previous=text[index-1];
        if(c is '\n' or '\t'||previous is '\n' or '\t')return Between(260,950);
        if(char.IsWhiteSpace(c)||char.IsWhiteSpace(previous))return Between(105,330);
        if(char.IsPunctuation(c)||char.IsPunctuation(previous))return Between(95,310);
        int gap=(int)Math.Clamp(Normal(145,65),45,450);
        // Occasional short bursts and word-boundary hesitations, not a metronome.
        if(Unit()<.075)gap+=Between(170,680);
        return gap;
    }
    internal int AddressCharacterGap(string text,int index)
    {
        if(index<=0)return 0;
        if(index>=text.Length)return Between(180,720);
        char c=text[index],previous=text[index-1];
        int gap=(int)Math.Clamp(Normal(112,48),40,360);
        if(c is '/' or '.' or ':' or '-' or '_'||previous is '/' or '.' or ':' or '-' or '_')
            gap=(int)Math.Clamp(Normal(175,70),65,460);
        if(Unit()<.035)gap+=Between(160,540);
        return gap;
    }
    // Reading happens concurrently with inference. It never fabricates mouse
    // movement or scrolls merely to appear busy.
    internal int ReadingMilliseconds(Frame frame)
    {
        double area=(double)frame.ImageSize.Width*frame.ImageSize.Height;
        int minimum=(int)Math.Clamp(700+area/950,900,2100);
        return (int)Math.Clamp(Normal(minimum+1250,1050),minimum,6500);
    }
}
