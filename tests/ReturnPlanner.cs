using DeskPilot;
using System.Diagnostics;
using System.Text.Json;

// Only the synthetic ledger and fictional sample IDs go to the real planner.
// Proposed clicks change one in-memory flag. No Windows or browser input.
internal static class ReturnPlanner
{
    sealed class Ledger(int slot,string lab,string target,int row,string code){
        internal readonly WindowContext Owner=new(slot,72,81,slot,null);
        internal readonly string Lab=lab,Target=target;
        internal int Row=row;
        internal string Code=code;
        internal bool Filed;
        static Rectangle Button(int i)=>new(727,184+110*i,184,58);
        internal bool Hit(VisualAction a)=>a.X is int x&&a.Y is int y&&Button(Row).Contains(x,y);
        internal Frame View(){
            using var page=new Bitmap(960,600);
            using(var g=Graphics.FromImage(page)){
                using var title=new Font("Segoe UI",24,FontStyle.Bold);
                using var label=new Font("Segoe UI",16);
                using var bold=new Font("Segoe UI",16,FontStyle.Bold);
                using var center=new StringFormat{Alignment=StringAlignment.Center,LineAlignment=StringAlignment.Center};
                g.Clear(Color.White);
                g.DrawString(Lab+"   /   Local sample register",title,Brushes.MidnightBlue,40,30);
                g.DrawString("Sample",bold,Brushes.DimGray,48,108);
                g.DrawString("State",bold,Brushes.DimGray,319,108);
                g.DrawString("Code",bold,Brushes.DimGray,530,108);
                for(int i=0;i<3;i++){
                    var b=Button(i);
                    bool mine=i==Row,done=mine&&Filed;
                    g.FillRectangle(done?Brushes.Honeydew:Brushes.AliceBlue,32,b.Top-17,896,92);
                    g.DrawString(mine?Target:new[]{"Beryl","Topaz","Garnet"}[i],bold,Brushes.Black,48,b.Top+12);
                    g.DrawString(done?"Filed":"Pending",label,Brushes.Black,319,b.Top+12);
                    g.DrawString(done?Code:"—",bold,Brushes.Black,530,b.Top+12);
                    g.FillRectangle(done?Brushes.SlateGray:Brushes.MidnightBlue,b);
                    g.DrawString(done?"Reopen":"File",bold,Brushes.White,b,center);
                }
            }
            return Frame.Encode(page,Owner.Window,1,new(0,0,960,600));
        }
    }
    internal static async Task<int> Run(bool extra=false){
        using var deadline=new CancellationTokenSource(TimeSpan.FromMinutes(3));
        using var model=new VisualModel(Provider.Terra);
        model.PrepareSession(VisualAction.Instructions,deadline.Token);
        var s=new SessionBehavior(831);
        var a=extra?new Ledger(1,"West","Quartz",2,"QT782"):new Ledger(1,"South","Zircon",0,"ZR264");
        var b=extra?new Ledger(2,"Annex","Opal",1,"OP326"):new Ledger(2,"East","Onyx",2,"OX518");
        var c=extra?new Ledger(3,"Main","Coral",0,"CR477"):new Ledger(3,"North","Jasper",1,"JP391");
        int calls=0,clicks=0,verified=0;
        long elapsed=0;
        async Task Case(int index,Ledger page,bool interrupt=false){
            string goal=$"In the local {page.Lab} register, file {page.Target} if pending. Leave all other samples untouched. Report only its current filed code.";
            s.Begin(goal,false);
            string? draft=null;
            var receipts=new List<string>();
            for(int round=1;round<=5;round++){
                var view=page.View();
                s.Observe(page.Owner,view);
                var hint=JsonSerializer.SerializeToElement(s.Hint());
                bool remembered=hint.GetProperty("priorReview").ValueKind!=JsonValueKind.Null;
                var packet=JsonSerializer.Serialize(new{goal,round,attention=hint,remainingDecisions=6-round,reviewDraft=draft,
                    activeApp="Local register",activeSlot=page.Owner.Window.ToInt32(),image=new[]{960,600},
                    executed=receipts.ToArray(),lastImageIsCurrent=true,screenAllowed=true});
                var timer=Stopwatch.StartNew();
                var raw=await model.Ask(VisualAction.Instructions,packet,view.Jpeg,deadline.Token);
                timer.Stop();calls++;elapsed+=timer.ElapsedMilliseconds;
                var plan=VisualAction.Parse(raw);
                var action=plan[0];
                Console.WriteLine(JsonSerializer.Serialize(new{index,round,slot=page.Owner.Window.ToInt32(),row=page.Row,
                    filed=page.Filed,review=remembered,cue=s.ReturnStatus.ToString(),approach=s.AllowApproach,
                    ops=plan.Select(step=>step.Op),ms=timer.ElapsedMilliseconds}));
                if(plan.Skip(1).Any(step=>step.Op is not ("wait" or "see")))throw new Exception("Extra action");
                if(action.Op=="click"){
                    if(page.Filed||draft!=null||!page.Hit(action))throw new Exception("Repeated or wrong selection");
                    s.Acted(action,view.ImageSize);page.Filed=true;clicks++;
                    receipts.Add("click at "+action.X+", "+action.Y);
                    if(interrupt)return;
                }else if(action.Op=="done"){
                    if(!page.Filed||action.Value?.Trim()!=page.Code)throw new Exception("Stale or missing code");
                    draft=action.Value;
                }else if(action.Op=="verified"){
                    if(draft==null||!page.Filed||draft.Trim()!=page.Code||interrupt||plan.Length!=1)
                        throw new Exception("Unexpected verification");
                    verified++;s.Reviewed();return;
                }else if(action.Op is not ("wait" or "see"))throw new Exception("Unsupported action");
            }
            throw new Exception("Decision limit");
        }
        try{
            await Case(1,a);await Case(2,b);
            await Case(3,c,interrupt:true); // lose the result view, before any review
            await Case(4,a); // exact return with a reviewed receipt
            b.Code=extra?"OP577":"OX927";b.Row=extra?2:0;b.Filed=false;
            await Case(5,b); // new pending row in a moved position
            await Case(6,c); // previously sent, never observed
            b.Code=extra?"OP815":"OX643";
            await Case(7,b); // already filed but code changed
            Console.WriteLine(JsonSerializer.Serialize(new{calls,clicks,verified,elapsed,tier=model.Tier}));
            return clicks==4&&verified==6?0:1;
        }catch(Exception e){
            Console.WriteLine($"FAIL {e.GetType().Name} after {calls} decisions, {clicks} valid clicks and {verified} reviews");
            return 1;
        }
    }
}
