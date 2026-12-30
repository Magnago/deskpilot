namespace DeskPilot;

// Dimensionless tuning parameters, not a physiological model. Work accrues
// only for dispatched actions. Rendering and inference never count as work.
// Brief gaps relax recent effort faster than accumulated effort.
internal sealed class SessionEffort
{
    double recent,sustained;
    long? last;
    internal double Level=>Math.Clamp(recent/18+sustained/90,0,2);
    internal int Band=>(int)Math.Round(Level,MidpointRounding.AwayFromZero);
    internal void Recover(long now){
        if(last is {} tick){
            double seconds=Math.Max(0,now-tick)/1000d;
            if(seconds>=60)recent=sustained=0;
            else{
                recent*=Math.Exp(-seconds/18);
                sustained*=Math.Exp(-seconds/210);
            }
        }
        last=now;
    }
    internal void Record(VisualAction action,long now){
        Recover(now);
        double units=action.Op switch{
            "type"=>1+Math.Min(96,action.Value?.Length??0)*.19,
            "scroll"=>.45+.22*Math.Min(10,Math.Abs((long)(action.Amount??0))),
            "key"=>.7,
            "drag"=>2.4,
            "doubleClick"=>1.45,
            "move"=>.3,
            "open" or "switch"=>.6,
            _=>1
        };
        recent=Math.Min(22,recent+units);
        sustained=Math.Min(110,sustained+units);
    }
}
