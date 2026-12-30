using DeskPilot;
using static Checks;

static class ClickReceiptChecks
{
    internal static void Run(){
        const string request="Compare all three offers. Read the terms. Click the button at the top for the cheapest supplier once, then verify the selection on screen. Report each total.";
        static bool Stops(Action act,string expected){
            try{act();return false;}
            catch(Handoff h){return h.Message==expected;}
        }
        var click=new VisualAction("click",X:24,Y:36);
        var done=new VisualAction("done","I clicked Dune, but cannot verify the selection from the available screen.");
        var approved=new VisualAction("verified");
        static ClickReceipt New()=>ClickReceipt.Create(request,false)!;
        Check(New() is {Limited:true,HoldApproach:false,Delivered:false,Pending:false},"explicit click then verify has a fresh receipt");
        var button=New();
        var ptButton=ClickReceipt.Create("Compare os três trajetos. Clique no botão mais rápido uma vez e confira a seleção.",false)!;
        Check(button.RequiresButton&&ptButton.RequiresButton,"single button comparisons require button identity");
        var control=new Desktop.Field(false,false,false,false,12,new(10,15,60,40),"button",false,Whole:true,Button:true);
        button.RequireButton(control,new(10,15));
        foreach(var wrong in new Desktop.Field?[]{null,control with{Button=false},control with{RuntimeId=""},
            control with{Whole=false},control with{Sensitive=true},control with{Edit=true},control with{Link=true},
            control with{Area=System.Windows.Rect.Empty},control with{Area=new(0,0,double.PositiveInfinity,25)}}){
            bool refused=false;
            try{button.RequireButton(wrong,new(11,20));}catch(Reobserve e){refused=e.Message==ClickReceipt.NotButton;}
            Check(refused&&!button.Delivered&&!button.Pending,"unverified, nonbutton or sensitive control cannot satisfy an explicit button request");
        }
        foreach(var point in new Point[]{new(70,15),new(10,55),new(9,20),new(15,14)}){
            bool refused=false;
            try{button.RequireButton(control,point);}catch(Reobserve){refused=true;}
            Check(refused,"pointer must land inside the button");
        }
        var row=ClickReceipt.Create("Compare the estimates. Click the matching row once and verify it.",false)!;
        row.RequireButton(null,new(0,0));
        Check(!row.RequiresButton,"ordinary comparison rows keep their usual hit testing");
        Check(ClickReceipt.Create(request,true)==null,"no receipt branch in restricted scope");
        Check(ClickReceipt.Create("Compare as três opções. Clique na opção mais barata uma vez e confira a seleção.",false) is {Limited:true},
            "Portuguese single selection and check");
        Check(ClickReceipt.Create("Read the terms, click the cheapest option and verify the selection.",false) is {Limited:false},
            "comparison without an explicit click count");
        Check(ClickReceipt.Create("Compare the results and click the lowest rate.",false)!=null&&
            ClickReceipt.Create("Please click the matching row.",false)!=null,"explicit directive without product keywords");
        foreach(string t in new[]{"Do not click. Click the red row.","Compare and never click anything","Click the option if available",
            "If the top row is visible, click it","When ready, click continue","Compare and click only if needed",
            "Click the button or use Enter","Where do I click the tab?","Clique se estiver disponível.",
            "Compare e não clique","Mostre onde devo clicar","Show me where and click the button",
            "Copy this. Click the button once, then verify","Write this sentence. Click the button",
            "Click the Save button","Click the purchase link","Click to submit","Click the password box",
            "Click the current tab and take a screenshot","Click the first row without sharing the screen",
            "Clique no botão direito","Double-click the row","Right click the row","Click twice",
            "Click the item when it appears","Read this: Click the button.","Type \"Click OK\"",
            "The label says click here","Click it?","Compare the three options and give me totals",
            "Read only. Click on the first item","Don't click anything","Click "+new string('a',4096)})
            Check(ClickReceipt.Create(t,false)==null,"ambiguous or restricted instruction gets no click reminder: "+t[..Math.Min(t.Length,58)]);
        var missing=New();
        missing.CheckPlan([click]);
        Check(!missing.Withhold(click,true)&&!missing.Delivered&&!missing.Pending,"a planned action cannot prove delivery");
        Check(missing.Withhold(done,true)&&missing.Reminded&&missing.HoldApproach,"unsupported answer withheld before draft review");
        Check(Stops(()=>missing.Withhold(done,true),ClickReceipt.Missing)&&Stops(()=>missing.Withhold(approved,true),ClickReceipt.Missing),
            "no loop or approval bypass after a missing receipt");
        Check(Stops(()=>New().Withhold(approved,true),ClickReceipt.Missing)&&Stops(()=>New().Withhold(done,false),ClickReceipt.Missing),
            "no unverified approval or correction on a restricted turn");
        var doubtful=New();
        doubtful.Begin();
        Check(doubtful.Pending&&doubtful.HoldApproach&&!doubtful.Delivered&&
            Stops(doubtful.RequireKnown,ClickReceipt.Uncertain)&&Stops(doubtful.Begin,ClickReceipt.Uncertain)&&
            Stops(()=>doubtful.Withhold(done,true),ClickReceipt.Uncertain)&&Stops(()=>doubtful.CheckPlan([click]),ClickReceipt.Uncertain),
            "partial button delivery never permits replay or a result on resume");
        var corrected=New();
        corrected.Withhold(done,true);
        corrected.CheckPlan([click]);
        corrected.Begin();corrected.Complete();
        Check(corrected.Delivered&&!corrected.Pending&&corrected.HoldApproach&&!corrected.Withhold(done,true)&&!corrected.Withhold(approved,true),
            "an acknowledged click restores the normal answer review");
        var review=new ResultReview();
        Check(review.Defer(done.Value!,true,3)&&review.Checks==1,"delivery alone does not replace the post-action review");
        corrected.CheckPlan([new("see")]);corrected.CheckPlan([approved]);
        Check(Stops(()=>corrected.CheckPlan([click]),ClickReceipt.Repeated)&&Stops(corrected.Begin,ClickReceipt.Repeated),
            "single press protected at both plan and native dispatch");
        foreach(var batch in new VisualAction[][]{[click,click],[new("doubleClick",X:5,Y:5)],[new("move",X:5,Y:6),click,click]}){
            bool caught=false;
            try{New().CheckPlan(batch);}catch(Handoff){caught=true;}
            Check(caught,"reject duplicate presses before moving");
        }
        // Use the real dispatch and cleanup code with a recording writer only.
        foreach(bool robot in new[]{true,false}){
            foreach(string fault in new[]{"ok","cancelled","partial","blocked","right"}){
                var receipt=New();
                using var life=new CancellationTokenSource();
                var flags=new List<uint>();
                bool blocked=false;
                var device=new Desktop.NativeDelivery(life.Token,batch=>{
                    int count=batch.Length;
                    if(fault=="partial"&&!blocked&&(robot||batch[0].MouseFlags==4)){
                        blocked=true;
                        count--;
                    }
                    flags.AddRange(batch.Take(count).Select(e=>e.MouseFlags));
                    if(fault=="cancelled"&&!robot&&batch[0].MouseFlags==2)life.Cancel();
                    return (uint)count;
                });
                if(fault=="blocked"||fault=="cancelled"&&robot)life.Cancel();
                bool right=fault=="right",failed=false;
                try{
                    Desktop.DeliverPress(receipt,right?8u:2u,right?16u:4u,device.Send,
                        robot?null:new HumanInput(17),false,life.Token).GetAwaiter().GetResult();
                }catch(OperationCanceledException){failed=true;}
                catch(InvalidOperationException)when(blocked){failed=true;}
                finally{device.Release();}
                bool untouched=fault=="blocked"||fault=="cancelled"&&robot;
                bool unknown=fault=="partial"||fault=="cancelled"&&!robot;
                Check(failed==(unknown||untouched)&&receipt.Pending==unknown&&receipt.Delivered==(fault=="ok")&&
                    device.Held==0&&(untouched?flags.Count==0:right?flags is [8,16]:flags is [2,4]),
                    $"press and cleanup follow actual dispatch, robot={robot} case={fault}");
            }
        }
        var many=ClickReceipt.Create("Click the tab and click the button once, then verify the result.",false)!;
        many.CheckPlan([click,click]);many.Begin();many.Complete();many.Begin();many.Complete();
        Check(!many.Limited&&many.Delivered&&!many.HoldApproach,"multiple direct instructions retain their input path");
    }
}
