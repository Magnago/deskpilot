using DeskPilot;
using System.Text.Json;

// A controlled clock exercises follow-up boundaries without taking over a desktop.
internal static class ReturnChecks
{
    static readonly WindowContext A=new(21,7,5,1,null),B=A with{Window=22},C=A with{Window=23};
    static Frame Page(int shade){
        using var page=new Bitmap(360,240);
        using var g=Graphics.FromImage(page);
        g.Clear(Color.FromArgb(shade,shade,shade));
        g.FillRectangle(Brushes.DarkSlateBlue,24,15,42,52);
        return Frame.Encode(page,21,1,new(0,0,360,240));
    }
    static JsonElement Hint(SessionBehavior s,string name)=>JsonSerializer.SerializeToElement(s.Hint()).GetProperty(name);
    static bool Has(SessionBehavior s,string name)=>Hint(s,name).ValueKind!=JsonValueKind.Null;
    static readonly VisualAction Tap=new("click",X:36,Y:28);
    static void Check(bool ok,string why){
        if(!ok)failures++;
        Console.WriteLine((ok?"PASS  ":"FAIL  ")+why);
    }
    static int failures;
    internal static int Run(){
        failures=0;
        var a=Page(255);
        var b=a with{Handle=B.Window};
        var c=a with{Handle=C.Window};
        var tiny=Page(253);
        long clock=1;
        SessionBehavior New()=>new(312,()=>clock);
        void File(SessionBehavior s,WindowContext owner,Frame page){
            s.Begin("Find and file",false);s.Observe(owner,page);
            s.Acted(Tap,page.ImageSize);s.Observe(owner,page);s.Reviewed();
        }
        var s=New();
        File(s,A,a);File(s,B,b);File(s,C,c);
        s.Begin("Find current information",false);s.Observe(A,a);
        Check(Has(s,"priorReview")&&Hint(s,"priorReview").GetProperty("presses").GetInt32()==1,
            "A retains its own reviewed work across B and C");
        s.Observe(B,b);
        Check(Has(s,"priorReview"),"B retains a separate review");
        s.Begin("Read",false);s.Observe(A,a);
        Check(!Has(s,"priorReview"),"an observation does not refresh an old review");
        s=New();File(s,A,a);s.Begin("Check",false);s.Observe(A,tiny);
        Check(!Has(s,"priorReview")&&s.ReturnStatus==ReturnCue.ImageChanged&&s.Careful&&!s.AllowApproach,
            "a small same-window change between requests invalidates review and speculative approach");
        s.Observe(A,a);
        Check(!Has(s,"priorReview"),"returning to old pixels cannot resurrect invalidated evidence");
        s=New();File(s,A,a);s.Begin("Find",false);s.Observe(A,a);
        s.Acted(Tap,a.ImageSize);s.Observe(A,a);
        Check(!Has(s,"priorReview"),"new dispatch supersedes the earlier review even on identical pixels");
        s=New();File(s,A,a);s.Begin("Check",false);s.Observe(A with{Pid=44},a);s.Observe(A,a);
        Check(!Has(s,"priorReview"),"recycled handle does not restore a prior review");
        s=New();s.Begin("Draft",false);s.Observe(A,a);
        s.Acted(new("type","private example"),a.ImageSize);
        s.Begin("Read the result",false);s.Observe(A,a);
        Check(s.ReturnStatus==ReturnCue.UncheckedResult&&!s.AllowApproach&&Has(s,"returnVisit"),
            "unobserved text remains pending even when the next task starts in the same window");
        s.Observe(B,b);s.Observe(A,a);s.Acted(new("scroll",Amount:-2),a.ImageSize);
        s.Observe(A,a);s.Reviewed();s.Begin("Inspect",false);s.Observe(A,a);
        Check(Has(s,"returnVisit")&&Hint(s,"returnVisit").GetProperty("edits").GetInt32()==1&&
              Hint(s,"returnVisit").GetProperty("scrolls").GetInt32()==0&&Has(s,"priorReview"),
            "reviewing a later scroll does not erase an earlier unresolved edit");
        Check(!JsonSerializer.Serialize(s.Hint()).Contains("private example"),"no literal in planner summary");
        s=New();File(s,A,a);clock+=600001;s.Begin("Return",false);s.Observe(A,a);
        Check(!Has(s,"priorReview")&&!Has(s,"returnVisit"),"long idle clears all pending and reviewed state");
        s=New();s.Begin("Find",false);s.Observe(A,a);s.Acted(new("type","value"),a.ImageSize);
        s.Observe(B,b);s.Begin("Find",false);s.Observe(A,a);s.Acted(new("paste"),a.ImageSize);
        s.Observe(B,b);
        for(int i=0;i<3;i++){s.Begin("Read",false);s.Observe(B,b);}
        s.Observe(A,a);
        Check(Has(s,"returnVisit")&&Hint(s,"returnVisit").GetProperty("edits").GetInt32()==1,
            "new input cannot extend the lifetime of older unreviewed work");
        s=New();File(s,A,a);s.Begin("Inspect",false);s.Observe(A,a);s.Observe(A,tiny);
        Check(!Has(s,"priorReview")&&s.ReturnStatus==ReturnCue.ImageChanged&&!s.AllowApproach,
            "late change after a matching first look invalidates review");
        s=New();s.Begin("Draft",false);s.Observe(A,a);s.Acted(new("type","x"),a.ImageSize);s.Observe(B,b);
        s.Observe(A with{TitleStamp=55},a);s.Observe(A,a);
        Check(!Has(s,"returnVisit"),"reused title does not restore earlier pending work");
        s=New();File(s,A,a);s.Begin("Check",false);
        for(int i=1;i<=4;i++)s.Observe(A with{Window=A.Window+i},a with{Handle=A.Window+i});
        s.Observe(A,a);
        Check(!Has(s,"priorReview"),"review eviction follows the four-window limit");
        long start=clock;
        s=New();
        // Twenty-four cycles of six requests. Advance the session clock in
        // 15-second steps. This is not elapsed desktop time or a person study.
        for(int i=0;i<24;i++){
            var source=i%2==0?a:tiny;
            clock+=15000;File(s,A,source);
            clock+=15000;File(s,B,b);
            clock+=15000;s.Begin("Draft",false);s.Observe(C,c);
            s.Acted(new("type","private entry"),c.ImageSize);
            clock+=15000;s.Begin("Read",false);s.Observe(A,source);
            bool stable=Has(s,"priorReview")&&s.ReturnStatus==ReturnCue.SameView&&!s.AllowApproach;
            clock+=15000;s.Begin("Inspect",false);s.Observe(B,tiny with{Handle=B.Window});
            bool changed=!Has(s,"priorReview")&&s.ReturnStatus==ReturnCue.ImageChanged&&!s.AllowApproach;
            clock+=15000;s.Begin("Read",false);s.Observe(C,c);
            bool pending=s.ReturnStatus==ReturnCue.UncheckedResult&&Has(s,"returnVisit")&&
                Hint(s,"returnVisit").GetProperty("edits").GetInt32()==1&&!s.AllowApproach;
            s.Observe(C,c);
            bool cautious=s.ReturnStatus==ReturnCue.None&&!s.AllowApproach&&!Has(s,"priorChange");
            Console.WriteLine($"Cycle {i+1} requests={s.Requests} seconds={(clock-start)/1000} stable={stable} changed={changed} pending={pending} second={cautious}");
            if(!stable||!changed||!pending||!cautious)failures++;
        }
        Console.WriteLine($"Return audit failures {failures}");
        return failures==0?0:1;
    }
}
