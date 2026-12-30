using System.Reflection;
using DeskPilot;

// Invoke both shipped controllers from one test process per version. The old
// path is the capture order used by preview 39, including the missing binding
// when a literal was supplied but no prediction was made.
internal static class ReviewWindowTrial
{
    const BindingFlags Static=BindingFlags.Static|BindingFlags.NonPublic;
    internal static readonly bool Current=typeof(EntryReview).GetMethod("Bind",Static)!=null;
    internal static EntryReview? Bind(string goal,string text,string? proposal,EntryProof proof,
        WindowContext owner,Frame before,bool restricted)=>
        Current?NewBinding(goal,text,proposal,proof,owner,before,restricted):
            EntryReview.Create(goal,[new("type",text)],proposal,proof,owner,before,restricted);
    static EntryReview? NewBinding(string goal,string text,string? proposal,EntryProof proof,
        WindowContext owner,Frame before,bool restricted)=>
        EntryReview.Bind(goal,[new("type",text)],proposal,proof,owner,before,restricted);
    internal static Task Start(HumanInput? hand,string text,EntryCheck? check,CancellationToken stop)=>
        Current?StartCurrent(hand,text,check,stop):InputPacing.Transition(hand==null?Pace.Robot:Pace.Humanized,
            hand,new("type",text),null,Environment.TickCount64,null,stop);
    static Task StartCurrent(HumanInput? hand,string text,EntryCheck? check,CancellationToken stop)=>
        InputPacing.AfterDispatch(hand==null?Pace.Robot:Pace.Humanized,hand,new("type",text),null,
            Environment.TickCount64,null,stop,0,check);
    internal static Task Settle(EntryCheck? check,CancellationToken stop)=>
        Current&&check!=null?Wait(check,stop):Task.CompletedTask;
    static Task Wait(EntryCheck check,CancellationToken stop)=>check.Settle(stop);

    internal static async Task<bool> Confirm(EntryReview? binding,WindowContext owner,Frame shown,
        Func<Task<bool>> exact,Func<Task<Frame>> capture,CancellationToken stop){
        if(binding==null)return ResultReview.SameFrame(shown,await capture());
        if(!Current){
            bool ready=await exact();
            return ready&&binding.Confirm(owner,shown,await capture(),ready,false);
        }
        try{return await NewConfirm(binding,owner,shown,exact,capture,stop);}
        catch(Handoff){return false;}
    }
    static async Task<bool> NewConfirm(EntryReview binding,WindowContext owner,Frame shown,
        Func<Task<bool>> exact,Func<Task<Frame>> capture,CancellationToken stop){
        var fresh=await binding.ConfirmView(exact,capture,()=>{},stop);
        return binding.Confirm(owner,shown,fresh,true,false);
    }
    internal static async Task Rules(){
        var owner=new WindowContext(1,1,1,1,null);
        const string text="green lamp";
        var field=new Desktop.Field(true,false,false,false,1,new(0,0,320,40),"test",false,PlainEdit:true);
        var proof=new EntryProof(owner,field,1,null);
        using var bitmap=new Bitmap(320,100);
        var before=Frame.Encode(bitmap,1,1,new(0,0,320,100));
        EntryReview? BindCase(string goal,bool restricted=false)=>
            Bind(goal,text,null,proof,owner,before,restricted);
        var binding=BindCase("Type 'green lamp' here")!;
        Checks.Check(Current&&binding?.Proposal==null&&binding!=null&&
            BindCase("Type 'green lamp' here",true)==null&&BindCase("Type 'green lamp' then click go")==null&&
            BindCase("Type 'green' here")==null,"unpredicted review stays within the single-literal scope");
        var closed=BindCase("Type 'green lamp' here. Verify the text and say only Ready.",false);
        Checks.Check(closed?.Proposal=="Ready"&&Bind("Type 'green lamp' here. Reply only Ready.",text,"Saved.",proof,owner,before,false)?.Proposal=="Ready"&&
            BindCase("Type 'green lamp' here. Reply only Ready.",true)==null,"requested receipt supersedes prediction but cannot bypass scope");
        var check=new EntryCheck(binding!);
        check.BeginTransition(1000,220);
        Checks.Check(!check.Begin(owner)&&check.Remaining(998)==220&&check.Remaining(1110)==110&&
            check.Remaining(1225)==0&&!check.Begin(owner)&&check.Remaining(1110)==0,
            "first review only, residual transition and no invented prediction");
        var prior=new EntryCheck(binding! with{Proof=proof with{DeliveredAt=925}});
        prior.BeginTransition(1000,220);
        prior.Begin(owner);
        Checks.Check(prior.Remaining(1000)==145&&prior.Remaining(1145)==0,
            "the final editor readback consumes transition time only once");
        bool rejected=false;
        try{check.RequirePassive([new("type",text)]);}catch(Handoff){rejected=true;}
        Checks.Check(rejected,"missing proposal cannot allow another input");
        foreach(string fault in new[]{"none","first","second","cancel","changed","lost","cancel-last"}){
            using var cancel=new CancellationTokenSource();
            int reads=0,views=0;
            string result="accepted";
            try{
                await binding!.ConfirmView(()=>{
                    reads++;
                    if(fault=="cancel-last"&&reads==2)cancel.Cancel();
                    return Task.FromResult(fault switch{"first"=>reads!=1,"second"=>reads!=2,_=>true});
                },()=>{
                    views++;
                    if(fault=="cancel")cancel.Cancel();
                    return Task.FromResult(before);
                },()=>{
                    if(fault=="changed"&&views!=0||fault=="lost"&&reads==2)throw new Handoff("Interrupted");
                },cancel.Token);
            }catch(Handoff){result="rejected";}
            catch(OperationCanceledException){result="cancelled";}
            Checks.Check(result==(fault=="none"?"accepted":fault.StartsWith("cancel")?"cancelled":"rejected")&&
                reads==(fault is "first" or "cancel" or "changed"?1:2)&&views==(fault=="first"?0:1),
                "confirmation brackets protected capture / "+fault);
        }
        foreach(bool robot in new[]{true,false}){
            var s=new SessionBehavior(244);
            s.Begin("Copy the line",false);
            var guard=new EntryCheck(binding!);
            await Start(robot?null:s.Hands,text,guard,default);
            guard.Begin(owner);
            int rest=guard.Remaining(0);
            Checks.Check(robot?rest==0:rest is >=130 and <=300,"passive transition / "+(robot?"Robot":"Human"));
        }
    }
}
