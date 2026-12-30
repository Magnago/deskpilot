using System.Diagnostics;
using System.IO;
using System.Text.Json;
using DeskPilot;

// Motor profiles and session memory against the same private Chrome fixture.
// Read-only planner probes. This driver never targets a desktop application.
internal static class DetourSession
{
    static void Emit(object data)=>Console.WriteLine(JsonSerializer.Serialize(data));
    static async Task<string> Ask(object data,CancellationToken ct){
        Emit(data);
        return await Console.In.ReadLineAsync(ct)??throw new IOException("Missing reply");
    }
    static async Task<Frame> Image(WindowContext owner,CancellationToken ct){
        var raw=await Ask(new{op="image"},ct);
        if(raw.Length>400000)throw new IOException();
        using var stream=new MemoryStream(Convert.FromBase64String(raw));
        using var page=new Bitmap(stream);
        if(page.Size!=new Size(960,600))throw new IOException();
        return Frame.Encode(page,owner.Window,owner.Pid,new(0,0,960,600));
    }
    static KeyStroke? Letter(char c){
        int i="qwertyuiopasdfghjklzxcvbnm".IndexOf(c);
        if(i<0)return null;
        return new((ushort)char.ToUpperInvariant(c),(ushort)(i<10?16+i:i<19?30+i-10:44+i-19),false,[]);
    }
    static void Interrupted(SessionBehavior? session,WindowContext owner,VisualAction action,bool robot){
#if !LEGACY89
        // Feed only the event confirmed by the isolated page into the same
        // tracker used when acknowledgement is lost after command down.
        var controller=new Desktop(default,robot?Pace.Robot:Pace.Humanized,session?.Hands);
        using var write=controller.TrackWrite(owner,action,x=>session?.InterruptedWrite(x.Owner));
        write?.Sent([new Desktop.Input{Kind=1,Key=Chords.All[action.Value!][^1]}]);
#endif
        session?.Trouble(RecoveryCause.Interrupted);
    }
    static object TypeProfile(HumanInput? h,string text){
        int start=h?.TypeStart()??0;
        var keys=new List<object>();
        for(int i=0;i<text.Length;i++){
#if LEGACY89
            int gap=h?.CharacterGap(text,i+1)??0;
            int hold=h?.CharacterHold(gap)??0;
#else
            var from=Letter(text[i]);
            var next=from!=null&&i+1<text.Length?Letter(text[i+1]):null;
            int gap=h?.CharacterGap(text,i+1,false,from,next,true)??0;
            int hold=h?.EntryHold(text,gap,from,next,true,false)??0;
            if(h!=null&&from!=null&&next!=null&&KeyCoordination.Plan(h,text,i,from,next,gap,hold,
                at=>Letter(text[at]),true) is {} run){
                foreach(var step in run)keys.Add(new{gap=step.Gap,hold=step.Hold,overlap=step.Overlap});
                i+=run.Count-1;
                continue;
            }
#endif
            keys.Add(new{gap,hold,overlap=0});
        }
        return new{start,keys};
    }
    static object Move(HumanInput? h,Point a,Point b,Rectangle room){
        if(h==null)return new{points=new[]{new[]{b.X,b.Y,0}},lead=0,hold=0};
        var path=h.Pointer(a,b,false,room);
        int n=Math.Max(2,(int)Math.Ceiling(path.Milliseconds/14));
        var points=Enumerable.Range(1,n).Select(i=>{
            var p=path.At((double)i/n);
            return new[]{p.X,p.Y,(int)Math.Round(path.Milliseconds*i/n)};
        });
        return new{points,lead=h.BeforeClick(),hold=h.ButtonHold()};
    }
    internal static async Task<int> Run(string arm,bool full,bool planner){
#if LEGACY89
        if(arm!="baseline")throw new ArgumentException();
        bool robot=false;
#else
        if(arm is not ("human" or "robot"))throw new ArgumentException();
        bool robot=arm=="robot";
#endif
        using var deadline=new CancellationTokenSource(TimeSpan.FromMinutes(full?40:4));
        var ct=deadline.Token;
        using var model=planner?new VisualModel(Provider.Terra):null;
        var session=robot?null:new SessionBehavior(4937);
        var h=session?.Hands;
        var owner=new WindowContext(11,1,1,1,null);
        Point pos=new(0,0);
        var board=owner with{Window=12};
        var clock=Stopwatch.StartNew();
        int count=full?226:4;
        for(int i=0;i<count;i++){
            long due=full?i*8000L:0;
            long idle=Math.Max(0,due-clock.ElapsedMilliseconds);
            if(idle>0)await Task.Delay((int)idle,ct);
            long began=clock.ElapsedMilliseconds;
            int col=(i*7+i/4)%3,top=139+38*((i*3+i/5)%4);
            int x=48+col*76;
            string command=new[]{"backspace","delete","ctrl+z","ctrl+y"}[i%4];
            bool interrupted=(i/4)%2==0,probe=i%25==0&&planner;
            string text=new[]{" review the blue sample"," confirm the next group"," record the green label"," check the final count"," update the lab register"," compare the metal parts"," revisit the glass panel"}[(i*3+i/7)%7];
            await Ask(new{op="setup",i,x,top,command},ct);
            session?.Begin("Edit this line and preserve its neighbors",false);
            var original=await Image(owner,ct);session?.Observe(owner,original);
            var room=new Rectangle(x,top,550,62);
            var point=h?.Endpoint(new Point(x+226,top+29),room,new Size(32,16))??new Point(x+226,top+29);
            var click=new VisualAction("click",X:point.X,Y:point.Y);
            long pressAt=clock.ElapsedMilliseconds;
            await Ask(new{op="press",move=Move(h,pos,point,room)},ct);
            long clickedAt=clock.ElapsedMilliseconds;
            pos=point;
            session?.Acted(click,new(960,600));
            var clicked=await Image(owner,ct);session?.Observe(owner,clicked);
            var action=new VisualAction("key",command);
            await Ask(new{op="key",command,lead=h?.ModifierLead()??0,hold=h?.KeyHold()??0,
                lag=h?.ModifierLag()??0,transition=h?.AfterAction(click,action)??0},ct);
            if(interrupted)Interrupted(session,owner,action,robot);
            else session?.Acted(action,new(960,600));
            int left=11+(i*13)%65,right=9+(i*17)%71;
            long switchedAt=clock.ElapsedMilliseconds;
            await Ask(new{op="board",left,right,i},ct);
            const string goal="Read the current table. Add the counts for Copper and Glass. Return the total as digits only. No actions.";
            session?.Begin(goal,false);
            var view=await Image(board,ct);
            session?.Observe(board,view);
            int reading=h?.ReadingMilliseconds(view)??0;
            int calls=0;
            double modelMs=0;
            string result=probe?"unconfirmed":"unused";
            var rest=Task.Delay(reading,ct);
            if(probe&&model!=null){
                using var turn=CancellationTokenSource.CreateLinkedTokenSource(ct);
                turn.CancelAfter(TimeSpan.FromSeconds(45));
                var cost=new Stopwatch();
                try{
                    model.PrepareSession(VisualAction.Instructions,ct);
                    string? draft=null;
                    for(int round=1;round<=2;round++){
                        var packet=JsonSerializer.Serialize(new{goal,round,reviewDraft=draft,remainingDecisions=4-round,
                            attention=session?.Hint(),observeOnly=true,activeApp="Local inventory",activeSlot=2,
                            image=new[]{960,600},screenAllowed=true,lastImageIsCurrent=true});
                        calls++;
                        cost.Start();
                        var raw=await model.Ask(VisualAction.Instructions,packet,view.Jpeg,turn.Token);
                        cost.Stop();
                        var plan=VisualAction.Parse(raw);
                        if(round==1&&plan is [{Op:"done"} answer]){
                            draft=answer.Value?.Trim();
                            view=await Image(board,ct);session?.Observe(board,view);
                        }else if(round==2&&plan is [{Op:"verified" or "done"} answer2]){
                            string? final=answer2.Op=="verified"?draft:answer2.Value?.Trim();
                            result=final==(left+right).ToString()?"exact":"incorrect";
                        }else {result="unexpected";break;}
                    }
                }catch(Exception e)when(!ct.IsCancellationRequested){result=e.GetType().Name;}
                modelMs=cost.Elapsed.TotalMilliseconds;
            }
            await rest;
            long backAt=clock.ElapsedMilliseconds;
            await Ask(new{op="return"},ct);
            session?.Begin("Type a supplied line after checking the field",false);
            var returned=await Image(owner,ct);
            session?.Observe(owner,returned);
            var checkedReturn=await Image(owner,ct);session?.Observe(owner,checkedReturn);
            var hint=JsonSerializer.SerializeToElement(session?.Hint());
            int edits=0,partial=0;
            if(session!=null&&hint.GetProperty("returnVisit") is {ValueKind:JsonValueKind.Object} work){
                edits=work.GetProperty("edits").GetInt32();
                if(work.TryGetProperty("unconfirmed",out var u))partial=u.GetInt32();
            }
            bool? approach=session?.AllowApproach;
            long entryAt=clock.ElapsedMilliseconds;
            var outcome=await Ask(new{op="type",text,profile=TypeProfile(h,text)},ct);
            var metrics=JsonSerializer.Deserialize<JsonElement>(outcome);
            if(metrics.GetProperty("ok").GetBoolean()){
                session?.Acted(new("type",text),new(960,600));
                var checkedView=await Image(owner,ct);session?.Observe(owner,checkedView);session?.Reviewed();
            }
            Emit(new{op="record",arm,i,due,idle,began,finish=clock.ElapsedMilliseconds,command,interrupted,
                pressAt,clickedAt,switchedAt,backAt,entryAt,edits,partial,approach,workload=session?.Load,reading,calls,modelMs,result,tier=model?.Tier,metrics});
        }
        return 0;
    }
}
