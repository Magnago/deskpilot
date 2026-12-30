using DeskPilot;
using static Checks;

internal static class WheelViewChecks
{
    static Frame View(int offset,int variant=0){
        using var image=new Bitmap(600,420);
        using(var g=Graphics.FromImage(image)){
            g.Clear(Color.White);
            for(int line=-20;line<48;line++){
                var rnd=new Random(variant==1?5:line+64+variant*200);
                int y=line*31-offset;
                for(int col=24;col<520;col+=rnd.Next(11,36))
                    g.FillRectangle(Brushes.Black,col,y,rnd.Next(3,9),rnd.Next(7,21));
            }
            g.FillRectangle(Brushes.SlateGray,0,0,600,44);
            g.DrawString("Fixed controls",SystemFonts.DefaultFont,Brushes.White,20,14);
        }
        return Frame.Encode(image,1,3,new(30,40,600,420));
    }
    static async Task ReturnScroll(){
        var owner=new WindowContext(1,3,10,17,null);
        var views=Enumerable.Range(0,7).Select(i=>View(i*80)).ToArray();
        long time=0;
        WheelTrail Out(){
            var trail=new WheelTrail(()=>time);
            trail.Begin(owner,7,views[0],-8);
            for(int i=1;i<=6;i++)trail.Observe(views[i],-1);
            trail.Finish(-6);
            return trail;
        }
        foreach(string fault in new[]{"focus","pid","window","title","age","clock","bounds","image","host","size","unsampled"}){
            time=0;
            var trail=Out();
            var ctx=fault switch{
                "pid"=>owner with{Pid=31},"window"=>owner with{Window=31},"title"=>owner with{TitleStamp=31},_=>owner
            };
            var start=fault switch{
                "bounds"=>views[6] with{Bounds=new(0,0,600,420)},"image"=>views[5],"size"=>views[6] with{ImageSize=new(240,120)},
                "host"=>views[6] with{Host=views[6].Bounds},_=>views[6] with{Pid=ctx.Pid,Handle=ctx.Window}
            };
            if(fault=="unsampled")trail.Finish(-7);
            if(fault=="age")time=30001;
            if(fault=="clock")time=-1;
            trail.Begin(ctx,fault=="focus"?8:7,start,8);
            Check(trail.Count<=1,"discard changed scroll context / "+fault);
        }
        time=0;
        var bounded=new WheelTrail(()=>time);
        bounded.Begin(owner,7,views[0],-6);
        for(byte i=1;i<65;i++)bounded.Observe(views[0] with{Jpeg=[i]},-1);
        Check(bounded.Count==24,"bounded return history");
        Check(bounded.Observe(views[0] with{Jpeg=[60]},-1)==WheelTrail.Match.Inspect&&bounded.Count==0,"ambiguous duplicate clears history");
        foreach(bool robot in new[]{false,true})
        foreach(string fault in new[]{"exact","short","changed","unstable","cancel","same","jump","slow","focus"}){
            time=0;
            var trail=Out();
            int steps=0,reads=0;
            using var life=new CancellationTokenSource();
            var planned=fault=="short"?4:10;
            trail.Begin(owner,7,views[6],planned);
            Task<Frame?> Read(){
                reads++;
                if(steps==3&&fault=="cancel")life.Cancel();
                if(steps==3&&fault=="slow")time+=300;
                return Task.FromResult<Frame?>(steps==3?fault switch{
                    "changed"=>View(240,2),"unstable" when reads==6=>views[4],"same"=>views[4],
                    "jump"=>views[1],_=>views[3]
                }:views[6-steps]);
            }
            bool cancelled=false;
            try{
                await Desktop.DeliverWheel(robot?null:new HumanInput(412),planned,null,1,()=>throw new Exception(),
                    delta=>{if(delta!=1)throw new Exception();steps++;},
                    ms=>robot?throw new Exception():Task.CompletedTask,life.Token,
                    visual:new WheelView(views[6],Read,()=>fault!="focus"||steps<3,()=>time,trail));
            }catch(OperationCanceledException)when(life.IsCancellationRequested){cancelled=true;}
            trail.Finish(steps);
            int expected=fault switch{"exact"=>6,"short"=>4,_=>3};
            Check(steps==expected&&cancelled==(fault=="cancel")&&trail.Count==0,
                $"return stays within current gesture / {robot} / {fault}");
        }
        var again=Out();
        again.Begin(owner,7,views[6],8);
        again.Observe(views[5],1);
        again.Finish(1);
        again.Begin(owner,7,views[5],-6);
        Check(again.Count==1,"second reversal requires new evidence");
    }
    internal static async Task Run(){
        await ReturnScroll();
        var top=View(0);
        foreach(int amount in new[]{-136,-87,-36,31,45,75,115,174}){
            int dy=WheelView.Shift(top,View(amount),default);
            Check(Math.Abs(dy+amount)<=1,"measure translated content with stationary toolbar "+amount);
        }
        Check(WheelView.Shift(View(0,1),View(71,1),default)==0,"ambiguous identical rows stop the burst");
        Check(WheelView.Shift(top,View(87,2),default)==0,"unrelated page cannot establish wheel displacement");
        Check(WheelView.Shift(top,top,default)==0,"unchanged view cannot establish wheel displacement");
        foreach(bool robot in new[]{false,true})
        foreach(int direction in new[]{-1,1}){
            var screens=Enumerable.Range(0,6).Select(i=>View(-direction*i*80)).ToArray();
            foreach(string test in new[]{"ordinary","slow","focus","owner","popup","shift","changed","cancel","frozen","wrong","unavailable","after","shrunk"}){
                using var cts=new CancellationTokenSource();
                var sent=new List<int>();
                int reads=0;
                long time=0;
                Task<Frame?> Sample(){
                    reads++;
                    if(test=="slow")time+=260;
                    if(test=="cancel"&&reads==2)cts.Cancel();
                    var now=screens[sent.Count];
                    return Task.FromResult<Frame?>(test switch{
                        "unavailable"=>null,
                        "frozen"=>top,
                        "wrong"=>View(direction*80),
                        "owner"=>now with{Pid=8},
                        "shift"=>now with{Bounds=new(0,0,600,420)},
                        "changed" when reads==2=>screens[2],
                        "popup"=>now with{Host=now.Bounds},
                        "shrunk" when sent.Count==2=>View(-direction*92),
                        _=>now
                    });
                }
                var visual=new WheelView(top,Sample,()=>!(test=="focus"&&reads>0||test=="after"&&reads>2),()=>time);
                bool cancelled=false;
                string? why=null;
                try{
                    why=await Desktop.DeliverWheel(robot?null:new HumanInput(682),direction*6,null,1,
                        ()=>throw new Exception("Unexpected provider read"),sent.Add,
                        _=>robot?throw new Exception("Artificial delay"):Task.CompletedTask,cts.Token,visual:visual);
                }catch(OperationCanceledException)when(cts.IsCancellationRequested){cancelled=true;}
                int expected=test switch{"ordinary"=>3,"after" or "shrunk"=>2,_=>1};
                Check(cancelled==(test=="cancel")&&(cancelled||why!=null)&&sent.Count==expected&&sent.All(i=>i==direction),
                    $"unmeasured reading / robot={robot} / {direction} / {test}");
            }
        }
    }
}
