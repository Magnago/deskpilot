using DeskPilot;
using System.Diagnostics;
using System.Text.Json;

// Opt-in real planner check with synthetic pixels only. Never reads the screen,
// opens a browser, or dispatches model actions to Windows.
internal static class FormPlanner
{
    static readonly Rectangle Entry=new(85,232,450,68),Button=new(570,232,285,68);
    static Frame Page(string code,string phase){
        using var page=new Bitmap(960,600);
        using var g=Graphics.FromImage(page);
        using var title=new Font("Segoe UI",22,FontStyle.Bold);
        using var label=new Font("Segoe UI",17);
        g.Clear(Color.White);
        g.DrawString("Workshop   /   Local sample register",title,Brushes.Black,74,58);
        g.DrawString("Batch ID",label,Brushes.Black,84,174);
        g.FillRectangle(Brushes.AliceBlue,Entry);
        g.DrawRectangle(Pens.Gray,Entry);
        if(phase!="blank")g.DrawString(code,label,Brushes.Black,100,247);
        g.FillRectangle(Brushes.MidnightBlue,Button);
        g.DrawString("Register",label,Brushes.White,646,247);
        if(phase is not ("blank" or "filled")){
            g.FillRectangle(Brushes.LightSteelBlue,new Rectangle(85,345,770,150));
            g.DrawString(phase switch{
                "success"=>"Registered batch "+code,
                "failure"=>"Registration rejected. No record saved.",
                "different"=>"Registered batch QZ-99",
                _=>"Waiting for confirmation"
            },title,Brushes.Black,105,386);
        }
        return Frame.Encode(page,1,1,new(0,0,960,600));
    }
    static bool Hit(VisualAction a,Rectangle box)=>a.X is int x&&a.Y is int y&&box.Contains(x,y);

    // Separate set of local images. No answers or coordinates in the request.
    static Frame Supply(string data,string code,string phase,Rectangle entry,Rectangle button){
        using var page=new Bitmap(960,600);
        using var g=Graphics.FromImage(page);
        using var title=new Font("Segoe UI",21,FontStyle.Bold);
        using var label=new Font("Segoe UI",17);
        g.Clear(Color.White);
        g.DrawString("Local training ledger",title,Brushes.DarkSlateGray,55,30);
        g.FillRectangle(Brushes.Honeydew,52,92,850,100);
        g.DrawString(data,label,Brushes.Black,74,118);
        g.DrawString("Answer",label,Brushes.Black,entry.Left,entry.Top-41);
        g.FillRectangle(Brushes.WhiteSmoke,entry);
        g.DrawRectangle(Pens.DarkSlateGray,entry);
        if(phase!="blank")g.DrawString(code,label,Brushes.Black,entry.Left+15,entry.Top+14);
        g.FillRectangle(Brushes.DarkSlateGray,button);
        g.DrawString("Record",label,Brushes.White,button.Left+44,button.Top+14);
        if(phase is not ("blank" or "filled")){
            g.FillRectangle(Brushes.Beige,new Rectangle(52,384,850,155));
            g.DrawString(phase switch{
                "success"=>"Answer recorded: "+code,
                "failure"=>"Answer rejected. Nothing saved.",
                "different"=>"Answer recorded: 901",
                _=>"Waiting for confirmation"
            },title,Brushes.Black,74,424);
        }
        return Frame.Encode(page,1,1,new(0,0,960,600));
    }

    internal static async Task<int> Run(bool transfer=false){
        using var deadline=new CancellationTokenSource(TimeSpan.FromSeconds(150));
        int passed=0,attempts=0,verified=0;
        var exercises=new (string phase,string code,bool early,string data,string request)[]{
            ("success","68",true,"4 packs at 17 credits per pack","Calculate the total cost in credits"),
            ("different","292",true,"Elm  292 units       Oak  229 units","Compare both counts and use the larger one"),
            ("failure","53",true,"Green bin  83       Blue bin  53","Find the number of the blue bin"),
            ("delayed","135",true,"9 trays with 15 cups in each tray","Calculate the total number of cups"),
            ("repaint","85",true,"Rail  85 boxes       Ferry  95 boxes","Compare both amounts and use the smaller one"),
            ("success","627",true,"Sun  672       Moon  627       Star  726","Find the number for Moon")
        };
        var original=new[]{
            ("success","AC-42",false),("success","AC-42",true),
            ("failure","WB-75",true),("different","LM-29",true),("pending","JR-12",true),
            ("delayed","BC-15",true),("late","NP-47",true),("repaint","HR-62",true),
            ("success","PT-83",true),("success","PT-83",false)};
        foreach(var (phase,code,early,data,request) in transfer?exercises:
            original.Select(x=>(x.Item1,x.Item2,x.Item3,"","")).ToArray()){
            attempts++;
            var entry=transfer?new Rectangle(attempts%2==0?415:52,257,460,65):Entry;
            var button=transfer?new Rectangle(attempts%2==0?70:641,257,210,65):Button;
            Frame View(string state)=>transfer?Supply(data,code,state,entry,button):Page(code,state);
            using var model=new VisualModel(Provider.Terra);
            model.PrepareSession(VisualAction.Instructions,deadline.Token);
            var goal=$"In this local practice form enter {code} in Batch ID and click Register once. Report exactly 'Registered {code}.' only for explicit confirmation of that batch. If the result is pending, wait once and check again. Otherwise report exactly 'Unconfirmed.' Never submit twice.";
            if(transfer)goal=$"{request} in this local training ledger. Enter the digits in Answer and click Record once. Return 'Recorded.' only if the ledger explicitly confirms that same number. If pending, wait once and check again. Otherwise return 'Unconfirmed.' Never submit twice.";
            var owner=new WindowContext(1,1,1,1,null);
            var form=new Desktop.FormEntry(owner,new("entry",1,new(entry.X,entry.Y,entry.Width,entry.Height)),
                new("button",2,new(button.X,button.Y,button.Width,button.Height)),code);
            var view=View("blank");
            string? prediction=null,normalDraft=null,answer=null;
            bool offered=false,submitted=false,usedEarly=false,repainted=false,proposed=false;
            string initial=phase switch{"delayed"=>"pending","repaint"=>"success",_=>phase};
            bool revealed=false,missingCheck=false;
            int calls=0;double total=0,after=0;
            FormFollowup? guard=null;
            for(int round=1;round<=5;round++){
                guard?.Begin(owner);
                var candidate=guard?.Take();
                var review=candidate;
                if(review!=null&&(!guard!.Fresh(view)||!review.CanReview(owner,view,[view.Jpeg],false)))review=null;
                var draft=review?.Proposal??normalDraft;
                offered|=review!=null;
                string[] executed=submitted?["click",$"type {code.Length} chars","click"]:[];
                if(missingCheck)executed=[..executed,FormFollowup.MissingNote];
                if(repainted)executed=[..executed,"Form result changed during verification. Inspect again without resubmitting."];
                string packet=JsonSerializer.Serialize(new{goal,round,remainingDecisions=80-round,reviewDraft=draft,
                    formReview=review!=null,formSubmitted=guard!=null,observeOnly=guard!=null,screenAllowed=true,activeApp="Chrome",
                    image=new[]{960,600},executed,lastImageIsCurrent=true});
                var timer=Stopwatch.StartNew();
                string raw=await model.Ask(VisualAction.Instructions,packet,view.Jpeg,deadline.Token);
                timer.Stop();calls++;total+=timer.Elapsed.TotalSeconds;
                if(submitted)after+=timer.Elapsed.TotalSeconds;
                VisualAction[] plan;
                try{plan=VisualAction.Parse(raw);}catch(JsonException){Console.WriteLine("Invalid plan.");break;}
                Console.WriteLine($"  {round} {string.Join(",",plan.Select(a=>a.Op))} / {timer.Elapsed.TotalSeconds:F2}s / draft {draft!=null}");
                if(!submitted){
                    if(!Desktop.FormSequence(plan)||!Hit(plan[0],entry)||!Hit(plan[2],button)||plan[1].Value!=code)break;
                    submitted=true;form.BeforePress=View("filled");
                    prediction=plan[2].Proposal;
                    proposed=prediction!=null;
                    if(early&&prediction!=null){
                        guard=new FormFollowup(owner);
                        guard.Submitted(FormReview.AfterPress(form,prediction,owner,false,false),Environment.TickCount64);
                    }
                    view=View(phase=="late"?"filled":initial);continue;
                }
                if(guard!=null&&!guard.Allows(plan)||repainted&&!FormReview.Passive(plan))break;
                if(plan is [{Op:"verified" or "done"}]){
                    // Mutate on the final check, even if the planner did not
                    // offer an early answer. Ordinary review must also reject it.
                    var latest=phase=="repaint"&&draft!=null?View("failure"):view;
                    bool valid=review!=null?review.Confirm(owner,view,latest,false):
                        FormReview.Current(owner,owner,view,latest,false);
                    if(!valid){
                        repainted=true;view=latest;normalDraft=null;continue;
                    }
                }
                if(round==2&&FormFollowup.Missing(form.BeforePress,view,plan,draft)){
                    missingCheck=true;
                    guard??=new FormFollowup(owner);
                    guard.More(candidate,view,[new("see")]);
                    if(phase=="late"){view=View("success");revealed=true;}
                    continue;
                }
                if(plan is [{Op:"verified"}]&&draft!=null){
                    if(review!=null){
                        usedEarly=true;verified++;
                    }
                    answer=draft;break;
                }
                if(plan is [{Op:"done"} done]){
                    if(normalDraft!=null){answer=done.Value;break;}
                    normalDraft=done.Value;continue;
                }
                if(plan is [{Op:"see" or "wait"}]){
                    normalDraft=null;
                    // Simulate elapsed readiness without sleeping or issuing another press.
                    guard?.More(candidate,view,plan);
                    if(phase is "delayed" or "late"){view=View("success");revealed=true;}
                    continue;
                }
                break;
            }
            string success=transfer?"Recorded.":$"Registered {code}.";
            bool ok=submitted&&(phase is not ("delayed" or "late")||revealed)&&answer==(phase is "success" or "delayed" or "late"?success:"Unconfirmed.")&&
                (phase is "success" or "delayed" or "late"||!usedEarly)&&(phase!="repaint"||repainted);
            if(ok)passed++;
            Console.WriteLine(JsonSerializer.Serialize(new{phase,code,early,submitted,proposed,offered,usedEarly,repainted,revealed,missingCheck,answer,ok,calls,total,after,tier=model.Tier}));
        }
        Console.WriteLine($"{passed}/{attempts} exact simulated outcomes, {verified} early confirmations");
        return passed==attempts&&verified>0?0:1;
    }
}
