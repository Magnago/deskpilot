using DeskPilot;
using System.Text.Json;
using Pane=DeskPilot.Desktop.Pane;
using static Checks;

internal static class ScanPairChecks
{
    internal static async Task Run(){
        const string raw="""[{"op":"scroll","amount":-6,"x":120,"y":160,"readAhead":true}]""";
        static bool Valid(string json,bool allow=true){
            try{return VisualAction.Parse(json,false,false,false,false,allow).Length>0;}
            catch(JsonException){return false;}
        }
        Check(!Valid(raw,false)&&Valid(raw)&&Valid(raw.Replace("-6","2"))&&!Valid(raw.Replace("-6","-1"))&&
            !Valid(raw.Replace("-6","11"))&&!Valid(raw.Replace("[","[{\"op\":\"move\",\"x\":1,\"y\":2},")),
            "comparison opt-in requires a single bounded wheel action and this turn's offer");
        Check(ScanPair.Eligible("Compare these two records",false)&&ScanPair.Eligible("Compare os resultados",false)&&
            !ScanPair.Eligible("Find the next item",false)&&!ScanPair.Eligible("Read the whole text",false)&&
            !ScanPair.Eligible("Compare only",true)&&!ScanPair.Eligible("Compare after exactly 4 ticks",false)&&
            !ScanPair.Eligible("Compare sem rolar",false)&&!ScanPair.Eligible("Compare and stop when you see the subtotal",false)&&
            !ScanPair.Eligible("Compare without using any input, observe only",false),
            "no extra view for ordinary lookups, explicit units, pauses or observation only");
        var viewport=new Rectangle(-1160,125,900,620);
        var top=new Pane("private-id",new(-1160,190,900,555),0){ViewSize=33};
        var bottom=top with{Percent=100};
        Check(ScanPair.Edge(viewport,top,top) is {} down&&down.Contains("negative")&&!down.Contains(top.Id)&&
            ScanPair.Edge(viewport,bottom,bottom) is {} up&&up.Contains("positive")&&!up.Contains(top.Id),
            "measured edge uses the native wheel sign without exposing panel identity");
        foreach(var uncertain in new Pane?[]{null,top with{Id="elsewhere"},bottom,top with{ViewSize=32},
            top with{Bounds=new(-1160,191,900,555)}})
            Check(ScanPair.Edge(viewport,top,uncertain)==null,"mismatched edge observations are discarded");
        foreach(var invalid in new[]{top with{Id=""},top with{Percent=.01},top with{Percent=99.99},
            top with{Percent=double.NaN},top with{ViewSize=100},top with{ViewSize=0},top with{ViewSize=double.NaN},
            top with{Bounds=new(-1160,190,340,555)},top with{Bounds=new(-1160,400,900,70)},
            top with{Bounds=new(-1160,190,double.PositiveInfinity,555)}})
            Check(ScanPair.Edge(viewport,invalid,invalid)==null,"no direction from interior, ambiguous extent or small child pane");
        var owner=new WindowContext(1,1,1,1,null);
        using var b=new Bitmap(520,380);
        using var g=Graphics.FromImage(b);
        Frame Capture(int x){
            g.Clear(Color.White);
            if(x>0)g.FillRectangle(Brushes.Navy,x,30,130,240);
            return Frame.Encode(b,1,1,new(0,0,b.Width,b.Height));
        }
        var start=Capture(12);
        var middle=Capture(172);
        var end=Capture(332);
        var blank=Capture(0);
        Frame Sparse(int lines,bool right=false){
            g.Clear(Color.White);
            for(int line=0;line<lines;line++)
                for(int i=0;i<8;i++)g.FillRectangle(Brushes.Black,(right?468:17)+i*5,94+line*87,3,16);
            return Frame.Encode(b,1,1,new(0,0,b.Width,b.Height));
        }
        foreach(bool right in new[]{false,true}){
            var text=Sparse(3,right);
            Check(InputPacing.EmptyViewport(text)&&ScanPair.SparseRows(middle,text)&&
                !ScanPair.SparseRows(text,text)&&!ScanPair.SparseRows(middle,Sparse(1,right))&&
                !ScanPair.SparseRows(middle,blank)&&!ScanPair.SparseRows(blank,middle),
                "only separated changing sparse rows recover reading evidence");
            foreach(bool blocked in new[]{false,true}){
                var sample=new Pane("same",new(0,0,520,380),45){ViewSize=20};
                var plan=new ScanPair(owner,start);
                bool captured=await plan.Observe(sample,1,()=>Task.FromResult(middle),
                    ()=>Task.FromResult<Pane?>(sample),()=>true,CancellationToken.None);
                Check(captured&&plan.Take(owner,text,blocked)==(blocked?null:middle)&&plan.Take(owner,text,false)==null,
                    "sparse reading history respects late block and cannot be replayed");
            }
        }
        foreach(bool robot in new[]{false,true})
        foreach(int direction in new[]{-1,1})
        foreach(var fault in new[]{"none","stable-end","repeat","blank","not-ready","privacy","moving","owner","resize",
            "missing","changed","different-pane","takeover","cancel","replaced","blocked","stalled","opposite","edge","extent","oversize","one-left"}){
            var first=new Pane("pane",new(0,0,520,380),50){ViewSize=20};
            var pair=new ScanPair(owner,start);
            using var cancel=new CancellationTokenSource();
            int sent=0,tries=0,shots=0,probes=0,delay=0;
            Pane? Progress(){
                double travel=fault switch{"stalled"=>0,"opposite"=>-10,"edge"=>50,"oversize"=>29,_=>15};
                return first with{Percent=first.Percent-direction*sent*travel,ViewSize=fault=="extent"?19:20};
            }
            async Task<bool> Observe(Pane at,int count){
                tries++;
                Task<Frame> CaptureView(){
                    shots++;
                    if(fault=="cancel")cancel.Cancel();
                    return Task.FromResult(fault switch{
                        "repeat"=>start,"blank"=>blank,"owner"=>middle with{Handle=2},
                        "resize"=>middle with{Bounds=new(0,0,520,379)},
                        "moving" when shots==2=>end,_=>middle});
                }
                Task<Pane?> Read(){
                    probes++;
                    return Task.FromResult<Pane?>(fault switch{
                        "missing"=>null,"changed" when probes==2=>at with{Percent=49},
                        "different-pane"=>at with{Id="other"},_=>at});
                }
                bool Safe()=>fault!="not-ready"&&!(fault=="privacy"&&shots>0)&&!(fault=="takeover"&&probes==2);
                return await pair.Observe(at,count,CaptureView,Read,Safe,cancel.Token);
            }
            string? reason=null;
            try{
                reason=await Desktop.DeliverWheel(robot?null:new HumanInput(7321),direction*(fault=="one-left"?2:8),
                    first,1,()=>Task.FromResult(Progress()),tick=>{
                        if(tick!=direction||cancel.IsCancellationRequested)throw new Exception("Unexpected wheel event");
                        sent++;
                    },ms=>{delay+=ms;return Task.CompletedTask;},cancel.Token,Observe);
            }catch(OperationCanceledException)when(fault=="cancel"&&cancel.IsCancellationRequested){}
            bool resumed=fault is "none" or "stable-end" or "replaced" or "blocked" or "one-left";
            bool two=fault is "none" or "one-left";
            var saved=pair.Take(fault=="replaced"?owner with{Pid=2}:owner,fault=="stable-end"?middle:end,fault=="blocked");
            Check(sent==(resumed?2:1)&&tries<=1&&(!robot||delay==0)&&
                (fault is "cancel" or "one-left"||reason!=null)&&
                pair.FirstTicks==(resumed?1:0)&&saved==(two?middle:null)&&pair.Take(owner,end,false)==null&&
                (!resumed||shots==2&&probes==2)&&
                (fault is not ("stalled" or "opposite" or "edge" or "oversize" or "extent")||tries==0),
                $"one bounded comparison / {robot} / {direction} / {fault}");
        }
    }
}
