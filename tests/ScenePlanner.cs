using DeskPilot;
using System.Diagnostics;
using System.Text.Json;

// Opt-in integration probe. Only generated samples go to the model.
// Parsed decisions affect this in-memory fixture only. No OS input or capture.
internal static class ScenePlanner
{
    static Rectangle Card(int column)=>new(74+column*272,244,208,82);
    static Frame Board(int index,int selected,string code,bool pulse){
        using var page=new Bitmap(960,600);
        using(var g=Graphics.FromImage(page)){
            g.Clear(Color.White);
            using var title=new Font("Segoe UI",22,FontStyle.Bold);
            using var label=new Font("Segoe UI",17);
            using var center=new StringFormat{Alignment=StringAlignment.Center,LineAlignment=StringAlignment.Center};
            g.DrawString("Material samples",title,Brushes.Black,74,66);
            g.DrawString("Choose a sample to view its batch code.",label,Brushes.Black,74,138);
            string[] names=["Cobalt","Quartz","Balsa"];
            for(int i=0;i<3;i++){
                var card=Card(i);
                g.FillRectangle(i==selected?Brushes.SeaGreen:Brushes.MidnightBlue,card);
                g.DrawString(names[(i-index+3)%3],label,Brushes.White,card,center);
            }
            g.DrawString(selected<0?"No sample selected":"Batch code   "+code,title,Brushes.Black,74,393);
            g.FillRectangle(pulse?Brushes.DarkOrange:Brushes.LightGray,791,48,102,68);
            g.DrawString("Sync",label,Brushes.Black,797,62);
        }
        return Frame.Encode(page,1,1,new(0,0,960,600));
    }

    internal static async Task<int> Run(){
        using var deadline=new CancellationTokenSource(TimeSpan.FromSeconds(100));
        using var model=new VisualModel(Provider.Terra);
        model.PrepareSession(VisualAction.Instructions,deadline.Token);
        var s=new SessionBehavior(42);
        var owner=new WindowContext(1,1,1,1,null);
        int passed=0;
        Console.WriteLine("Generated board, Terra Medium, decisions only, zero OS inputs.");
        string[] codes=["KM276","RS385","BA491"];
        for(int i=0;i<codes.Length;i++){
            string goal="Find Cobalt on this new sample board. Click its button once, then report only its current batch code. The display may take a moment to update.";
            s.Begin(goal,false);
            int clicks=0,clickedAt=-1;
            bool done=false;
            var receipts=new List<string>();
            var timer=Stopwatch.StartNew();
            for(int round=1;round<=4&&!done;round++){
                bool delayed=i==1&&round==clickedAt+1&&clicks==1;
                var view=Board(i,clicks>0&&!delayed?i:-1,codes[i],delayed);
                s.Observe(owner,view);
                var packet=JsonSerializer.Serialize(new{goal,round,attention=s.Hint(),remainingDecisions=5-round,
                    activeApp="Sample board",image=new[]{960,600},executed=receipts.ToArray(),lastImageIsCurrent=true});
                var raw=await model.Ask(VisualAction.Instructions,packet,view.Jpeg,deadline.Token);
                var plan=VisualAction.Parse(raw);
                Console.WriteLine($"Board {i+1}, turn {round}, feedback {JsonSerializer.SerializeToElement(s.Hint()).GetProperty("feedback")}, plan {string.Join(",",plan.Select(a=>a.Op))}");
                // Like VisionSession, a trailing passive wait does not count
                // as another interaction. Reject any extra active commands.
                if(plan.Skip(1).Any(step=>step.Op is not ("wait" or "see")))break;
                var a=plan[0];
                if(a.Op=="click"&&clicks==0&&a.X is int x&&a.Y is int y&&Card(i).Contains(x,y)){
                    clicks++;clickedAt=round;
                    s.Acted(a,view.ImageSize);
                    receipts.Add($"click at {x}, {y}");
                }else if(a.Op=="done"){
                    done=clicks==1&&!delayed&&a.Value?.Trim()==codes[i];
                    break;
                }else if(a.Op is not ("wait" or "see"))break;
            }
            if(done)passed++;
            Console.WriteLine($"Board {i+1} {(done?"PASS":"FAIL")} in {timer.Elapsed.TotalSeconds:F2}s, valid simulated clicks {clicks}");
        }
        Console.WriteLine($"{passed}/{codes.Length} boards with one target selection and exact code.");
        return passed==codes.Length?0:1;
    }
}
