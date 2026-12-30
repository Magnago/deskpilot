using DeskPilot;
using static Checks;
using System.Text.Json;

static class CutChecks{
    static bool Denied(Action fn){
        try{fn();return false;}catch(Handoff){return true;}catch(JsonException){return true;}
    }
    internal static void Run(){
        const string request="Cut the selected text and paste it at the end of Destination.";
        var owner=new WindowContext(1,2,3,4,null);
        Desktop.Field field=new(true,false,true,false,13,new(10,10,450,50),"source",false,PlainEdit:true);
        var target=field with{Identity=17,RuntimeId="destination",Area=new(10,170,450,50)};
        using var bitmap=new Bitmap(640,350);
        var view=Frame.Encode(bitmap,1,2,new Rectangle(0,0,640,350));
        var p=new Point(200,190);
        TransferPlan Origin()=>TransferPlan.Observe(owner,8,field,new("left","Lima","right"),"ctrl+x")!;
        VisualAction cut=new("key","ctrl+x"),paste=new("key","ctrl+v");
        Check(Denied(()=>TransferPlan.CheckRoute(request,[cut]))&&
            Denied(()=>TransferPlan.CheckRoute(request,[cut,new("key","end"),paste])),
            "cannot split destructive direct transfer before destination verification");
        foreach(bool tab in new[]{false,true}){
            VisualAction move=tab?new("key","tab"){ExpectedField=[p.X,p.Y]}:new("click",X:p.X,Y:p.Y);
            VisualAction[] actions=[cut,move,new("key","end"),paste];
            string goal=request+(tab?" Use Tab.":"");
            TransferPlan.CheckRoute(goal,actions);
            Check(Denied(()=>TransferPlan.CheckRoute(goal.Replace("Cut","Copy"),actions)),"reject wrong source shortcut "+tab);
            var plan=Origin();
            Check(Denied(()=>plan.CheckCutTarget(owner,p,target,"dest")),"no early cut on unbound destination "+tab);
            plan.Bind(owner,view,actions,target,"dest",p);
            plan.CheckCutTarget(owner,p,target,"dest");
            foreach(var changed in new[]{target with{Area=new(11,170,450,50)},target with{Identity=16},target with{RuntimeId="changed"},
                    target with{Sensitive=true},field,null})
                Check(Denied(()=>plan.CheckCutTarget(owner,p,changed,"dest")),"recheck destination before X "+tab);
            Check(Denied(()=>plan.CheckCutTarget(owner,p,target,"demo"))&&
                Denied(()=>plan.CheckCutTarget(owner,p,target,null))&&Denied(()=>plan.CheckCutTarget(owner,new(201,190),target,"dest"))&&
                Denied(()=>plan.CheckCutTarget(new(1,2,3,9,null),p,target,"dest")),"destination changed or unavailable before X "+tab);
            int limit=Desktop.WordDocumentLimit;
            Origin().Bind(owner,view,actions,target,new string('d',limit-4),p);
            Check(Denied(()=>Origin().Bind(owner,view,actions,target,new string('d',limit-3),p)),
                "reject unverifiable append before cutting "+tab);
            actions[2]=new("key","ctrl+a");
            Origin().Bind(owner,view,actions,target,new string('d',limit),p);
            Check(Denied(()=>Origin().Bind(owner,view,actions,target,new string('d',limit+1),p)),
                "reject oversize destination even for full replacement "+tab);
        }
        foreach(var pace in new[]{Pace.Humanized,Pace.Robot}){
            var d=new Desktop(default,pace);
            var receipt=new CutReceipt();
            int interrupted=0;
            void Partial(Desktop.WriteLimit limit){
                if(limit.Applies(owner,null))throw new Exception("Unexpected write resume");
                interrupted++;
            }
            using(var track=d.TrackWrite(owner,cut,Partial,receipt)!){
                track.Sent([new(){Kind=1,Key=17},new(){Kind=1,Key=88,KeyFlags=2}]);
                Check(receipt.Notice==null,"modifier or release is not a cut "+pace);
            }
            Check(interrupted==0,"no cut after modifier interruption "+pace);
            using(var track=d.TrackWrite(owner,cut,Partial,receipt)!){
                track.Sent([new(){Kind=1,Key=88}],uncertain:true);
            }
            Check(interrupted==1&&receipt.Notice!.Contains("may have removed"),"uncertain cut blocks replay "+pace);
            receipt=new CutReceipt();
            using(var track=d.TrackWrite(owner,cut,Partial,receipt)!){
                track.Sent([new(){Kind=1,Key=88}]);
                track.Complete();
            }
            receipt.Confirmed(88);
            receipt.Reviewed();
            Check(receipt.Notice!.Contains("No paste was sent"),"cut receipt survives navigation interruption "+pace);
            using(var track=d.TrackWrite(owner,paste,Partial,receipt)!){
                track.Sent([new(){Kind=1,Key=86}]);
                Check(receipt.Notice!.Contains("may have reached"),"uncertain paste blocks replay "+pace);
                track.Complete();
            }
            receipt.Confirmed(86);
            Check(receipt.Notice!.Contains("at insertion"),"separate insertion proof from full review "+pace);
            receipt.Reviewed();
            Check(receipt.Notice==null,"completed review clears cut notice "+pace);
        }
    }
}
