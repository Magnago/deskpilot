using System.IO;
using System.Diagnostics;
using System.Text.Json;
using DeskPilot;

internal static class FormResponseStudy
{
    static readonly WindowContext Owner=new(1,1,1,1,null);
    static async Task<string> Send(object command,CancellationToken ct){
        Console.WriteLine(JsonSerializer.Serialize(command));
        return await Console.In.ReadLineAsync(ct)??throw new IOException();
    }
    static async Task<Frame> View(CancellationToken ct){
        var data=await Send(new{op="view"},ct);
        if(data.Length>350000)throw new IOException();
        using var stream=new MemoryStream(Convert.FromBase64String(data));
        using var bmp=new Bitmap(stream);
        if(bmp.Size!=new Size(960,600))throw new IOException();
        return Frame.Encode(bmp,1,1,new(0,0,960,600));
    }
    internal static async Task<int> Run(bool old){
        using var deadline=new CancellationTokenSource(TimeSpan.FromSeconds(75));
        var ct=deadline.Token;
        foreach(bool robot in new[]{false,true})
        foreach(var (name,delay,state) in new (string,int,string)[]{
            ("instant",0,"Checked in tray OB-047"),("later",410,"Checked in tray OB-047"),
            ("rejected",160,"Tray OB-047 rejected"),("unchanged",-1,""),
            ("pending",0,"Checking. Please wait."),("repaint",0,"Checked in tray OB-047")}){
            await Send(new{op="init",delay,state},ct);
            var before=await View(ct);
            var review=new FormReview(Owner,before,"Confirmed.",new(68,162,321,82),new(378,162,304,82));
            await Send(new{op="press"},ct);
            var timer=Stopwatch.StartNew();
            long sent=Environment.TickCount64;
            // Same minimum click transition in both arms. Emulate the older
            // title-stable 300 ms floor. No real foreground windows involved.
            if(!robot)await Task.Delay(old?300:90,ct);
            var first=await View(ct);
            var view=old?first:await Observe(review,first,robot,sent,ct);
            bool offered=review.CanReview(Owner,view,[view.Jpeg],false);
            double elapsed=timer.Elapsed.TotalMilliseconds;
            if(name=="repaint")await Send(new{op="change"},ct);
            var last=await View(ct);
            bool stable=offered&&review.Confirm(Owner,view,last,false);
            await Send(new{op="end"},ct);
            Console.WriteLine(JsonSerializer.Serialize(new{op="result",name,robot,old,offered,stable,elapsed}));
            if(!old&&(offered!=(name!="unchanged")||stable!=(name is not ("unchanged" or "repaint"))))return 1;
        }
        return 0;
    }
    static async Task<Frame> Observe(FormReview review,Frame first,bool robot,long sent,CancellationToken ct){
        var scope=new FormFollowup(Owner);
        scope.Submitted(review,sent);
        scope.Begin(Owner);
        async Task<bool> Motion(long since,int ms,CancellationToken token){
            await Send(new{op="motion",ms},token);
            return true;
        }
        return await scope.Observe(scope.Take()!,first,robot,()=>View(ct),()=>{},Motion,ct);
    }
    internal static async Task<int> Faults(){
        using var bmp=new Bitmap(960,600);
        using var g=Graphics.FromImage(bmp);
        g.Clear(Color.White);
        var before=Frame.Encode(bmp,1,1,new(0,0,960,600));
        g.FillRectangle(Brushes.Teal,80,207,650,205);
        var after=Frame.Encode(bmp,1,1,new(0,0,960,600));
        var review=new FormReview(Owner,before,"Test",new(),new());
        var checks=0;
        void Expect(bool ok,string label){
            if(!ok)throw new Exception(label);
            checks++;
            Console.WriteLine("PASS  "+label);
        }
        foreach(bool robot in new[]{false,true}){
            Expect(FormFollowup.Missing(before,before with{Jpeg=[..before.Jpeg]},[new("done","uncertain")],null)&&
                !FormFollowup.Missing(null,before,[new("done","uncertain")],null)&&
                !FormFollowup.Missing(before,before,[new("done","uncertain")],"draft")&&
                !FormFollowup.Missing(before,after,[new("done","uncertain")],null)&&
                !FormFollowup.Missing(before,before,[new("wait",Amount:200)],null),"unchanged first response only");
            var button=new Desktop.Field(false,false,false,false,31,new(21,23,90,40),"submit",false,Button:true);
            var input=new Desktop.Field(true,false,false,false,24,new(21,150,90,40),"edit",false);
            var pressed=new Desktop.FormPress(Owner,new("edit",24,input.Area),new("submit",31,button.Area));
            Expect(pressed.Repeats(Owner,button,new("click"))&&pressed.Repeats(Owner,button,new("doubleClick")),"ordinary repeated press");
            Expect(pressed.Repeats(Owner,button with{Area=new(5,6,50,28)},new("click")),"moved button");
            Expect(pressed.Repeats(Owner,button with{RuntimeId="new"},new("click")),"recreated same button");
            Expect(pressed.Repeats(Owner,button with{RuntimeId="",Identity=0,Button=false},new("click"))&&
                pressed.Repeats(Owner,input with{RuntimeId="window:92"},new("key","enter")),"missing control identity");
            Expect(pressed.Repeats(Owner,input,new("key","enter"))&&pressed.Repeats(Owner,button,new("key","space")),"keyboard resubmission");
            Expect(!pressed.Repeats(Owner,input,new("click"))&&!pressed.Repeats(Owner,input,new("key","tab"))&&
                   !pressed.Repeats(Owner,button with{RuntimeId="other",Identity=73},new("click")),"other form work still possible");
            var guard=new FormFollowup(Owner);
            guard.Submitted(review,Environment.TickCount64);
            guard.Begin(Owner);
            var candidate=guard.Take();
            Expect(candidate==review&&guard.Take()==null,"one offer per observation");
            VisualAction[][] unsafePlans=[[new("click",X:400,Y:212)],[new("key","enter")],[new("type","X")],
                [new("wait",Amount:300),new("click")],[new("zoom")],[new("switch")],[new("paste")]];
            foreach(var plan in unsafePlans)Expect(!guard.Allows(plan),"no extra "+plan[^1].Op);
            guard.More(candidate,before,[new("wait",Amount:350)]);
            guard.Begin(Owner);
            Expect(guard.Take()==review&&!guard.Fresh(before)&&guard.Fresh(after),"only changed evidence after wait");
            guard.More(candidate,after,[new("see")]);
            Expect(guard.Take()==null,"no third offer");
            var resumed=new FormFollowup(guard.Owner);
            Expect(!resumed.Allows([new("click")])&&resumed.Take()==null,"resume preserves read-only scope without proposal");
            try{resumed.Begin(Owner with{TitleStamp=42});throw new Exception();}
            catch(Handoff){Expect(true,"refuse changed destination");}
            try{for(int j=0;j<7;j++)resumed.Begin(Owner);throw new Exception();}
            catch(Handoff){Expect(true,"finite observation limit");}
            guard=new FormFollowup(Owner);
            guard.Submitted(review,Environment.TickCount64);
            using var cts=new CancellationTokenSource();
            int reads=0;
            Task<Frame> Read(){reads++;return Task.FromResult(after);}
            Task<bool> Cancel(long s,int h,CancellationToken t){cts.Cancel();return Task.FromResult(true);}
            try{await guard.Observe(review,before,robot,Read,()=>{},Cancel,cts.Token);throw new Exception();}
            catch(OperationCanceledException){Expect(reads==0,"stop before another read");}
            int calls=0;
            try{
                await guard.Observe(review,before,robot,Read,()=>{if(++calls==2)throw new Handoff("Interrupted");},
                    (_,_,_)=>Task.FromResult(true),default);
                throw new Exception();
            }catch(Handoff){Expect(reads==0,"focus loss during response");}
            var ready=await guard.Observe(review,after,robot,Read,()=>{},null,default);
            Expect(ready==after&&reads==0,"visible result requires no extra poll");
            var fallback=await guard.Observe(review,before,robot,Read,()=>{},(_,_,_)=>Task.FromResult(false),default);
            Expect(fallback==after&&reads==1,"closed motion signal uses a protected read");
        }
        Console.WriteLine($"Form response checks {checks}");
        return 0;
    }
}
