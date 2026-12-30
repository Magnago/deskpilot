using DeskPilot;

static class LandingChecks
{
    internal static void Run(){
        var owner=new WindowContext(11,7,1,42,null);
        var p=new Point(205,110);
        var from=new Point(100,70);
        var editor=new Desktop.Field(true,false,false,false,1,new(120,90,170,40),"f",false,PlainEdit:true);
        var button=editor with{Edit=false,Whole=true,PlainEdit=false,Button=true};
        var landed=new Desktop.ApproachResult(owner,p,editor,p,3000);
        Checks.Check(landed.ArrivalFor(owner,p,p,editor with{})==3000,"matching streamed landing can include time at rest");
        Checks.Check(landed.ArrivalFor(owner with{TitleStamp=43},p,p,editor)==null&&
            landed.ArrivalFor(owner,from,p,editor)==null&&landed.ArrivalFor(owner,p,from,editor)==null&&
            (landed with{Position=from}).ArrivalFor(owner,p,p,editor)==null,"changed owner, corrected path or different landing cannot inherit time");
        Checks.Check((landed with{Target=button}).ArrivalFor(owner,p,p,button)==null&&
            (landed with{Target=null}).ArrivalFor(owner,p,p,editor)==null,"button prefetch and unbound move are not a verified arrival");
        foreach(var change in new[]{editor with{Identity=4},editor with{RuntimeId="b"},editor with{Area=new(121,90,170,40)},
            editor with{PlainEdit=false},editor with{Sensitive=true},editor with{Edit=false}}){
            Checks.Check(!Desktop.VerifiedLanding(editor,change)&&landed.ArrivalFor(owner,p,p,change)==null,
                "changed identity, bounds, sensitivity or control type loses landing time");
        }
        foreach(var unknown in new[]{editor with{RuntimeId=""},editor with{Area=System.Windows.Rect.Empty},editor with{Sensitive=true}})
            Checks.Check(!Desktop.VerifiedLanding(unknown,unknown),"unverified landing cannot shorten a pause");
        var frame=new Frame(11,7,new(0,0,900,500),new(900,500),[]);
        var hand=new HumanInput(91);
        foreach(var exact in new Desktop.Field?[]{null,editor,editor with{Whole=true},button with{RuntimeId=""},
            button with{Sensitive=true},button with{Area=new(-1,90,260,40)}})
            Checks.Check(Desktop.PlanAim(hand,frame,p,from,exact)==(p,(Rectangle?)null),"precise or uncertain target keeps requested point");
        var near=new Point(209,109);
        Checks.Check(Desktop.PlanAim(hand,frame,p,near,button).End==near,"unchanged whole control does not need an extra movement");
        var points=Enumerable.Range(0,128).Select(_=>Desktop.PlanAim(hand,frame,p,from,button)).ToArray();
        Checks.Check(points.All(q=>q.Room?.Contains(q.End)==true&&Math.Abs(q.End.X-p.X)<=28&&Math.Abs(q.End.Y-p.Y)<=16)
            &&points.Select(q=>q.End).Distinct().Count()>16,"broad controls use bounded, varied contact within the checked region");
        Checks.Check(InputPacing.ClickPause(null,3000,3065)==(0,0),"no motor pause in Robot");
        foreach(bool careful in new[]{false,true}){
            bool good=true;
            for(int seed=0;seed<150;seed++){
                HumanInput Create(){
                    var state=new SessionBehavior(seed,()=>1000);
                    state.Begin("Inspect the visible item",false);
                    if(careful)state.Trouble(RecoveryCause.Layout);
                    return state.Hands;
                }
                var original=Create();
                int desired=original.BeforeClick(),hold=original.ButtonHold();
                foreach(int? elapsed in new int?[]{null,-11,0,12,desired-1,desired,desired+300}){
                    var next=Create();
                    var pause=InputPacing.ClickPause(next,elapsed==null?null:5000,5000+(elapsed??0));
                    int used=Math.Clamp(elapsed??0,0,desired);
                    good&=pause==(desired-used,used)&&next.ButtonHold()==hold;
                }
            }
            Checks.Check(good,"only verified dwell reduces the wait, never the hold, careful="+careful);
        }
    }
}
