using DeskPilot;

// Replayed edge geometry, no window reads or pointer input.
internal static class GripChecks
{
    internal static int Geometry(){
        int cases=0,failed=0;
        var original=new Rectangle(-860,-100,680,520);
        void Trial(bool should,Point down,Point to,Rectangle current,string reason){
            bool got=Desktop.TracksGrip(original,current,down,to,20);
            cases++;
            if(should!=got){
                failed++;
                Console.WriteLine($"FAIL {reason} {down} to {to}, expected {should}, got {got}");
            }
        }
        foreach(int x in new[]{-1,0,1})foreach(int y in new[]{-1,0,1}){
            if(x==0&&y==0)continue;
            var p=new Point(x switch{-1=>original.Left+5,1=>original.Right-5,_=>original.Left+160},
                            y switch{-1=>original.Top+5,1=>original.Bottom-5,_=>original.Top+160});
            var to=new Point(p.X+(x==0?13:-42*x),p.Y+(y==0?11:-40*y));
            Rectangle Changed(int dx,int dy)=>Rectangle.FromLTRB(original.Left+(x<0?dx:0),original.Top+(y<0?dy:0),
                original.Right-(x>0?dx:0),original.Bottom-(y>0?dy:0));
            Trial(true,p,to,Changed(42,40),"completed");
            Trial(false,p,to,original,"stale");
            Trial(false,p,to,Changed(21,20),"lagged");
            Trial(false,p,to,Changed(-42,-40),"opposite");
            if(x!=0&&y!=0){
                Trial(false,p,to,Changed(42,0),"missing vertical edge");
                Trial(false,p,to,Changed(0,40),"missing horizontal edge");
            }
        }
        Trial(false,new(-520,125),new(-550,160),original,"interior");
        Console.WriteLine($"Geometry {cases-failed}/{cases}");
        return failed==0?0:1;
    }
}
