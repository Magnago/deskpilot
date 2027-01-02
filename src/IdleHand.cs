namespace DeskPilot;

// A hand resting on a mouse is never perfectly still. While Human reads a page or waits
// for the next decision, the pointer drifts a little over plain parts of the page.
// It stops at once, and for good, when the pointer is not where it was left.
internal sealed class IdleHand(Point start,Rectangle area,Func<Point> at,Func<Point,bool> place,
    Func<Point,Task<bool>> plain,int seed,Func<int,CancellationToken,Task>? delay=null)
{
    readonly object gate=new();
    readonly Random random=new(seed);
    readonly Func<int,CancellationToken,Task> delay=delay??Task.Delay;
    readonly CancellationTokenSource life=new();
    bool stopped;
    internal Point Position{get;private set;}=start;
    internal int Moves{get;private set;}
    // After this returns no further position is ever set.
    internal Point Stop(){
        lock(gate)stopped=true;
        life.Cancel();
        return Position;
    }
    bool Step(Point p){
        lock(gate){
            if(stopped)return false;
            if(at()!=Position||!place(p)){stopped=true;return false;}
            Position=p;
            return true;
        }
    }
    internal async Task Run(){
        var token=life.Token;
        try{
            await delay(random.Next(350,1100),token);
            // Over a link or button even a small move changes its look. Stay there.
            if(!await plain(Position))return;
            while(!stopped){
                var from=Position;
                Point? goal=null;
                for(int i=0;i<4&&goal==null&&!stopped;i++){
                    double far=random.NextDouble()<.3?random.Next(60,150):random.Next(8,48);
                    double turn=random.NextDouble()*2*Math.PI;
                    // Eyes and hand travel more along a line than across it.
                    var p=new Point(from.X+(int)Math.Round(Math.Cos(turn)*far),from.Y+(int)Math.Round(Math.Sin(turn)*far*.55));
                    if(area.Contains(p)&&p!=from&&await plain(p))goal=p;
                }
                if(goal is {} to){
                    double dx=to.X-from.X,dy=to.Y-from.Y,length=Math.Max(1,double.Hypot(dx,dy));
                    double ms=170+length*random.Next(35,75)/10d,bow=length*(random.NextDouble()-.5)*.55,phase=random.NextDouble()*6;
                    int steps=Math.Max(4,(int)(ms/14));
                    for(int k=1;k<=steps;k++){
                        double t=k/(double)steps,s=t*t*(3-2*t),side=Math.Sin(Math.PI*t)*(bow+.7*Math.Sin(9*t+phase));
                        var p=k==steps?to:new Point((int)Math.Round(from.X+dx*s-dy/length*side),(int)Math.Round(from.Y+dy*s+dx/length*side));
                        if(p!=Position&&!Step(p))return;
                        await delay(14,token);
                    }
                    Moves++;
                }
                // Mostly short rests, sometimes the hand lies still for a while.
                await delay(random.NextDouble()<.3?random.Next(1300,2600):random.Next(250,1000),token);
            }
        }catch(OperationCanceledException){}
        catch(Exception e)when(e is Reobserve or Handoff or InteractionChangedException or OperatorIntervention or TimeoutException or InvalidOperationException or StaleCapture or System.ComponentModel.Win32Exception){
            // Only decoration. The ordinary checks decide what the task does next.
        }
    }
}

internal sealed partial class Desktop{
    internal IdleHand? Rest(WindowContext owner,Frame frame,Point pointer){
        if(human?.Behavior is not {Careful:false}||link!=null||SharedMouse.At!=pointer||Cursor.Position!=pointer)return null;
        var display=Screen.AllScreens.Select(s=>s.Bounds).FirstOrDefault(b=>b.Contains(pointer));
        var area=Rectangle.Intersect(display,Rectangle.Inflate(frame.Bounds,-40,-40));
        if(!area.Contains(pointer))return null;
        return new(pointer,area,()=>SharedMouse.At,p=>{
            if(stop.IsCancellationRequested||!InFront(owner.Window)||GetAsyncKeyState(1)<0||GetAsyncKeyState(2)<0)return false;
            if(SharedMouse.Live is {} shared){if(!shared.Drift(p))return false;}
            else Cursor.Position=p;
            Placed=p;
            return true;
        },async p=>{
            if(!Hits(owner.Window,p))return false;
            var under=await Target(owner,p);
            return under is {Link:false,Button:false,DragItem:false,Sensitive:false};
        },human.Between(0,int.MaxValue-1));
    }
}
