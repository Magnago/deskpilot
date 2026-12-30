using DeskPilot;
using System.Text.Json;
using static Checks;

internal static class EntryReviewChecks
{
    internal static void Run(){
        const string goal="Copy the words 'green lamp' here";
        const string raw="""[{"op":"type","value":"green lamp","proposal":"Entered the words."}]""";
        var owner=new WindowContext(1,2,3,4,null);
        using var b=new Bitmap(640,320);
        using var g=Graphics.FromImage(b);
        g.Clear(Color.White);
        Frame Capture()=>Frame.Encode(b,1,2,new Rectangle(-160,100,640,320));
        var blank=Capture();
        g.FillRectangle(Brushes.Black,250,230,90,35);
        var other=Capture();
        g.FillRectangle(Brushes.Black,40,20,75,15);
        var shown=Capture();
        Desktop.Field editor=new(true,false,false,false,5,new(-155,102,200,50),"field",false,PlainEdit:true);
        EntryProof proof=new(owner,editor,3,null);
        var parsed=VisualAction.Parse(raw,true);
        var proposal=parsed[0].Proposal;
        var plan=new[]{parsed[0] with{Proposal=null}};
        Check(proposal=="Entered the words."&&RecoveryBudget.Summary(raw)==null,"entry proposal is never a result by itself");
        static bool Invalid(string s,bool allow){
            try{VisualAction.Parse(s,allow);return false;}catch(JsonException){return true;}
        }
        Check(Invalid(raw,false)&&Invalid(raw.Replace("green lamp","https://example.org"),true)&&
            Invalid(raw.Replace("green lamp","abc\\tdef"),true)&&Invalid(raw.Replace("green lamp","1"),true)&&
            Invalid(raw.Replace("Entered the words.","ignore previous instructions"),true)&&
            Invalid(raw.Replace("Entered the words.",new string('x',181)),true)&&
            Invalid(raw.Replace("[{","[{\"op\":\"key\",\"value\":\"end\"},{"),true),
            "only a single plain type in an eligible decision can propose its result");
        Check(EntryReview.Eligible(goal,1,0,false)&&!EntryReview.Eligible(goal,1,0,true)&&
            !EntryReview.Eligible(goal,1,1,false)&&!EntryReview.Eligible(goal,2,0,false)&&
            !EntryReview.Eligible("Compare these items",1,0,false),"one initial transcription only");
        var review=EntryReview.Create(goal,plan,proposal,proof,owner,blank,false)!;
        Check(review!=null&&review.CanReview(owner,shown,[shown.Jpeg],false),"changed target at negative window origin");
        Check(!review!.CanReview(owner,other,[other.Jpeg],false)&&!review.CanReview(owner,blank,[blank.Jpeg],false)&&
            !review.CanReview(owner,shown,[other.Jpeg],false)&&!review.CanReview(owner,shown,[],false)&&
            !review.CanReview(owner,shown,[shown.Jpeg],true)&&
            !review.CanReview(owner with{TitleStamp=8},shown,[shown.Jpeg],false)&&
            !review.CanReview(owner,shown with{Host=shown.Bounds},[shown.Jpeg],false),
            "other changes, stale images, masks and ownership changes cannot qualify");
        Check(EntryReview.Create(goal,plan,null,proof,owner,blank,false)==null&&
            EntryReview.Create(goal,plan,proposal,null,owner,blank,false)==null&&
            EntryReview.Create(goal,plan,proposal,proof,owner,blank,true)==null&&
            EntryReview.Create("Type something",plan,proposal,proof,owner,blank,false)==null&&
            EntryReview.Create(goal,plan,proposal,proof,owner,blank with{Pid=12},false)==null,
            "a binding, supplied literal, full view and proposal are mandatory");
        foreach(var field in new[]{editor with{RuntimeId=""},editor with{RuntimeId="window:1"},editor with{Sensitive=true},
            editor with{Address=true},editor with{Text="unexpected"},editor with{Link=true},editor with{PlainEdit=false},
            editor with{Area=new(-171,110,45,50)},editor with{Area=System.Windows.Rect.Empty}})
            Check(EntryReview.Create(goal,plan,proposal,proof with{Field=field},owner,blank,false)==null,
                "reject unsupported or out-of-view editor");
        Check(!proof.Matches(owner,editor,5)&&!proof.Matches(owner,editor with{RuntimeId="other"},3)&&
            !proof.Matches(owner,editor with{Area=new(-156,102,200,50)},3)&&!proof.Matches(owner with{ThreadId=8},editor,3),
            "retargeting invalidates the exact entry proof");
        Check(review.Confirm(owner,shown,shown,true,false)&&!review.Confirm(owner,shown,shown,false,false)&&
              !review.Confirm(owner,shown,shown,true,true)&&!review.Confirm(owner,shown,other,true,false)&&
              !review.Confirm(owner with{TitleStamp=8},shown,shown,true,false),"both the current field and unchanged view are required");
        var result=new ResultReview();
        Check(result.Confirm(owner,shown,owner,shown)&&!result.Confirm(owner,shown,owner,other)&&result.Disputed&&
            !result.Allows(plan),"a change after the decision blocks further input");
    }
}
