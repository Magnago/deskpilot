namespace DeskPilot;

// Local timing evidence from one contiguous, top-to-bottom read. A scrollbar
// describes geometry, never proof that the requested content was inspected.
internal sealed record ReadingExtent(ReadingExtent.Position At,double Projected,int Samples,double Density,int Consistent,double LocalTotal)
{
    internal readonly record struct Position(WindowContext Owner,Rectangle Window,Desktop.Pane Pane,int Direction)
    {
        internal bool ContainsCell(int cell){
            if(cell is <0 or >=768)return false;
            return Pane.Bounds.Contains(new System.Windows.Rect(Window.Left+Window.Width*(cell%32)/32d,
                Window.Top+Window.Height*(cell/32)/24d,Window.Width/32d,Window.Height/24d));
        }
    }

    internal static bool Requested(string request,int statedWords)=>
        request.Length is >0 and <=4096&&
        (statedWords>0||InputRules.Has(request,
            @"^(?:please )?read (?:the |this )?(?:entire|complete|full|whole) (?:article|report|passage|document|paper|text|chapter|essay)|^(?:por favor[ ,]+)?leia (?:todo o|toda a) (?:artigo|relatório|texto|documento|capítulo|matéria)"))&&
        !InputRules.Has(request,@"only|skip|skim|excerpt|except|until|stop at|apenas|somente|exceto|pule|ignore|até|pare ao");

    internal static double Screens(Position from,Position to)=>
        (to.Pane.Percent-from.Pane.Percent)*(100-to.Pane.ViewSize)/(100*to.Pane.ViewSize);
    internal static bool Continuous(ReadingExtent? prior,Position? current){
        if(current is not {} pos)return false;
        var (owner,window,pane,direction)=pos;
        var bounds=pane.Bounds;
        if(owner.Window==0||owner.Pid==0||window.Width<=0||window.Height<=0||
           string.IsNullOrEmpty(pane.Id)||pane.Percent is not (>=0 and <=100)||
           pane.ViewSize is not (>=.1 and <=60)||!double.IsFinite(bounds.X+bounds.Y+bounds.Width+bounds.Height)||
           !bounds.Contains(window.Left+.3*window.Width,window.Top+.4*window.Height)||
           !bounds.Contains(window.Left+.7*window.Width,window.Top+.8*window.Height))return false;
        if(prior==null){
            if(pane.Percent!=0||direction!=0)return false;
        }else{
            var previous=prior.At.Pane;
            if(direction!=-1||owner!=prior.At.Owner||window!=prior.At.Window||pane.Id!=previous.Id||
               bounds!=previous.Bounds||pane.ViewSize!=previous.ViewSize||pane.Percent<=previous.Percent)return false;
            if(Screens(prior.At,pos)>1.001)return false;
        }
        return true;
    }
    internal static ReadingExtent? Advance(ReadingExtent? prior,Position? current,int known,int added){
        if(added<15||known<0||known!=0&&prior==null||!Continuous(prior,current))return null;
        var pos=current!.Value;
        var pane=pos.Pane;
        double visible=pane.ViewSize+(100-pane.ViewSize)*pane.Percent/100;
        double projected=(known+added)*100d/visible;
        double delta=prior==null?visible:(pane.Percent-prior.At.Pane.Percent)*(100-pane.ViewSize)/100;
        double density=added/delta;
        bool similar=prior!=null&&Math.Abs(prior.Density-density)<density*.10;
        int run=similar?prior!.Consistent+1:1;
        if(similar)density=(density+prior!.Density)*.5;
        double local=known+added+(100-visible)*density;
        return new(pos,projected,1+(prior?.Samples??0),density,run,local);
    }

    // Require two consistent projections beyond the opening view. Keep an
    // explicit length when close, or when the pane might include other work.
    internal int? Adjusted(ReadingExtent? prior,int stated){
        if(prior==null||Samples<3||At.Pane.Percent<15||Projected is <40 or >18000||
           Math.Abs(Projected-prior.Projected)>.05*Projected)return null;
        // Repeatedly denser or lighter passages can make the opening
        // unrepresentative. Avoid extrapolating one isolated illustration.
        double estimate=Consistent>=3&&Math.Abs(LocalTotal-Projected)>.05*Projected?LocalTotal:Projected;
        if(stated>0){
            // Give the author's count priority through the first half.
            // A report can have a dense appendix after a sparse opening.
            double mismatch=Math.Abs(estimate-stated)/stated;
            if(At.Pane.Percent<50||mismatch is <.08 or >.30||
               (estimate-stated)*(prior.Projected-stated)<=0)return null;
        }
        return estimate is >=40 and <=18000?(int)Math.Round(estimate):null;
    }
}
