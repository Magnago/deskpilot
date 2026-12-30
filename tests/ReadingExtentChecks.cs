using DeskPilot;
using static Checks;
using Sample=DeskPilot.ReadingExtent.Position;

static class ReadingExtentChecks
{
    internal static void Run(){
        var owner=new WindowContext(1,2,3,4,null);
        var pane=new Desktop.Pane("doc",new(0,0,960,520),0){ViewSize=10};
        Sample At(double percent)=>new(owner,new(0,0,960,520),pane with{Percent=percent},percent==0?0:-1);
        var start=ReadingExtent.Advance(null,At(0),0,50)!;
        var next=ReadingExtent.Advance(start,At(10),50,45)!;
        var third=ReadingExtent.Advance(next,At(20),95,45)!;
        Check(next.Adjusted(start,600)==null&&third.Adjusted(next,600)==null&&third.Adjusted(next,0)==500,
            "full reading projects only after two consistent advances");
        var mid=third;
        for(int index=3;index<=5;index++)
            mid=ReadingExtent.Advance(mid,At(index*10),50+(index-1)*45,45)!;
        Check(mid.Adjusted(third,520)==null&&mid.Adjusted(third,950)==null&&mid.Adjusted(third,400)==500&&
            mid.Adjusted(third,600)==500,
            "keep close counts and reject unrelated extents in either direction");
        Check(ReadingExtent.Advance(next,At(20),95,75)!.Adjusted(next,600)==null,
            "an unexpected change in density does not guide the pace");
        Check(ReadingExtent.Advance(null,At(1),0,50)==null&&ReadingExtent.Advance(null,At(0),1,50)==null,
            "never infer progress from an unseen beginning");
        foreach(var sample in new Sample?[]{null,At(5),At(10),At(23),At(20) with{Direction=1},
            At(20) with{Owner=owner with{TitleStamp=42}},At(20) with{Window=new(0,0,806,520)},
            At(20) with{Pane=pane with{Percent=20,Id="other"}},At(20) with{Pane=pane with{Percent=20,ViewSize=11}},
            At(20) with{Pane=pane with{Percent=20,Bounds=new(0,0,960,490)}},At(double.NaN),At(double.PositiveInfinity)})
            Check(ReadingExtent.Advance(next,sample,95,45)==null,"discard unstable, reversed or discontinuous scroll evidence");
        Check(ReadingExtent.Advance(null,At(0) with{Pane=pane with{Bounds=new(1,1,40,80)}},0,50)==null&&
            ReadingExtent.Advance(null,At(0) with{Pane=pane with{ViewSize=double.NaN}},0,50)==null,
            "small controls or unreadable extents cannot estimate a document");
        long now=0;
        TaskCadence Start(string goal)=>new(150,()=>now,AttentionTask.Study,goal);
        foreach(var prompt in new[]{"Read this 600-word report","Read the entire document","Leia todo o documento",
            "Read the complete paper and summarize the conclusions","Leia o relatório de 600 palavras"}){
            now=0;
            var clock=Start(prompt);
            Check(clock.CanSample(0)&&!clock.CanSample(1),"eligible full read at top");
            now+=clock.Duration([new(1,50)],400,.5,false,At(0));
            now+=clock.Duration([new(2,45)],400,.5,false,At(10));
            now+=clock.Duration([new(3,45)],400,.5,false,At(20));
            now+=clock.Duration([new(4,45)],400,.5,false,At(30));
            now+=clock.Duration([new(5,45)],400,.5,false,At(40));
            int prior=clock.CalibratedViews;
            var estimate=clock.Plan([new(6,45)],400,.5,false,position:At(50));
            Check(estimate.Calibrated&&clock.CalibratedViews==prior&&clock.NewWords==230,"planning a correction cannot credit an unread view");
            Check(!clock.Plan([new(6,45)],400,.5,true,position:At(50)).Calibrated,"no calibration under uncertainty");
            now+=clock.Duration([new(6,45)],400,.5,false,At(50));
            Check(clock.CalibratedViews==prior+1&&clock.ReadViews==6&&clock.NewWords==275&&clock.CanSample(-1),
                "only finished views advance the forecast");
            clock.Duration([new(7,45)],400,.5,false,null);
            Check(!clock.CanSample(-1)&&!clock.CanSample(0),"loss of progress cannot silently start a new document");
        }
        foreach(var goal in new[]{"Read this article","Read the complete report until the last diagram",
            "Read the full report but skip the preface","Read the analysis and write a 600-word report","Leia apenas a conclusão"})
            Check(!Start(goal).CanSample(0),"no measurement for partial or ambiguous requests");
        Check(Start("Leia todo o relatório").CanSample(0)&&!Start("Leia todo o relatório até a página final").CanSample(0),
            "accented complete and partial reading prompts");
        Frame View(int index){
            using var bitmap=new Bitmap(960,520);
            using(var g=Graphics.FromImage(bitmap)){
                g.Clear(Color.White);
                g.FillRectangle(Brushes.Black,30+index*40,90,16,14);
            }
            return Frame.Encode(bitmap,owner.Window,owner.Pid,new(0,0,960,520));
        }
        foreach(string fault in new[]{"none","stationary","mismatch","same pixels","side pane"}){
            var session=new SessionBehavior(533,()=>now);
            session.Begin("Read the whole article",false,300);
            Sample Probe(int i){
                var at=At(fault=="stationary"?0:i*10);
                var area=fault=="side pane"?new System.Windows.Rect(180,0,780,520):pane.Bounds;
                return at with{Direction=i==0?0:-1,Pane=at.Pane with{Bounds=area,Id=fault=="mismatch"&&i>0?"other":"doc"}};
            }
            session.Observe(owner,View(0),Probe(0));
            session.Target!.Duration([new(1,50)],400,.5,false,Probe(0));
            session.Observe(owner,View(0));
            Check(session.RepeatedPassage&&session.Target.NewWords==50,"identical passive recheck keeps the passage and costs a glance");
            for(int i=1;i<=2;i++){
                session.Acted(new("scroll",X:fault=="side pane"?40:470,Y:220,Amount:-3),new(960,520));
                if(i==1)Check(session.ReadingProbe==-1,"only a pending forward wheel can continue the sampled read");
                session.Observe(owner,View(fault=="same pixels"?0:i),Probe(i));
                Check(!session.RepeatedPassage,"a wheel gesture requires a fresh progress assessment");
                session.Target.Duration([new((ulong)(i+1),45)],400,.5,false,Probe(i));
            }
            Check(session.Cause==(fault=="none"?RecoveryCause.None:RecoveryCause.NoEffect),
                "changed pixels and matching pane movement required to rule out a stationary wheel");
        }
        foreach(bool switchWindow in new[]{true,false}){
            var repeat=new SessionBehavior(533,()=>now);
            repeat.Begin("Read the complete paper",false,300);
            repeat.Observe(owner,View(0),At(0));
            repeat.Target!.Duration([new(1,50)],400,.5,false,At(0));
            repeat.Observe(switchWindow?owner with{TitleStamp=42}:owner,View(switchWindow?0:1));
            Check(!repeat.RepeatedPassage,"changed owner or changed pixels require ordinary reading");
        }
        var s=new SessionBehavior(533,()=>now);
        s.Begin("Read the whole article",false,300);
        Check(s.Target!.CanSample(0),"full reading request recognized");
        s.Begin("Read the whole article",true,300);
        Check(!s.Target!.CanSample(0),"do not reuse a length on resume");
        s.Begin("Compare the full reports",false,300);
        Check(!s.Target!.CanSample(0),"comparison reserves unaffected");
    }
}
