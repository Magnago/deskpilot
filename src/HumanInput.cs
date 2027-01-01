using System.Security.Cryptography;

namespace DeskPilot;

// What the hands have been doing. Related actions share a tempo and shorten each other's pauses.
internal enum Rhythm { None, Orient, Entry, Scroll, Verify, Page }
internal enum StrokeKind { Still, Direct, Sweep, Correction, Overshoot }
// Pause comes before the tick. Starts marks the first tick of a burst.
internal readonly record struct WheelTick(int Direction,int Pause,bool Starts);

// Humanized input is deliberately stateful: successive samples are not a fixed
// preset, and a session never shares its random sequence with another session.
// All coordinates still come from the checked image; this only shapes motion.
internal sealed class HumanInput
{
    // One continuous movement from rest to rest, with an optional rest afterwards.
    internal sealed class Segment
    {
        const int Count=257;
        readonly double[] x=new double[Count],y=new double[Count],length=new double[Count];
        readonly double skew;
        readonly Unsteady hand;
        internal Point Start{get;}
        internal Point End{get;}
        internal double Milliseconds{get;}
        internal double Rest{get;}
        internal Segment(Point start,Point end,PointF first,PointF second,double milliseconds,double skew,double rest=0,double minimumMsPerPixel=.65,Unsteady hand=default)
        {
            Start=start;End=end;this.skew=skew;Rest=rest;this.hand=hand;
            double far=Math.Max(1,double.Hypot((double)end.X-start.X,(double)end.Y-start.Y));
            double nx=-(end.Y-(double)start.Y)/far,ny=(end.X-(double)start.X)/far;
            for(int i=0;i<Count;i++){
                double t=i/(Count-1d),u=1-t;
                double Curve(double a,double b,double c,double d)=>
                    u*u*u*a+3*u*u*t*b+3*u*t*t*c+t*t*t*d;
                x[i]=Curve(start.X,first.X,second.X,end.X);
                y[i]=Curve(start.Y,first.Y,second.Y,end.Y);
                double side=hand.Side(t),along=hand.Along(t);
                x[i]+=nx*side+ny*along;y[i]+=ny*side-nx*along;
                if(i>0)length[i]=length[i-1]+Math.Sqrt(Math.Pow(x[i]-x[i-1],2)+Math.Pow(y[i]-y[i-1],2));
            }
            // Very long strokes get enough time to stay easy to follow.
            Milliseconds=Math.Max(milliseconds,length[^1]*minimumMsPerPixel);
        }
        // Position by distance travelled. A smaller skew peaks earlier and
        // leaves a longer deceleration into the target.
        internal Point At(double t)
        {
            if(t<=0)return Start;
            if(t>=1)return End;
            t=hand.Hurry(Math.Pow(t,skew));
            double travelled=t*t*t*(10+t*(-15+6*t))*length[^1];
            int i=Array.BinarySearch(length,travelled);
            if(i<0)i=~i;
            if(i<=0)return Start;
            if(i>=Count)return End;
            double span=length[i]-length[i-1],part=span>0?(travelled-length[i-1])/span:1;
            return new((int)Math.Round(x[i-1]+(x[i]-x[i-1])*part),(int)Math.Round(y[i-1]+(y[i]-y[i-1])*part));
        }
    }
    // What keeps a hand from drawing a perfect curve: a slow wander off the line,
    // a slight tremor and an uneven push. All of it fades out at both ends, so the
    // stroke still starts and stops exactly where it was planned.
    internal readonly record struct Unsteady(double Wander,double Waves,double Phase,double Tremor,double Shakes,double Push,double Pulses)
    {
        static double Fade(double t)=>Math.Sin(Math.PI*Math.Clamp(t,0,1));
        internal double Side(double t)=>Wander==0&&Tremor==0?0:Fade(t)*(
            Wander*(.7*Math.Sin(2*Math.PI*Waves*t+Phase)+.3*Math.Sin(2*Math.PI*Waves*2.3*t+2.1*Phase))+
            Tremor*Math.Sin(2*Math.PI*Shakes*t+1.7*Phase));
        internal double Along(double t)=>Tremor==0?0:Fade(t)*Tremor*.6*Math.Sin(2*Math.PI*Shakes*1.27*t+.6*Phase);
        // Never runs backwards: the slope of the added wave stays below one.
        internal double Hurry(double t)=>Push==0?t:Math.Clamp(t+Push/(2*Math.PI*Pulses)*Fade(t)*Math.Sin(2*Math.PI*Pulses*t+Phase),0,1);
    }
    internal sealed class Path
    {
        // The longest slice of stroke time one sample may consume. A stalled or
        // late timer then pauses the pointer instead of making it leap ahead.
        const double Slice=16;
        internal Segment[] Segments{get;}
        internal StrokeKind Kind{get;}
        internal Point Start=>Segments[0].Start;
        internal Point End=>Segments[^1].End;
        internal double Milliseconds{get;}
        internal Path(StrokeKind kind,params Segment[] segments)
        {
            Kind=kind;Segments=segments;
            Milliseconds=segments.Sum(s=>s.Milliseconds+s.Rest);
        }
        (int Index,bool Resting,Point Position) Locate(double ms)
        {
            for(int i=0;i<Segments.Length;i++){
                var s=Segments[i];
                if(ms<s.Milliseconds)return (i,false,s.At(ms/s.Milliseconds));
                ms-=s.Milliseconds;
                if(ms<s.Rest)return (i,true,s.End);
                ms-=s.Rest;
            }
            return (Segments.Length-1,true,End);
        }
        internal Point At(double t)=>t<=0?Start:t>=1?End:Locate(t*Milliseconds).Position;
        double clock,spent;
        internal bool Brisk{get;set;}
        Point? delivered;
        internal int Index{get;private set;}
        internal bool Resting{get;private set;}
        // An overshoot crosses its target first, so arriving there is not the end of the stroke.
        internal bool Done{get;private set;}
        internal double Progress=>Done||Milliseconds<=0?1:Math.Clamp(spent/Milliseconds,0,1);
        // elapsed is the real time since the stroke began.
        internal Point Next(double elapsed)
        {
            double next=spent+Math.Clamp(elapsed-clock,0,Slice);
            clock=elapsed;
            // The browser may combine successive events before rendering.
            // Stay on the same curve and retain its braking phase. Leave room
            // for two native samples in a single displayed movement.
            if(Brisk){
                var last=delivered??Start;
                bool Fits(Point point){
                    double dx=point.X-(double)last.X,dy=point.Y-(double)last.Y;
                    return dx*dx+dy*dy<=36*36;
                }
                if(!Fits(Locate(next).Position)){
                    double lo=spent,hi=next;
                    for(int i=0;i<8;i++){
                        double mid=(lo+hi)/2;
                        if(Fits(Locate(mid).Position))lo=mid;else hi=mid;
                    }
                    next=lo;
                }
            }
            spent=next;
            (Index,Resting,var at)=Locate(spent);
            Done=spent>=Milliseconds||Index==Segments.Length-1&&at==End;
            delivered=Done?End:at;
            return delivered.Value;
        }
    }
    readonly Random random;
    // Typing mood has its own sequence, so it never disturbs the other samples.
    readonly Random mood;
    readonly double arc;
    readonly Func<long> now;
    internal HumanInput(int? seed=null,Func<long>? clock=null)
    {
        int chosen=seed??RandomNumberGenerator.GetInt32(int.MinValue,int.MaxValue);
        random=new Random(chosen);
        mood=new Random(chosen^0x2f6b19d3);
        arc=mood.Next(2)==0?-1:1;
        now=clock??(()=>Environment.TickCount64);
        tempo=Normal(0,.1);
        preferredTempo=Math.Clamp(tempo,-.10,.10);
    }
    double Unit()=>random.NextDouble();
    internal int Between(int minimum,int maximum)=>random.Next(minimum,maximum+1);
    double Normal(double mean,double deviation)
    {
        double u=Math.Max(1e-12,Unit()),v=Unit();
        return mean+deviation*Math.Sqrt(-2*Math.Log(u))*Math.Cos(2*Math.PI*v);
    }

    // PACING. One slowly drifting tempo is shared by everything the hands do. Positive is slower.
    internal SessionBehavior? Behavior{get;init;}
    internal void Rest(){
        tempo=Behavior!=null?preferredTempo:0;preparedLetters=null;fluency=0;last=long.MinValue;run=0;Rhythm=Rhythm.None;Latest=null;
    }
    // Preserve the geometric baseline for isolated mechanics tests. A live session
    // modulates it by recent work, uncertainty and the rhythm of related actions.
    bool Routine=>Behavior is {Careful:false};
    double Journey(double distance,Rectangle? room,bool dragging=false){
        double time=Travel(distance,room);
        if(Behavior==null)return time;
        // For drags the room is centered on the exact requested point.
        // Keep the original grip, braking curve and time for feedback.
        if(Routine&&!dragging)time*=SessionBehavior.TravelPace;
        else if(dragging&&distance>80&&room is {} interior&&Behavior.AllowApproach&&
                Behavior.Priority!=WorkPriority.Precise){
            double span=Math.Min(interior.Width,interior.Height);
            time*=1-.18*Math.Clamp((span-48)/112,0,1)*Math.Min(1,(distance-80)/55);
        }
        return time*(dragging?1:Behavior.RoutineScale)*Behavior.MotionScale*Math.Clamp(1+tempo*.32+Normal(0,.036),.88,1.14);
    }
    readonly double preferredTempo;
    double tempo,fluency;
    long last=long.MinValue;
    int run;
    internal Rhythm Rhythm{get;private set;}
    internal double Tempo=>tempo;
    bool Recent=>last!=long.MinValue&&now()-last<4500;
    void Enter(Rhythm next)
    {
        long t=now();
        run=next==Rhythm&&Recent?Math.Min(run+1,6):0;
        // After a long gap most of the earlier tempo is forgotten.
        double kept=last!=long.MinValue&&t-last>20000?.35:.85;
        double home=Behavior!=null?preferredTempo:0;
        tempo=Math.Clamp(kept*tempo+(1-kept)*home+Normal(0,.06),-.28,.28);
        Rhythm=next;last=t;
    }
    // A duration inside fixed bounds, placed by the current tempo with a little spread.
    int Paced(int minimum,int maximum)=>
        (int)Math.Round(minimum+(maximum-minimum)*Math.Clamp(Normal(.42+tempo*1.3+((Behavior?.RoutineScale??1)-1),.17),0,1));
    // A new page replaces what was on screen, so the next look is a full read.
    internal void Page()=>Enter(Rhythm.Page);

    // POINTER. room is the clickable interior, when accessibility data proved one.
    internal StrokeKind? Force{get;init;}
    internal Path? Latest{get;private set;}
    internal Path Pointer(Point start,Point end,bool dragging=false,Rectangle? room=null){
        var path=Plan(start,end,dragging,room);
        path.Brisk=Routine&&!dragging;
        return Latest=path;
    }
    Path Plan(Point start,Point end,bool dragging,Rectangle? room)
    {
        double dx=end.X-start.X,dy=end.Y-start.Y;
        double distance=Math.Sqrt(dx*dx+dy*dy);
        if(distance<1)return new(StrokeKind.Still,new Segment(start,end,start,end,0,1));
        double ux=dx/distance,uy=dy/distance;
        Point Offset(Point from,double along,double side)=>new(
            (int)Math.Round(from.X+ux*along-uy*side),(int)Math.Round(from.Y+uy*along+ux*side));
        // Overshoot stays on the same control. With no proven control there is none.
        var past=Offset(end,Math.Clamp(distance*(.012+Unit()*.018),4,16),Normal(0,1.5));
        bool canPass=!dragging&&Behavior?.Careful!=true&&distance>180&&room?.Contains(past)==true;
        if(Behavior!=null&&!dragging&&Force==null)return Reach(start,end,distance,room,Offset);
        bool canCorrect=!dragging&&distance>260;
        double roll=Unit();
        var kind=dragging?distance<160?StrokeKind.Direct:StrokeKind.Sweep:
            distance<110||distance<230&&roll<.45?StrokeKind.Direct:
            canPass&&roll<.14?StrokeKind.Overshoot:
            canCorrect&&roll>.84?StrokeKind.Correction:StrokeKind.Sweep;
        if(Force is {} wanted&&(wanted!=StrokeKind.Overshoot||canPass)&&(wanted!=StrokeKind.Correction||canCorrect))kind=wanted;
        switch(kind){
            case StrokeKind.Direct:
                return new(kind,Straight(start,end,Journey(distance,room,dragging)*(dragging?1.45:1)));
            case StrokeKind.Overshoot:
                return new(kind,Curve(start,past,false,Between(30,85),room),Straight(past,end,Between(95,190)));
            case StrokeKind.Correction:
                double back=Math.Clamp(distance*(.02+Unit()*.03),6,26);
                var near=Offset(end,-back,Normal(0,back*.22));
                return new(kind,Curve(start,near,false,Between(35,100),room),Straight(near,end,Between(100,210)));
            default:
                return new(kind,Curve(start,end,dragging,0,room));
        }
    }
    // Where the pointer may wander. Set to the display before each live move.
    internal Rectangle? Area{get;set;}
    // A live reach has to look like a hand from across a room, not only in a plot:
    // wide arcs, a wrong first direction, hesitation on the way, missing the control
    // and coming back. Nothing is pressed until the exact checked point is reached.
    Path Reach(Point start,Point end,double distance,Rectangle? room,Func<Point,double,double,Point> offset)
    {
        double ms=Journey(distance,room);
        for(double size=1;;size*=.7){
            var path=Attempt(start,end,distance,ms,size,offset);
            if(size<.05||Area is not {} area||!area.Contains(start)||!area.Contains(end)||
               Enumerable.Range(1,79).All(i=>area.Contains(path.At(i/80d))))return path;
        }
    }
    Path Attempt(Point start,Point end,double distance,double ms,double size,Func<Point,double,double,Point> offset)
    {
        if(distance<40)return new(StrokeKind.Direct,Stroke(start,end,ms,size));
        var parts=new List<Segment>();
        var from=start;
        double left=ms;
        void Go(Point to,double time,double rest=0){parts.Add(Stroke(from,to,time,size,rest));from=to;left-=time;}
        // Sometimes the hand sets off, slows down while the eyes find the control, and goes on.
        if(distance>280&&Unit()<.28){
            double part=.38+Unit()*.3;
            Go(offset(start,distance*part,(Unit()<.5?-1:1)*distance*(.05+Unit()*.11)*size),ms*(.3+part*.5),Between(35,150));
        }
        double roll=Unit();
        if(distance>120&&Behavior?.Careful!=true&&roll<.32){
            double beyond=Math.Clamp(distance*(.035+Unit()*.055),8,55)*size;
            Go(offset(end,beyond,Normal(0,beyond*.6)),Math.Max(ms*.4,left*.9),Between(30,110));
            Go(end,Between(130,260));
            return new(StrokeKind.Overshoot,[..parts]);
        }
        int corrections=distance<120?(roll<.65?0:1):roll<.52?0:roll<.87?1:2;
        if(corrections==0){
            Go(end,Math.Max(ms*.45,left));
            return new(distance<110?StrokeKind.Direct:StrokeKind.Sweep,[..parts]);
        }
        double miss=Math.Clamp(distance*(.04+Unit()*.08),6,80)*size;
        Go(offset(end,-miss,Math.Clamp(Normal(0,miss*.9),-1.6*miss,1.6*miss)),Math.Max(ms*.4,left*.86),Between(15,90));
        if(corrections==2)Go(offset(end,-miss*(.15+Unit()*.25),Normal(0,miss*.25)),Between(110,210),Between(10,70));
        Go(end,Between(120,250));
        return new(StrokeKind.Correction,[..parts]);
    }
    Segment Stroke(Point start,Point end,double ms,double size,double rest=0)
    {
        double dx=end.X-start.X,dy=end.Y-start.Y;
        double distance=Math.Max(1,Math.Sqrt(dx*dx+dy*dy));
        double nx=-dy/distance,ny=dx/distance;
        // How far the stroke leaves the straight line. Now and then it is nearly straight.
        double peak=Math.Min(170,distance*(Unit()<.12?.02+Unit()*.03:.075+Unit()*.13))*size;
        // The wrist turns around the same side for most of a session.
        if(Unit()<.68?arc<0:arc>0)peak=-peak;
        double shape=Unit(),first,second;
        if(shape<.55){first=peak*(1.05+Unit()*.6);second=peak*(.9+Unit()*.6);}   // one arc
        else if(shape<.75){first=peak*2.1;second=-peak*(.9+Unit()*.7);}          // sets off wrong, swings back
        else if(shape<.88){first=peak*(.1+Unit()*.3);second=peak*2;}             // bends late
        else{first=peak*2;second=peak*(.1+Unit()*.3);}                           // bends early
        PointF Control(double along,double side)=>new((float)(start.X+dx*along+nx*side),(float)(start.Y+dy*along+ny*side));
        double seconds=ms/1000;
        var hand=new Unsteady(Math.Min(20,distance*(.006+Unit()*.014))*size,.8+Unit()*1.5,Unit()*2*Math.PI,
            Math.Min(distance*.02,.8+Unit()*1.5)*size,Math.Max(1,seconds*(6+Unit()*4)),.1+Unit()*.3,1.4+Unit()*1.8);
        return new(start,end,Control(.16+Unit()*.26,first),Control(.56+Unit()*.28,second),ms,.62+Unit()*.34,rest,Routine?.54:.65,hand);
    }
    // Travel time follows from the journey alone, so the pointer is predictable to watch.
    // Long moves cost less per pixel. A small control gets a little longer, which shows
    // what is about to be pressed while there is still time to interrupt.
    internal static double Travel(double distance,Rectangle? room=null)
    {
        double small=room is {} r?Math.Clamp((40-Math.Min(r.Width,r.Height))/40d,0,1):0;
        return Math.Max(120,60+20*Math.Sqrt(distance))+110*small;
    }
    Segment Straight(Point start,Point end,double ms)
    {
        double dx=end.X-start.X,dy=end.Y-start.Y;
        double side=Math.Clamp(Normal(0,.012),-.03,.03);
        return new(start,end,new((float)(start.X+dx/3-dy*side),(float)(start.Y+dy/3+dx*side)),
            new((float)(start.X+dx*2/3-dy*side),(float)(start.Y+dy*2/3+dx*side)),ms,.82+Unit()*.18);
    }
    Segment Curve(Point start,Point end,bool dragging,double rest,Rectangle? room=null)
    {
        double dx=end.X-start.X,dy=end.Y-start.Y;
        double distance=Math.Max(1,Math.Sqrt(dx*dx+dy*dy)),limit=Math.Min(52,distance*.14);
        double nx=-dy/distance,ny=dx/distance;
        double Bend(double spread)=>Math.Clamp(Normal(0,distance*spread),-limit,limit);
        double first=Bend(.045),second;
        double shape=Unit();
        // A plain arc, a late hook into the target, or a slight S.
        if(shape<.55)second=first*(.4+Unit()*.5);
        else if(shape<.82){second=first;first*=.15+Unit()*.2;}
        else second=-first*(.35+Unit()*.45);
        PointF Control(double along,double side)=>new((float)(start.X+dx*along+nx*side),(float)(start.Y+dy*along+ny*side));
        double ms=Journey(distance,room,dragging);
        return new(start,end,Control(.16+Unit()*.2,first),Control(.62+Unit()*.22,second),
            ms*(dragging?1.45:1),.68+Unit()*.26,rest,Routine&&!dragging ? .54 : .65);
    }
    // A point near the requested one that is still well inside the same control.
    // Never moves a request that was aimed at the edge.
    internal Point Endpoint(Point wanted,Rectangle room,Size reach)
    {
        if(!room.Contains(wanted))return wanted;
        if(Behavior?.Careful==true)return wanted;
        int across=Math.Min(reach.Width,(int)(room.Width*.24)),down=Math.Min(reach.Height,(int)(room.Height*.24));
        double spread=Behavior is {} state ? .54-state.Style.Precision*.18 : .45;
        int x=wanted.X+(int)Math.Round(Math.Clamp(Normal(0,across*spread),-across,across));
        int y=wanted.Y+(int)Math.Round(Math.Clamp(Normal(0,down*spread),-down,down));
        return new(Math.Clamp(x,room.Left,room.Right-1),Math.Clamp(y,room.Top,room.Bottom-1));
    }
    // The control's bounds with its border left out. Null when the size is implausible.
    internal static Rectangle? Interior(Rectangle control)
    {
        if(control.Width is <16 or >700||control.Height is <12 or >260)return null;
        return Rectangle.Inflate(control,-Math.Max(4,(int)(control.Width*.16)),-Math.Max(3,(int)(control.Height*.2)));
    }
    internal int MotionTick(double fraction)=>
        Latest is {Brisk:true}?Between(5,9):
        fraction>.35&&fraction<.8&&Unit()<.018?Between(20,38):Between(7,13);

    // BUTTONS AND KEYS
    internal int ButtonHold()=>Paced(48,142);
    // Both halves of a double click must land within the Windows time limit.
    internal int DoubleClickHold()=>Between(45,90);
    internal int DoubleClickGap()=>Between(70,140);
    internal int KeyHold()=>Paced(38,128);
    static bool MappedPair(KeyStroke? first,KeyStroke? next)=>
        first is {Held.Length:0,Extended:false}&&next is {Held.Length:0,Extended:false}&&
        KeyCoordination.Place(first.Scan)!=null&&KeyCoordination.Place(next.Scan)!=null;

    bool PreparedEntry(bool exact,bool recovered)=>exact&&!recovered&&
        Behavior is {Careful:false,Rethink:false,Intent:AttentionTask.Transcribe or AttentionTask.Compose};

    // A steadier contact inside the planned interval. Single presses retain
    // at least 12 ms for release. Roll coordinates overlapping contacts.
    internal int LetterHold(int gap,KeyStroke? key,KeyStroke? next,bool exact,bool recovered){
        bool plain=PreparedEntry(exact,recovered)&&MappedPair(key,next);
        return Math.Min(gap-12,plain?Paced(73,128):KeyHold());
    }
    // A lookup can share prepared letter contacts only when the whole
    // literal qualifies. A search intent alone also covers IDs and addresses.
    internal int EntryHold(string text,int gap,KeyStroke? key,KeyStroke? next,bool exact,bool recovered)=>
        !recovered&&QueryPhrase(text,exact)&&MappedPair(key,next)
            ?Math.Min(gap-12,Paced(73,128)):LetterHold(gap,key,next,exact,recovered);

    // A key is released before the next one starts, whatever the typing speed.
    internal int CharacterHold(int gap)=>Math.Min(Paced(24,82),gap*2/3);
    internal int ModifierLead()=>Paced(22,70);
    internal int ModifierLag()=>Between(8,26);
    internal int Grip()=>Behavior is {} state?
        Paced(70+(int)(18*state.Style.Precision),state.Careful?190:165):Between(70,190);
    // Orientation is longest for the first press and brief when presses follow each other.
    internal int BeforeClick(){
        Enter(Rhythm.Orient);
        // A person looks at the control before pressing it.
        if(Behavior is {Careful:true}or{Priority:WorkPriority.Precise})return Paced(200,480);
        if(Routine)return run==0?Paced(140,340):Paced(100,250);
        return run==0?Paced(60,210):Paced(40,130);
    }

    // SCROLLING. The amount is always the one requested. Only its grouping varies.
    internal int BeforeScroll(){Enter(Rhythm.Scroll);return run==0?Paced(120,480):Paced(60,240);}
    internal WheelTick[] Scroll(int amount)
    {
        int left=Math.Abs(amount),direction=Math.Sign(amount);
        var ticks=new List<WheelTick>(left);
        // One finger speed for the whole gesture, drifting a little between bursts.
        double care=Behavior==null?1:1+.035*Behavior.Effort+(Behavior.Careful?.07:0);
        double finger=Math.Clamp(Normal(82,15)*Math.Exp(tempo)*care,48,140);
        bool glanced=left<7;
        bool adjusting=Behavior?.Reversing(direction)==true;
        if(adjusting)finger=Math.Min(140,finger*1.2);
        while(left>0){
            int size=Math.Min(left,left<=2?left:Unit()<.2?Between(1,2):Between(2,5));
            if(adjusting&&ticks.Count==0&&left>3)size=Math.Min(size,2);
            // Do not leave a lone last tick after a pause unless it was asked for.
            if(left-size==1&&size<5)size++;
            for(int i=0;i<size;i++){
                int pause=0;
                if(ticks.Count>0){
                    if(i==0){
                        // Long scrolls include one glance at the passing content.
                        bool glance=!glanced&&(ticks.Count>=3||left<=3);
                        glanced|=glance;
                        pause=glance?Paced(360,820):Paced(170,430);
                    }else{
                        // The finger slows towards the end of each stroke of the wheel.
                        double slowing=1+.35*i/size;
                        pause=(int)Math.Clamp(finger*slowing*Math.Exp(Normal(0,.12)),42,210);
                    }
                }
                ticks.Add(new(direction,pause,i==0));
            }
            left-=size;
            finger=Math.Clamp(finger*Math.Exp(Normal(0,.1)),48,140);
        }
        return [..ticks];
    }
    // How far one reading step goes: most of the view, always leaving some overlap.
    internal int ReadingTicks(double viewHeight,double tickHeight){
        if(tickHeight<=0)return 5;
        double share=.66+Unit()*.2;
        if(Behavior is {} state){
            if(state.Careful||state.Intent is AttentionTask.Compare or AttentionTask.Study)
                share=Math.Max(.55,share-.06-.06*state.Style.Patience);
            else if(state.Intent==AttentionTask.Locate)share=Math.Min(.88,share+.04);
        }
        return Math.Clamp((int)Math.Floor(viewHeight*share/tickHeight),1,7);
    }
    internal Point ReadingPoint(Size image)=>new(image.Width*Between(30,60)/100,image.Height*Between(46,72)/100);

    // PAUSES AFTER AN ACTION. next is null when a fresh observation follows. Reading that
    // observation has its own time, so only the screen's settling time is kept here.
    internal int AfterAction(VisualAction action,VisualAction? next=null)
    {
        // Finding the next control, or moving between keyboard and mouse, takes a moment.
        if(Behavior!=null&&next!=null)return (action.Op,next.Op) switch{
            ("click","click")=>Paced(300,750),
            ("type","click")=>Paced(400,900),
            ("click","type")=>Paced(250,600),
            ("type",_)=>Paced(250,650),
            _=>Paced(220,580)
        };
        if(next==null)return action.Op switch{
            "scroll"=>Paced(320,700),
            "key"=>Paced(150,340),
            "type"=>Paced(130,300),
            _=>Paced(120,320)
        };
        return (action.Op,next.Op) switch{
            ("key","type")=>Paced(130,340),
            ("type","key")=>Paced(140,420),
            ("click","type")=>Paced(130,380),
            ("key","key")=>Paced(130,320),
            ("type",_)=>Paced(160,500),
            _=>Paced(120,420)
        };
    }

    // TYPING
    // Count only the remaining lookahead. No word, keystroke or text survives an entry.
    int? preparedLetters;
    internal int TypeStart()
    {
        preparedLetters=null;
        bool aimed=Rhythm==Rhythm.Orient&&Recent;
        Enter(Rhythm.Entry);
        if(Behavior is {} state){
            if(state.Careful||state.Intent==AttentionTask.Edit)return Paced(255,670);
            if(state.Intent==AttentionTask.Compose&&run==0)return Paced(350,890);
            if(state.Intent==AttentionTask.Transcribe&&aimed)return Paced(160,365);
        }
        return run>0?Paced(90,320):aimed?Paced(160,520):Paced(220,900);
    }
    // Speed drifts through a line instead of being drawn afresh for each key.
    double Key(double normal,double spread,double variation=.13)
    {
        fluency=Math.Clamp(.72*fluency+Normal(0,spread),-.5,.5);
        // Base cadence for fluent keyboard entry. Word and sentence planning,
        // key coordination and delivery checks contribute additional time.
        const double intervalScale=.76;
        return intervalScale*(Behavior?.RoutineScale??1)*normal*Math.Exp(tempo*.8+fluency+Normal(0,variation));
    }
    // Only ordinary, initially empty fields with exact final readback may
    // start verification immediately at release. The normal transition to
    // the next action still follows. Never apply this to an interior key.
    internal int ReleaseDelay(int remaining,bool lastKey,bool exactField)=>
        lastKey&&exactField&&Behavior is {Careful:false,Intent:AttentionTask.Transcribe or AttentionTask.Compose}
            ?0:remaining;

    // A short, already planned multiword lookup can be prepared in groups.
    // Do not transfer this to identifiers, navigation, recovery or precise edits.
    internal bool QueryPhrase(string text,bool exactField) =>
        exactField&&Behavior is {Intent:AttentionTask.Locate,Careful:false,Rethink:false,Priority:not WorkPriority.Precise}&&
        text.Length is >=3 and <=64&&text[0]!=' '&&text[^1]!=' '&&
        text.Contains(' ')&&!text.Contains("  ")&&text.All(c=>c==' '||char.IsLetter(c));

    // A small bilingual timing heuristic, not a language detector. Match whole
    // tokens only. Never retain the tokens or look beyond the adjacent words.
    static bool Link(ReadOnlySpan<char> token)=>token is
        "a" or "o" or "as" or "os" or "um" or "uma" or "de" or "do" or "da" or "das" or "dos" or
        "e" or "em" or "na" or "no" or "nas" or "nos" or "ao" or "aos" or "com" or "por" or "para" or
        "an" or "the" or "in" or "on" or "at" or "of" or "to" or "for" or "by" or "and" or "with";

    // The space is a separate, verified keystroke. A short function word
    // can let us launch the next word within the existing preparation budget.
    static double JoinScale(string text,int index,int size,SessionBehavior plan){
        if(plan.Intent is not (AttentionTask.Transcribe or AttentionTask.Compose)||plan.Rethink)
            return 1;
        int end=index+size;
        if(end<text.Length&&text[end]!=' ')return 1;
        int start=index-1;
        while(start>0&&index-1-start<10&&char.IsAsciiLetterLower(text[start-1]))start--;
        if(start==index-1||start>0&&text[start-1]!=' ')return 1;
        var right=text.AsSpan(index,size);
        foreach(char c in right)if(!char.IsAsciiLetterLower(c))return 1;
        bool leaving=Link(text.AsSpan(start,index-1-start)),entering=Link(right);
        if(!leaving&&!entering)return 1;
        // Prefer a close link to the following word. Ease the adjustment
        // for drafting, precise requests, deliberate styles and high load.
        double gain=leaving?(entering?.24:.20):.12;
        double amount=(1-.25*plan.Style.Patience)*(1-.15*plan.Load);
        if(plan.Intent==AttentionTask.Compose)amount*=.72;
        if(plan.Priority==WorkPriority.Precise)amount*=.75;
        return 1-gain*amount;
    }

    // An ordinary word boundary can lie inside an already prepared group.
    // First account for the opening word. Later groups start where the old
    // one ran out, or at an explicit break. Keep long words indivisible.
    double WordTransition(string text,int index,int size,SessionBehavior plan,double gap,int effort,bool plainSpace,ref int? preparedLetters){
        bool drafting=plan.Intent==AttentionTask.Compose;
        int Capacity()=>(drafting?10:15)+(effort-9)/2-(int)(3*plan.Style.Precision)-plan.Load;
        if(preparedLetters==null){
            int start=index-1;
            while(start>0&&index-start<=24&&char.IsLetter(text[start-1]))start--;
            preparedLetters=Capacity()-(index-1-start);
        }
        // Weight a short connector lightly so it often joins its neighbour.
        int cost=size<=3?1:size;
        bool renew=preparedLetters<cost;
        if(renew)preparedLetters=Capacity();
        preparedLetters=Math.Max(0,preparedLetters.Value-cost);
        double ease=.80+.4*plan.Style.Patience;
        if(renew)
            return gap+(drafting?1.3:1)*ease*(38+effort*Math.Max(1,size-3));
        if(plainSpace)gap*=JoinScale(text,index,size,plan);
        double within=gap*(drafting?.73:.79)+Math.Max(0,size-4)*effort*.24;
        // Meet the ordinary curve smoothly. A hard clamp made fast groups
        // hit the same minimum at several successive spaces.
        const double floor=60/1.1,width=21;
        return within>=floor+width?within:floor+width*Math.Exp((within-floor-width)/width);
    }
    // The letter model keeps the relative timing of keys and words. A live
    // session then types at an everyday speed instead of a practised typist's.
    int Everyday(int gap,string text,int index)
    {
        if(Behavior is not {} state||gap<=0)return gap;
        double scale=SessionBehavior.TypingPace*Mood(text,index,out int hesitation);
        int floor=index>0&&index<text.Length&&text[index-1]==' '?60:KeyCoordination.MinimumGap;
        return Math.Max(Math.Min(gap,floor),(int)Math.Round(gap*scale))+(state.Rethink?0:hesitation);
    }
    // Letters left until the next typing slip. Each distance is drawn afresh, and so is
    // the carelessness behind it: two slips may come close together, or none for pages.
    int slipIn=-1;
    void DrawSlip()=>slipIn=1+(int)(-Math.Log(Math.Max(1e-9,1-mood.NextDouble()))*14*Math.Pow(10,mood.NextDouble()));
    internal bool SlipDue(){
        if(slipIn<0)DrawSlip();
        if(slipIn>0)slipIn--;
        return slipIn==0;
    }
    internal void Slipped()=>DrawSlip();
    // People type in spurts. Each word gets its own speed, related to the last one,
    // and now and then the hands stop to think or to look for a key. The draws
    // depend only on positions in the text and no word is kept.
    double spurt;
    double Mood(string text,int index,out int hesitation)
    {
        hesitation=0;
        bool inside=index>0&&index<text.Length;
        double shift=Math.Sqrt(-2*Math.Log(Math.Max(1e-12,mood.NextDouble())))*Math.Cos(2*Math.PI*mood.NextDouble());
        double chance=mood.NextDouble(),length=mood.NextDouble();
        if(!inside)return 1;
        char c=text[index],previous=text[index-1];
        if(index==1||char.IsWhiteSpace(previous)){
            spurt=Math.Clamp(.45*spurt+.30*shift,-.50,.60);
            if(index>1&&chance<.13)hesitation=(int)(320+700*length*length);
        }else if(chance<.014)hesitation=(int)(180+320*length);
        // Digits, capitals and signs are further from the fingers' resting place.
        double reach=char.IsLetter(c)&&!char.IsUpper(c)||c==' '?1:1.3;
        return Math.Exp(spurt)*reach;
    }

    // Time mapped letters or a separate space after an observed prefix. A planned
    // second contact can share timing, but Roll still checks its own prefix
    // before dispatch. This does not enable empty-field delivery shortcuts.
    internal (int Gap,int Hold)? InsertionTiming(Desktop.InlineInsertion? insertion,string text,
        int start,KeyStroke? current,KeyStroke? next,bool second=false){
        if(insertion==null||Behavior is not {} state)return null;
        if(!second&&current is {Key:32,Scan:57,Held.Length:0,Extended:false}&&
           insertion.WordBoundary(text,start,state)){
            // The space still gets its own press, release and caret check.
            // Spend preparation time when the next word exhausts the group.
            int begin=start+1,size=0;
            while(size<12&&begin+size<text.Length&&text[begin+size]!=' ')size++;
            double delay=WordTransition(text,begin,size,state,Key(126,.15)*1.18,
                Between(9,21),true,ref insertion.PreparedLetters);
            int pause=Everyday((int)Math.Clamp(delay*1.1,60,820),text,begin);
            return (pause,EntryHold(text,pause,current,null,false,false));
        }
        if(!MappedPair(current,next))return null;
        bool busy=insertion.BusyTiming(text,start,state);
        if(!insertion.Coordinated(text,start,state)&&
           (!busy||second||!char.IsAsciiLetterLower(text[start])||!char.IsAsciiLetterLower(text[start+1])))return null;
        int index=start+(second?2:1);
        if(index>=text.Length||!char.IsAsciiLetterLower(text[index]))return null;
        int gap=Everyday(LetterInterval(text,index,false,current,next,false,true,busy),text,index);
        return (gap,Math.Min(gap-12,Paced(73,128)));
    }

    internal int CharacterGap(string text,int index,bool recovered=false,KeyStroke? from=null,KeyStroke? to=null,bool exactField=false)=>
        Everyday(LetterInterval(text,index,recovered,from,to,exactField,false),text,index);
    int LetterInterval(string text,int index,bool recovered,KeyStroke? from,KeyStroke? to,bool exactField,bool insertion,bool busy=false)
    {
        if(index<=0)return 0;
        if(index>=text.Length)return Paced(130,420);
        char c=text[index],previous=text[index-1];
        if((previous!=' '&&!char.IsLetter(previous))||(c!=' '&&!char.IsLetter(c))||
           (previous==' '&&c==' ')||recovered||!exactField||Behavior is {Careful:true})preparedLetters=null;
        // Keep the slow session drift and let consecutive finger movements
        // vary within a word. Only use this profile for mapped plain pairs.
        bool prepared=PreparedEntry(exactField,recovered);
        bool lookup=!recovered&&QueryPhrase(text,exactField);
        bool pair=(prepared||lookup||insertion)&&char.IsAsciiLetterLower(previous)&&char.IsAsciiLetterLower(c)&&MappedPair(from,to);
        double gap=Key(126,.15,pair?.365:.13);
        bool cautious=!insertion&&Behavior is {Careful:true} session&&!(recovered&&session.CanResumeRhythm);
        if(!cautious&&Behavior is {} fluent&&(fluent.Intent is AttentionTask.Transcribe or AttentionTask.Compose||lookup&&pair)&&
           char.IsLetter(previous)&&char.IsLetter(c)){
            // The first pair launches a word. Contiguous letters can then flow
            // faster. Keep the existing session tempo and physical key constraints.
            bool inRun=index>1&&char.IsLetter(text[index-2]);
            // A word starts with a new hand position. Leave the faster rate
            // for an established run. A repeated key has to be released first.
            double speed=fluent.Careful?(inRun?.68:.80):(inRun?.70:.88);
            if(pair){
                speed=inRun?1.04:1.19;
                // Keep short, already formulated queries brisk inside a word.
                if(lookup&&c!=previous)speed-=inRun?.085:.10;
                // Physical effort already increases with load in KeyCoordination.
                if(insertion&&fluent.Intent==AttentionTask.Transcribe&&(fluent.Load<4||busy)&&c!=previous)speed-=.035;
                if(c==previous)speed+=.12;
            }
            gap*=speed+.07*fluent.Style.Precision;
        }
        if(Behavior is {} state){
            // A new word needs more preparation when composing than copying.
            if(char.IsWhiteSpace(previous)){
                int end=index;
                while(end<text.Length&&end-index<12&&!char.IsWhiteSpace(text[end]))end++;
                double preparation=1+.025*Math.Max(0,end-index-4);
                gap*=state.Intent switch{
                    AttentionTask.Compose=>1.35*preparation,AttentionTask.Transcribe=>.95,
                    AttentionTask.Edit=>1.10, _=>1
                };
            }
            if(cautious)gap*=1.12;
        }
        if(c is '\n' or '\t'||previous is '\n' or '\t')return (int)Math.Clamp(gap*3.2,240,900);
        if(char.IsWhiteSpace(previous)){
            bool sentence=index>1&&text[index-2] is '.' or '!' or '?';
            // A sentence or clause break always keeps its planning pause.
            if(sentence)gap=gap*1.5+Between(120,380);
            else if(!cautious&&Behavior is {} plan&&(plan.Intent is AttentionTask.Transcribe or AttentionTask.Compose||
                    lookup)){
                // Allocate preparation to language boundaries. Keep short
                // connectors together, allow a longer look after a clause.
                int size=0;
                while(size<10&&index+size<text.Length&&char.IsLetter(text[index+size]))size++;
                if(size>0&&index>1&&!char.IsWhiteSpace(text[index-2])){
                    bool clause=text[index-2] is ',' or ';' or ':' or '—';
                    if(exactField&&!recovered&&!plan.Careful&&previous==' '&&char.IsLetter(text[index-2])){
                        // The next word includes a launch. Drafting already has
                        // extra preparation above. Keep its longer planning cost.
                        if(prepared)gap*=plan.Intent==AttentionTask.Transcribe?1.34:1.21;
                        gap=WordTransition(text,index,size,plan,gap,Between(9,21),
                            from is {Key:32,Scan:57,Held.Length:0,Extended:false},ref preparedLetters);
                    }else{
                        preparedLetters=null;
                        double load=plan.Intent==AttentionTask.Compose?1.3:1;
                        double ease=.80+.4*plan.Style.Patience;
                        gap+=load*ease*(clause?Between(85,180):Math.Max(0,size-2)*Between(9,21));
                    }
                }
            }else if(Unit()<.1)gap+=Between(110,360);
            return (int)Math.Clamp(gap*1.1,60,820);
        }
        // A plain inter-word space can follow a fluent letter at the word
        // launch tempo. Preparation for the next word stays after the space.
        // Keep punctuation, trailing blanks, controls and corrections separate.
        if(exactField&&!recovered&&c==' '&&index+1<text.Length&&
           char.IsAsciiLetterLower(previous)&&char.IsAsciiLetterLower(text[index+1])&&
           from is {Held.Length:0,Extended:false}&&KeyCoordination.Place(from.Scan)!=null&&
           Behavior is {Careful:false,Intent:AttentionTask.Transcribe or AttentionTask.Compose} entry)
            return (int)Math.Clamp(gap*(.88+.07*entry.Style.Precision),KeyCoordination.MinimumGap,450);
        if(char.IsWhiteSpace(c))gap*=1.05;
        else if(char.IsPunctuation(c)||char.IsPunctuation(previous))gap*=1.35;
        else if(c==previous&&!(lookup&&pair)&&!(Behavior is {Careful:false,Intent:AttentionTask.Transcribe or AttentionTask.Compose}&&
            from!=null&&to!=null&&from.Scan==to.Scan&&KeyCoordination.Place(from.Scan)!=null))gap*=.85;
        if(from!=null&&to!=null&&Behavior is {} motor){
            // Keep fractional timing until the physical effort adjustment on
            // plain, mapped letters. Unknown keys retain the general bounds.
            bool mapped=insertion||lookup&&pair||(!motor.Careful&&
                motor.Intent is (AttentionTask.Transcribe or AttentionTask.Compose)&&MappedPair(from,to));
            if(mapped&&(exactField||insertion)&&!recovered&&!motor.Rethink)
                gap*=LetterPairs.Factor(previous,c);
            // Within a prepared query an awkward pair should cost less
            // than planning a whole new word. Ease only the long tail.
            if((lookup||busy||insertion&&motor.Intent==AttentionTask.Transcribe&&motor.Load<4)&&pair&&gap>175)gap=175+65*(1-Math.Exp((175-gap)/65));
            return KeyCoordination.Gap(mapped?Math.Min(gap,450):(int)Math.Clamp(gap,45,450),from.Scan,to.Scan,motor,lookup&&pair,insertion);
        }
        return (int)Math.Clamp(gap,45,450);
    }
    internal int AddressCharacterGap(string text,int index)
    {
        if(index<=0)return 0;
        if(index>=text.Length)return Paced(160,520);
        char c=text[index],previous=text[index-1];
        double gap=Key(106,.13);
        if(c is '/' or '.' or ':' or '-' or '_')gap*=1.35;
        else if(previous is '/' or '.' or ':' or '-' or '_'){
            gap*=1.35;
            if(Unit()<.1)gap+=Between(120,380);
        }
        return Everyday((int)Math.Clamp(gap,40,560),text,index);
    }
    // Reading happens concurrently with inference. It never fabricates mouse
    // movement or scrolls merely to appear busy.
    internal int ReadingMilliseconds(Frame frame)=>ReadingTimeForContent(Content(frame));
    internal int ReadingTimeForContent(double content)
    {
        // A live session gives a full page a few seconds and a nearly empty one a
        // glance. Inference overlaps this, so only the remainder is visible.
        bool live=Behavior!=null;
        double full=live?700+2500*content:300+2300*content;
        var seen=Rhythm;
        Enter(Rhythm.Verify);
        int baseline=seen switch{
            // Checking the effect of a click or an entry is a glance, not a read.
            Rhythm.Orient or Rhythm.Entry or Rhythm.Verify=>(int)(live?500+900*content:250+550*content),
            Rhythm.Scroll=>(int)(full*.7),
            _=>(int)full
        };
        // A major repaint or window switch deserves a new survey even if
        // the preceding hand action was just a click. Inference overlaps it.
        if(Behavior?.NeedsOrientation==true)baseline=Math.Max(baseline,(int)full);
        return Behavior?.Attention(baseline,content)??baseline;
    }
    // How full the page is, from 0 to 1: the share of small cells that show something.
    internal static double Content(Frame frame)
    {
        using var data=new MemoryStream(frame.Jpeg);
        using var image=new Bitmap(data);
        const int Wide=48,High=36;
        int filled=0;
        for(int row=0;row<High;row++)for(int column=0;column<Wide;column++){
            int low=765,high=0;
            for(int i=0;i<16;i++){
                // Leave out the window frame and the browser's own bar at the top.
                double x=.04+.92*(column+(i%4+.5)/4)/Wide,y=.13+.83*(row+(i/4+.5)/4)/High;
                var p=image.GetPixel((int)(x*image.Width),(int)(y*image.Height));
                int light=p.R+p.G+p.B;
                low=Math.Min(low,light);high=Math.Max(high,light);
            }
            if(high-low>120)filled++;
        }
        return Math.Clamp(filled/(Wide*High*.55),0,1);
    }
}
