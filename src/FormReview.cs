namespace DeskPilot;

// A one-turn, read-only check of a prediction. Neither a successful press nor
// a change in pixels can authorize the result. The planner must inspect a new
// full view and explicitly verify it, then that view must still be current.
internal sealed record FormReview(WindowContext Owner,Frame Before,string Proposal,
    System.Windows.Rect Editor,System.Windows.Rect Button)
{
    internal static bool Passive(VisualAction[] plan)=>plan is [{Op:"verified" or "done" or "see" or "wait"}];

    internal static FormReview? AfterPress(Desktop.FormEntry? form,string? proposal,
        WindowContext settled,bool linked,bool protectedView)
    {
        if(form?.BeforePress is not {Host:null} before||proposal==null||linked||protectedView||
           settled!=form.Owner||before.Handle!=settled.Window||before.Pid!=settled.Pid)return null;
        return new(settled,before,proposal,form.Editor.Area,form.Button.Area);
    }

    bool SameSurface(WindowContext? active,Frame? view)=>active==Owner&&view is {Host:null}&&
        view.Handle==Owner.Window&&view.Pid==Owner.Pid&&view.Bounds==Before.Bounds&&
        view.ImageSize==Before.ImageSize;

    internal bool CanReview(WindowContext? active,Frame? view,byte[][] images,bool protectedView)=>
        !protectedView&&SameSurface(active,view)&&images.Length>0&&images[^1]==view!.Jpeg&&
        !InputPacing.EmptyViewport(view)&&(!Frame.Similar(Before.Jpeg,view.Jpeg,maxChanged:.02)||
            Notice(Before,view,Editor,Button));

    // A pale result panel can change a substantial part of the page without
    // crossing the general motion threshold. Require a contiguous tinted area
    // with several rows of new high-contrast detail away from both controls.
    // This only requests a read-only review. It never determines success.
    internal static bool Notice(Frame before,Frame view,System.Windows.Rect editor,System.Windows.Rect button){
        if(before.Bounds!=view.Bounds||before.ImageSize!=view.ImageSize||
           before.ImageSize.Width<160||before.ImageSize.Height<112||
           before.Jpeg.AsSpan().SequenceEqual(view.Jpeg))return false;
        using var source=new MemoryStream(before.Jpeg,false);
        using var result=new MemoryStream(view.Jpeg,false);
        using var a=new Bitmap(source);
        using var b=new Bitmap(result);
        if(a.Size!=before.ImageSize||b.Size!=a.Size)return false;
        const int columns=160,rows=112;
        int band=0,detailRows=0,pale=0,ink=0;
        for(int j=0;j<rows;j++){
            int y=(2*j+1)*a.Height/(2*rows);
            double sy=before.Bounds.Top+(y+.5)*before.Bounds.Height/a.Height;
            int left=-1,right=-1,detail=0,soft=0;
            for(int i=0;i<columns;i++){
                int x=(2*i+1)*a.Width/(2*columns);
                double sx=before.Bounds.Left+(x+.5)*before.Bounds.Width/a.Width;
                if(editor.Contains(sx,sy)||button.Contains(sx,sy))continue;
                var p=a.GetPixel(x,y);var q=b.GetPixel(x,y);
                int delta=Math.Abs(p.R-q.R)+Math.Abs(p.G-q.G)+Math.Abs(p.B-q.B);
                if(delta is >=36 and <=90)soft++;
                if(delta>180){
                    detail++;
                    if(left<0)left=i;
                    right=i;
                }
            }
            if(soft<columns/5){
                band=detailRows=pale=ink=0;
                continue;
            }
            band++;pale+=soft;
            if(right-left>=columns/10&&detail>=3){detailRows++;ink+=detail;}
            if(band>=7&&pale>=columns*rows/20&&detailRows>=2&&ink>=10)return true;
        }
        return false;
    }

    // The ordinary draft path also has to survive a repaint during the
    // model call. A second answer alone cannot certify a stale receipt.
    // The same window with a new caption: the result page replaced the form late.
    internal static bool Arrived(WindowContext owner,WindowContext? active)=>
        owner!=active&&Desktop.SameOwner(owner,active);
    internal static bool Current(WindowContext owner,WindowContext? active,Frame shown,Frame fresh,bool protectedView)=>
        !protectedView&&owner==active&&shown.Host==null&&fresh.Host==null&&
        shown.Handle==owner.Window&&shown.Pid==owner.Pid&&fresh.Handle==owner.Window&&fresh.Pid==owner.Pid&&
        shown.Bounds==fresh.Bounds&&shown.ImageSize==fresh.ImageSize&&
        shown.Jpeg.AsSpan().SequenceEqual(fresh.Jpeg);

    internal bool Confirm(WindowContext? active,Frame shown,Frame fresh,bool protectedView)=>
        SameSurface(active,shown)&&Current(Owner,active,shown,fresh,protectedView);
}
