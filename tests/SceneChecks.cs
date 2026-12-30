using DeskPilot;
using System.IO;
using System.Text.Json;

internal static class SceneChecks
{
    static readonly WindowContext Owner=new(1,1,1,1,null);
    static readonly Size Size=new(768,576);
    static Frame Sample(int zone,int side=0,bool distract=false,int background=255,int scale=1){
        using var page=new Bitmap(Size.Width*scale,Size.Height*scale);
        using(var g=Graphics.FromImage(page)){
            g.Clear(Color.FromArgb(background,background,background));
            g.ScaleTransform(scale,scale);
            int x=(zone-1)%4*192,y=(zone-1)/4*192;
            g.FillRectangle(Brushes.Black,x+24+side*96,y+48,48,96);
            if(distract){
                int other=(zone+5)%12;
                g.FillRectangle(Brushes.Navy,other%4*192+24,other/4*192+24,144,144);
            }
        }
        return Frame.Encode(page,1,1,new(0,0,page.Width,page.Height));
    }
    static JsonElement Hint(SessionBehavior s)=>JsonSerializer.SerializeToElement(s.Hint());
    static VisualAction Click(int zone)=>new("click",X:(zone-1)%4*192+48,Y:(zone-1)/4*192+96);

    // Reproduce the 8.7 comparison on exactly the same encoded images.
    static int[] OldMap(Frame view){
        using var stream=new MemoryStream(view.Jpeg);
        using var image=new Bitmap(stream);
        int[] totals=new int[12];
        for(int i=0;i<12;i++){
            for(int p=0;p<64;p++){
                var c=image.GetPixel((int)((i%4+(p%8+.5)/8)*image.Width/4),
                    (int)((i/4+(p/8+.5)/8)*image.Height/3));
                totals[i]+=c.R+c.G+c.B;
            }
            totals[i]/=64*24;
        }
        return totals;
    }
    internal static void Run(){
        int cases=0,missed=0,localized=0,stable=0;
        foreach(int scale in new[]{1,2}){
            for(int zone=1;zone<=12;zone++){
                var view=Sample(zone,scale:scale);
                var moved=Sample(zone,1,scale:scale);
                var noise=Sample(zone,background:252,scale:scale);
                var before=new SceneMap(view);
                if(OldMap(view).Zip(OldMap(moved),(a,b)=>Math.Abs(a-b)).Sum()<=18)missed++;
                if(new SceneMap(moved).Changes(before).SequenceEqual(new[]{zone}))localized++;
                if(new SceneMap(noise).Matches(before))stable++;
                cases++;
            }
        }
        Console.WriteLine($"Synthetic relocations: {cases}, 8.7 missed {missed}, preview localized {localized}, small brightness changes ignored {stable}");
        Checks.Check(missed>0&&localized==cases&&stable==cases,"distinguish rearrangement from brightness noise in all regions at two capture scales");

        var a=Sample(1);var b=Sample(1,1);var banner=Sample(1,distract:true);
        SessionBehavior Start(){
            var state=new SessionBehavior(17,()=>1);
            state.Begin("Find the sample",false);
            state.Observe(Owner,a);
            return state;
        }
        var s=Start();
        int wait=s.Attention(1500,1);
        for(int i=0;i<30;i++)s.Observe(Owner,a);
        Checks.Check(s.Visits==1&&s.Attention(1500,1)==wait,"thirty reviews do not train familiarity");
        s.Acted(Click(1),Size);s.Observe(Owner,banner);
        Checks.Check(Hint(s).GetProperty("feedback").GetString()=="ChangeElsewhere","repaint elsewhere is reported separately");
        s.Acted(Click(1),Size);s.Observe(Owner,a);
        Checks.Check(s.Rethink&&s.Visits==1&&Hint(s).GetProperty("priorChange").ValueKind==JsonValueKind.Null,"a flashing banner cannot reward an ineffective click");
        s.Acted(Click(1),Size);s.Observe(Owner,b);
        Checks.Check(!s.Rethink&&s.Cause==RecoveryCause.None,"local response restores normal review after a false start");

        s=Start();
        s.Acted(Click(1),Size);s.Observe(Owner,a);
        s.Acted(Click(1) with{X=144},Size);s.Observe(Owner,a);
        Checks.Check(!s.Rethink,"two distinct controls in the same region are not a repeated click");
        s.Observe(Owner,b);
        Checks.Check(Hint(s).GetProperty("feedback").GetString()=="DelayedChange","late updates trigger inspection without rewarding the earlier action");
        s.Observe(Owner,a);
        s.Acted(Click(1) with{X=144},Size);s.Observe(Owner,a);
        Checks.Check(!s.Rethink,"a delayed local response breaks the unchanged streak");
        var wheel=new VisualAction("scroll",X:48,Y:96,Amount:-3);
        var compare=new SessionBehavior(51);
        compare.Begin("Compare the three reports",false,30);
        compare.Observe(Owner,Sample(3));
        compare.Acted(wheel,Size);
        Checks.Check(compare.ReadingDirection==0,"requesting a scroll is not evidence of movement");
        compare.Observe(Owner,Sample(12));
        Checks.Check(compare.ReadingDirection==-1,"a changed viewport supplies direction");
        compare.Acted(wheel,Size);
        compare.Observe(Owner,Sample(12));
        Checks.Check(compare.ReadingDirection==0,"unchanged pixels invalidate the previous scroll");
        compare.Acted(wheel,Size);
        compare.Observe(Owner,Sample(3));
        compare.Trouble(RecoveryCause.Layout);
        Checks.Check(compare.ReadingDirection==0,"uncertainty invalidates direction");
        compare.Begin("Compare again",false,15);
        Checks.Check(compare.ReadingDirection==0,"no wheel forecast crosses requests");
        s.Acted(wheel,Size);s.Observe(Owner,a);
        s.Acted(wheel with{Amount=3},Size);s.Observe(Owner,a);
        Checks.Check(!s.Rethink,"reversing scroll direction is a different attempt");
        s.Acted(wheel with{Amount=3},Size);s.Observe(Owner,a);
        Checks.Check(s.Rethink,"repeated unproductive scrolling requests a new strategy");
        foreach(int direction in new[]{-1,1}){
            s=Start();
            foreach(int ticks in new[]{-7,2,1}){
                s.Acted(wheel with{Amount=ticks*direction},Size);
                s.Observe(Owner,a);
            }
            Checks.Check(!s.Rethink&&!s.Careful,"coarse scroll, reversal and fine adjustment are three different gestures "+direction);
            s.Acted(wheel with{Amount=direction},Size);s.Observe(Owner,a);
            Checks.Check(s.Rethink&&s.Cause==RecoveryCause.NoEffect,"a second identical fine gesture still requests review "+direction);
        }

        s=Start();s.Acted(Click(1),Size);s.Acted(Click(1),Size);s.Observe(Owner,b);
        Checks.Check(Hint(s).GetProperty("feedback").GetString()=="CheckBatch","one screen comparison cannot assign credit within a batch");
        s.Observe(Owner,a);
        Checks.Check(Hint(s).GetProperty("priorChange").ValueKind==JsonValueKind.Null,"batch does not teach a shortcut");
        s=Start();s.Acted(Click(1),Size);s.Observe(Owner,b);s.Observe(Owner,a);
        Checks.Check(Hint(s).GetProperty("priorChange").GetString()=="click in region 1","a single local change is remembered");
        s.Observe(Owner,Sample(1,background:252));
        Checks.Check(Hint(s).GetProperty("priorChange").ValueKind==JsonValueKind.Null,
            "coarse familiarity cannot supply a click hint on different pixels");
        s.Begin("Read the sample",false);s.Observe(Owner,a);
        Checks.Check(Hint(s).GetProperty("priorChange").ValueKind==JsonValueKind.Null,"previous click history does not transfer to another task category");
        s=Start();
        for(int pair=0;pair<2;pair++){
            s.Acted(Click(1),Size);s.Observe(Owner,b);
            s.Acted(Click(1) with{X=144},Size);s.Observe(Owner,a);
            Checks.Check(s.Rethink==(pair==1),pair==0?"allow a normal return visit":"a repeated two-view loop prompts reassessment");
        }
        Checks.Check(s.Careful&&s.Cause==RecoveryCause.RepeatedRoute&&s.Advice.Contains("alternated"),"navigation loop retains a specific explanation");
        s.Acted(new("type",Value:"sample"),Size);s.Observe(Owner,b);
        Checks.Check(!s.Rethink,"a different productive action breaks the repeated route");
        s=Start();
        for(int i=0;i<6;i++){
            s.Acted(wheel with{Amount=i%2==0?3:-3},Size);
            s.Observe(Owner,i%2==0?b:a);
        }
        Checks.Check(!s.Rethink,"reading back and forth is not treated as a repeated navigation loop");
        s=Start();s.Acted(Click(1),Size);s.Observe(Owner,b);s.Reviewed();
        s.Begin("Check the same case",false);s.Observe(Owner,b);
        var summary=Hint(s).GetProperty("priorReview");
        Checks.Check(summary.GetProperty("presses").GetInt32()==1&&summary.GetProperty("task").GetString()=="Locate","same-window follow-up retains reviewed dispatch counts only");
        s.Observe(Owner with{TitleStamp=8},b);
        Checks.Check(Hint(s).GetProperty("priorReview").ValueKind==JsonValueKind.Null,"do not send another window's history as contextual evidence");
        s.Begin("Go back",false);s.Observe(Owner,b);
        Checks.Check(s.NeedsOrientation&&Hint(s).GetProperty("priorReview").ValueKind==JsonValueKind.Null,"switching windows between goals reorients and older reviews expire");
        var other=Owner with{Window=2};
        var otherFrame=b with{Handle=other.Window};
        s=Start();
        s.Acted(new("type","sample"),Size);s.Observe(Owner,a);
        s.Acted(new("switch",Slot:2),default);s.Observe(other,otherFrame);
        s.Acted(Click(1),Size);s.Observe(other,otherFrame);s.Reviewed();
        s.Begin("Check the two drafts",false);s.Observe(other,otherFrame);
        var local=Hint(s).GetProperty("priorReview");
        Checks.Check(local.GetProperty("edits").GetInt32()==0&&local.GetProperty("presses").GetInt32()==1,
            "review separates a first draft edit from a second window click");
        s.Observe(Owner,b);
        var hint=Hint(s);
        Checks.Check(s.ReturnStatus==ReturnCue.LayoutChanged&&s.NeedsOrientation&&s.Careful&&!s.AllowApproach&&
            hint.GetProperty("windowComparison").GetProperty("inspectRegions")[0].GetInt32()==1&&
            hint.GetProperty("returnVisit").GetProperty("edits").GetInt32()==1,
            "the returning draft retains its edit count and localizes a changed area");
        s.Reviewed();
        s.Begin("Look again",false);s.Observe(Owner,b);
        Checks.Check(Hint(s).GetProperty("priorReview").ValueKind==JsonValueKind.Null&&
            Hint(s).GetProperty("returnVisit").ValueKind!=JsonValueKind.Null,
            "a review without local actions cannot clear a different request's work");
        s.Observe(other,otherFrame);s.Observe(Owner,b);
        Checks.Check(s.ReturnStatus==ReturnCue.SameView&&!s.AllowApproach&&s.NeedsOrientation,
            "an unchanged return still requires a fresh decision");
        s.Observe(Owner,b);
        Checks.Check(s.ReturnStatus==ReturnCue.None,"a second look does not repeat a return hint");
        s=Start();s.Observe(other,otherFrame);s.Observe(Owner,Sample(1,background:252));
        Checks.Check(s.ReturnStatus==ReturnCue.ImageChanged,"a small difference stays uncertain without inventing a layout change");
        s=Start();s.Acted(new("type","not sent to memory"),Size);
        s.Acted(new("switch",Slot:2),default);s.Observe(other,otherFrame);s.Reviewed();s.Observe(Owner,a);
        Checks.Check(s.ReturnStatus==ReturnCue.UncheckedResult&&s.Careful&&!Hint(s).ToString().Contains("not sent"),
            "return after input without observation requires review and never stores the literal");
        s=Start();s.Observe(other,otherFrame);s.Observe(Owner with{TitleStamp=41},a);
        Checks.Check(s.ReturnStatus==ReturnCue.None,"a retitled window cannot inherit the previous document comparison");
        s=Start();for(int i=2;i<=5;i++)s.Observe(Owner with{Window=i},a with{Handle=i});
        s.Observe(Owner,a);
        Checks.Check(s.ReturnStatus==ReturnCue.None,"only four recent window comparisons survive");
        s=Start();s.Observe(other,otherFrame);
        for(int i=0;i<4;i++){s.Begin("Inspect",false);s.Observe(other,otherFrame);}
        s.Observe(Owner,a);
        Checks.Check(s.ReturnStatus==ReturnCue.None,"old comparison state expires after three follow-ups");
        using(var scope=new VisionSession(Provider.Offline){StudyWindows=[Owner,other]}){
            Checks.Check(scope.InStudyScope(Owner)&&scope.InStudyScope(other)&&
                !scope.InStudyScope(other with{TitleStamp=9})&&!scope.InStudyScope(other with{Pid=99})&&
                !scope.InStudyScope(Owner with{Window=10}),"the multi-window study rejects unrelated or changed owners");
        }
        s=Start();s.Acted(Click(1),Size);s.Observe(Owner with{TitleStamp=5},b);
        Checks.Check(s.NeedsOrientation,"new window warrants orientation even after a single click");s.Observe(Owner,a);
        Checks.Check(Hint(s).GetProperty("priorChange").ValueKind==JsonValueKind.Null&&s.Visits==1,"window switches cannot train a shortcut");
    }
}
