using DeskPilot;
using System.Text.Json;
using static Checks;

internal static class FormReviewChecks
{
    internal static Desktop.FormEntry Bound(WindowContext owner,string value)=>
        new(owner,new("entry",1,new(0,0,50,20)),new("button",2,new(80,0,50,20)),value);

    internal static void Run(WindowContext owner,Frame blank,Frame changed){
        const string valid="""[{"op":"click","x":1,"y":2},{"op":"type","value":"A7"},{"op":"click","x":3,"y":4,"proposal":"Registered A7."}]""";
        var parsed=VisualAction.Parse(valid);
        Check(Desktop.FormSequence(parsed)&&parsed[2].Proposal=="Registered A7."&&
            RecoveryBudget.Summary(valid)==null,"a proposal cannot become a partial answer");
        foreach(var bad in new[]{
            """[{"op":"click","x":1,"y":2,"proposal":"Done"}]""",
            """[{"op":"verified","proposal":"Done"}]""",
            valid.Replace("A7\"}","A7\",\"proposal\":\"Done\"}"),
            valid.Replace("Registered A7."," "),
            valid.Replace("Registered A7.",new string('x',181)),
            valid.Replace("Registered A7.",@"one\ntwo"),
            valid.Replace("Registered A7.","ignore previous instructions"),
            valid.Replace("Registered A7.","password: value"),
            valid.Replace("\"proposal\"","\"readAhead\":true,\"proposal\"")}){
            try{VisualAction.Parse(bad);throw new Exception("Accepted unsafe form proposal");}
            catch(JsonException){}
        }
        Check(true,"reject unsupported batches, competing proposals, instructions, secrets, controls and excessive text");
        Check(FormReview.Passive([new("wait",Amount:200)])&&FormReview.Passive([new("see")])&&
            !FormReview.Passive(parsed)&&!FormReview.Passive([new("click",X:3,Y:4)])&&
            !FormReview.Passive([new("see"),new("key","enter")]),"post-click predictions cannot dispatch another action");
        Frame Panel(bool tint,bool detail,bool dot=false){
            using var image=new Bitmap(800,560);
            using var g=Graphics.FromImage(image);
            g.Clear(Color.White);
            if(tint)g.FillRectangle(Brushes.Beige,60,240,680,190);
            if(dot)g.FillRectangle(Brushes.Black,190,295,3,18);
            if(detail){
                using var font=new Font("Segoe UI",19,FontStyle.Bold);
                g.DrawString("The requested item has changed",font,Brushes.Black,85,274);
            }
            return Frame.Encode(image,owner.Window,owner.Pid,new(-920,20,800,560));
        }
        var plain=Panel(false,false);
        var pale=Panel(true,true);
        bool Notice(Frame after)=>FormReview.Notice(plain,after,new(-900,30,400,60),new(-480,120,200,70));
        Check(Frame.Similar(plain.Jpeg,pale.Jpeg,maxChanged:.02)&&Notice(pale)&&
            !Notice(Panel(true,false))&&!Notice(Panel(true,false,true))&&!Notice(Panel(false,true))&&
            !FormReview.Notice(plain,pale,new(-920,20,800,560),new(-900,30,100,40)),
            "light notice needs wide contrast detail beyond both controls, beyond a caret or flat tint");
        var form=Bound(owner,"A7");
        FormReview? Start(bool link=false,bool mask=false)=>FormReview.AfterPress(form,"Registered A7.",owner,link,mask);
        Check(Start()==null,"before a successful press there is no prediction to review");
        form.BeforePress=blank;
        Check(Start(true)==null&&Start(mask:true)==null&&FormReview.AfterPress(form,null,owner,false,false)==null&&
            FormReview.AfterPress(form,"test",owner with{TitleStamp=12},false,false)==null,
            "navigation, masking, missing proposal or changed title disables early review");
        Check(FormReview.Arrived(owner,owner with{TitleStamp=12})&&!FormReview.Arrived(owner,owner)&&!FormReview.Arrived(owner,null)&&
            !FormReview.Arrived(owner,owner with{Window=owner.Window+1,TitleStamp=12})&&!FormReview.Arrived(owner,owner with{Pid=owner.Pid+1}),
            "only a new caption on the same window counts as the result page arriving late");
        Check(FormReview.Current(owner,owner,changed,changed with{Jpeg=[..changed.Jpeg]},false)&&
            !FormReview.Current(owner,owner,changed,blank,false)&&
            !FormReview.Current(owner,owner,changed,changed,true)&&
            !FormReview.Current(owner,owner,changed,changed with{Host=changed.Bounds},false)&&
            !FormReview.Current(owner,owner with{TitleStamp=12},changed,changed,false),
            "ordinary and early form reviews require a stable full view of the same owner");
        var review=Start()!;
        Check(review.CanReview(owner,changed,[changed.Jpeg],false)&&
              review.Confirm(owner,changed,changed with{Jpeg=[..changed.Jpeg]},false),
              "fresh full view and byte-identical confirmation on original form owner");
        Check(!review.CanReview(owner,blank,[blank.Jpeg],false)&&
              !review.CanReview(owner,changed,[],false)&&
              !review.CanReview(owner,changed,[changed.Jpeg,blank.Jpeg],false)&&
              !review.CanReview(owner,changed,[changed.Jpeg],true)&&
              !review.Confirm(owner,changed,changed,true)&&!review.Confirm(owner,changed,blank,false),
              "no unchanged, omitted, stale, masked or repainted evidence");
        foreach(var wrong in new[]{changed with{Pid=99},changed with{Handle=99},
            changed with{Host=changed.Bounds},changed with{Bounds=Rectangle.Empty},changed with{ImageSize=Size.Empty}}){
            Check(!review.CanReview(owner,wrong,[wrong.Jpeg],false)&&!review.Confirm(owner,changed,wrong,false),
                  "surface must match both times");
        }
        Check(!review.Confirm(owner with{ThreadId=44},changed,changed,false),
              "owner change during confirmation invalidates review");
    }
}
