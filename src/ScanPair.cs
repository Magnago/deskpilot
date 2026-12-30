namespace DeskPilot;

// One intermediate observation inside one bounded comparison scroll. Both
// parts share the original direction and count. No input survives the call.
internal sealed class ScanPair(WindowContext owner,Frame start)
{
    internal const string Offer="For a comparison target clearly more than one screen away, set readAhead:true on a single scroll with the full intended amount. The executor can show two consecutive views within that amount. Omit for nearby rows, precise positioning, reversals or uncertainty. With pairedViews only the last image is current. Never infer unseen rows.";
    internal const string Coverage="Before finishing a comparison, check that each target entry has been visible in full at least once. If a short target card or row is clipped at the current edge, use one small scroll to bring the rest into view even when its heading is readable. Do not revisit complete entries, chase oversized items or scroll past a requested stop.";
    // This observation describes only the sampled reading surface. Never
    // change the sign or amount of a planned action based on the hint.
    internal static string? Edge(Rectangle window,Desktop.Pane? first,Desktop.Pane? second){
        if(first is not {} pane||second!=pane||string.IsNullOrEmpty(pane.Id)||
           pane.ViewSize is not (>0 and <100)||window.Width<1||window.Height<1)return null;
        var b=pane.Bounds;
        if(!double.IsFinite(b.Width)||!double.IsFinite(b.Height)||
           !b.Contains(window.Left+.3*window.Width,window.Top+.45*window.Height)||
           !b.Contains(window.Left+.7*window.Width,window.Top+.75*window.Height))return null;
        return pane.Percent switch{
            100=>"The central reading pane is at the BOTTOM. To see earlier content here scroll UP (positive amount). Down cannot advance.",
            0=>"The central reading pane is at the TOP. To see later content here scroll DOWN (negative amount). Up cannot advance.",
            _=>null
        };
    }
    internal static bool Eligible(string goal,bool blocked)=>!blocked&&
        SessionBehavior.Classify(goal)==AttentionTask.Compare&&SessionBehavior.ReadingGesture(AttentionTask.Compare,goal)&&
        !InputRules.NoScreen(goal)&&!InputRules.Observe(goal)&&
        !InputRules.Has(goal,@"exactly|exatamente|stop at|stop when|pare ao|pare quando|one (?:step|screen|page)|uma (?:tela|página)|do not scroll|sem rolar|não role|don't scroll");
    Frame? middle;
    bool used;
    internal int FirstTicks{get;private set;}
    bool Matches(Frame frame)=>frame.Host==null&&start.Host==null&&owner.Window==frame.Handle&&owner.Pid==frame.Pid&&
        start.Handle==frame.Handle&&start.Pid==frame.Pid&&start.Bounds==frame.Bounds&&start.ImageSize==frame.ImageSize;

    internal async Task<bool> Observe(Desktop.Pane expected,int sent,Func<Task<Frame>> capture,
        Func<Task<Desktop.Pane?>> sample,Func<bool> ready,CancellationToken stop){
        bool Safe(){
            stop.ThrowIfCancellationRequested();
            return ready();
        }
        if(used||sent<=0||!Safe())return false;
        used=true;
        var first=await capture();
        if(!Safe()||!Matches(first)||InputPacing.EmptyViewport(first)||
           Frame.Similar(start.Jpeg,first.Jpeg,maxChanged:.008))return false;
        if(await sample()!=expected||!Safe())return false;
        var fresh=await capture();
        if(!Safe()||!Matches(fresh)||!ResultReview.SameFrame(first,fresh))return false;
        if(await sample()!=expected||!Safe())return false;
        middle=fresh;
        FirstTicks=sent;
        return true;
    }

    // Sparse lists can have an empty centre. For a previously verified
    // history frame only, look for multiple separated lines of changed ink.
    // This fallback never permits another wheel event or approves an edit.
    internal static bool SparseRows(Frame previous,Frame current){
        if(previous.ImageSize!=current.ImageSize)return false;
        using var oldStream=new MemoryStream(previous.Jpeg);
        using var newStream=new MemoryStream(current.Jpeg);
        using var a=new Bitmap(oldStream);
        using var b=new Bitmap(newStream);
        if(a.Size!=b.Size||b.Width<160||b.Height<150)return false;
        int stride=Math.Clamp(b.Width/420,1,4);
        int gap=Math.Max(12,b.Height/13);
        int count=0,last=-gap;
        for(int y=b.Height/5;y<b.Height*19/20;y+=Math.Max(2,b.Height/165)){
            if(y-last<gap)continue;
            int edges=0,changed=0;
            var prior=b.GetPixel(b.Width/40,y);
            for(int x=b.Width/40+stride;x<b.Width*39/40;x+=stride){
                var p=b.GetPixel(x,y);
                if(Math.Abs(prior.R-p.R)+Math.Abs(prior.G-p.G)+Math.Abs(prior.B-p.B)>180){
                    edges++;
                    var q=a.GetPixel(x,y);
                    if(Math.Abs(q.R-p.R)+Math.Abs(q.G-p.G)+Math.Abs(q.B-p.B)>150)changed++;
                }
                prior=p;
                if(edges>=10&&changed>=5){
                    if(++count==3)return true;
                    last=y;
                    break;
                }
            }
        }
        return false;
    }

    // This is only evidence for the immediately following observation.
    internal Frame? Take(WindowContext? current,Frame last,bool blocked){
        var saved=middle;
        middle=null;
        return !blocked&&saved!=null&&current==owner&&Matches(last)&&
            !Frame.Similar(saved.Jpeg,last.Jpeg,maxChanged:.008)&&
            (!InputPacing.EmptyViewport(last)||SparseRows(saved,last))?saved:null;
    }
}
