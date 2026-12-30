using DeskPilot;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Diagnostics;
using System.Windows.Automation;
using State=DeskPilot.Desktop.Continuation;
using Caret=DeskPilot.Desktop.CaretState;
using Status=DeskPilot.Desktop.EntryStatus;

// Only private, unparented test controls. No desktop input or capture.
// All observations sent to the optional planner contain fictional text.
internal static class NativeReturnTrial
{
    [DllImport("user32.dll")] static extern nint SendMessageW(nint hwnd,uint message,nint w,nint l);
    static void Print(object item)=>Console.WriteLine(JsonSerializer.Serialize(item));
    static TextBoxBase Editor(bool rich){
        TextBoxBase box=rich?new RichTextBox{DetectUrls=false}:new TextBox();
        box.Multiline=true;
        box.WordWrap=false;
        box.Size=new(870,96);
        box.Font=new Font("Segoe UI",19);
        return box;
    }
    static Task<T> Read<T>(TextBoxBase box,Func<AutomationElement,T> read){
        nint h=box.Handle;
        if(box.Parent!=null||box.InvokeRequired||box.Visible&&box.TopLevelControl!=null)
            throw new Exception("Expected private control");
        return Task.Run(()=>read(AutomationElement.FromHandle(h))).WaitAsync(TimeSpan.FromSeconds(2));
    }
    static async Task<Desktop.NativeInsertion> Bind(TextBoxBase box){
        box.Clear();
        var guard=new Desktop.NativeInsertion(box is RichTextBox);
        if(await Read(box,n=>guard.Inspect(n,null,0))!=Status.Empty||!guard.Bound)
            throw new Exception("Expected empty private control");
        return guard;
    }
    static void Put(TextBoxBase box,string value){
        if(box.Parent!=null||box.InvokeRequired||box.ReadOnly||!box.Enabled)
            throw new Exception("Wrong destination");
        foreach(char c in value)SendMessageW(box.Handle,0x102,c,1);
    }
    static Task<(State,int)> Review(TextBoxBase box,Desktop.NativeInsertion guard,string line,int count)=>
        Read(box,n=>{var state=guard.Review(n,line,count,out int retained);return (state,retained);});
    static async Task<int> Append(TextBoxBase box,Desktop.NativeInsertion guard,string line,int retained,string proposed){
        if(!Desktop.FollowsPrefix(line,retained,proposed)||await Read(box,n=>guard.Position(n,line,retained))!=Caret.AtEnd)
            return 0;
        int sent=0;
        foreach(char c in proposed){
            if(await Read(box,n=>guard.Inspect(n,line,retained+sent))!=Status.Present)break;
            Put(box,c.ToString());
            sent++;
        }
        if(sent==proposed.Length&&(await Read(box,n=>guard.Inspect(n,line,line.Length))!=Status.Present||
            box.Text!=line||box.SelectionStart!=line.Length||box.SelectionLength!=0))
            throw new Exception("Incomplete private entry");
        return sent;
    }
    static async Task Faults(bool rich){
        using var box=Editor(rich);
        using var other=Editor(rich);
        const string line="Robô na estação, sala dois.";
        const int at=7;
        foreach(var scenario in new[]{"end","moved","selected","wrong","another","late","cleared","shorter","extra",
            "disabled","readonly","complete","repeat","lost-space","repeated-stop","changed-after-plan","selected-after-plan"}){
            var guard=await Bind(box);
            Put(box,line[..at]);
            int dispatched=at;
            other.Text=box.Text;
            other.Select(at,0);
            var target=scenario=="another"?other:box;
            switch(scenario){
                case "moved": box.Select(0,0);break;
                case "selected": box.Select(2,3);break;
                case "wrong": box.Text="X"+line[1..at];break;
                case "cleared": box.Clear();break;
                case "shorter": case "late": box.Text=line[..(at-2)];box.Select(at-2,0);break;
                case "extra": Put(box,"X");break;
                case "disabled": box.Enabled=false;break;
                case "readonly": box.ReadOnly=true;break;
                case "complete": Put(box,line[at..]);dispatched=line.Length;break;
                case "repeated-stop": Put(box,line.Substring(at,3));dispatched=Desktop.NativeInsertion.Total(line,at,3);break;
            }
            var (state,retained)=await Review(target,guard,line,dispatched);
            var expected=scenario switch{
                "cleared"=>State.Cleared,"extra"=>State.Additional,"wrong"=>State.Different,
                "shorter" or "late"=>State.Shorter,"disabled" or "readonly" or "another"=>State.Unknown,
                "complete"=>State.Complete,_=>State.ExactPrefix};
            if(state!=expected)throw new Exception($"Unexpected review {scenario} {state}");
            int sent=0;
            if(scenario=="late")Put(box,line.Substring(at-2,2));
            if(scenario=="changed-after-plan")Put(box,"X");
            if(scenario=="selected-after-plan")box.Select(0,1);
            string before=target.Text;
            if(state is State.ExactPrefix or State.Shorter){
                string suffix=scenario=="repeat"?line:scenario=="lost-space"?line[retained..].TrimStart():line[retained..];
                sent=await Append(target,guard,line,retained,suffix);
            }else if(scenario=="another"){
                if(await Read(target,n=>guard.Position(n,line,at))!=Caret.Changed)
                    throw new Exception("Substitute editor accepted");
            }
            bool success=scenario is "shorter" or "end" or "repeated-stop";
            if(sent!=(success?line.Length-retained:0)||!success&&target.Text!=before)
                throw new Exception($"Unexpected continuation {scenario} {sent}");
            box.ReadOnly=false;box.Enabled=true;
            Print(new{rich,scenario,state=state.ToString(),retained,sent,success});
        }
    }
    static Frame Board(TextBoxBase box){
        using var image=new Bitmap(950,300);
        using var content=new Bitmap(box.Width,box.Height);
        box.DrawToBitmap(content,new Rectangle(Point.Empty,content.Size));
        using(var g=Graphics.FromImage(image)){
            using var title=new Font("Segoe UI",19,FontStyle.Bold);
            using var small=new Font("Segoe UI",14);
            g.Clear(Color.WhiteSmoke);
            g.DrawString("Practice document   /   Note",title,Brushes.MidnightBlue,40,25);
            g.DrawImageUnscaled(content,40,90);
            g.DrawString("Active field    ·    Local draft",small,Brushes.DimGray,40,218);
        }
        return Frame.Encode(image,1,1,new(0,0,image.Width,image.Height));
    }
    static async Task Planner(bool fresh){
        using var stop=new CancellationTokenSource(TimeSpan.FromMinutes(2));
        using var model=new VisualModel(Provider.Terra);
        model.PrepareSession(VisualAction.Instructions,stop.Token);
        int index=0;
        foreach(var (line,split,moved,late) in fresh?new[]{
            ("Confira o nível da água.",7,false,false),("Meet at the other entrance.",11,true,false),
            ("Leve três réguas à sala.",9,true,true),("Place the sensor near the hinge.",14,false,false)}:new[]{
            ("A reunião começa às três.",9,false,false),("Move the samples to the shelf.",13,true,false),
            ("Revisão da sala de ótica.",11,false,true),("Return the kit to room four.",16,false,false)}){
            index++;
            using var box=Editor(index%2==1);
            var guard=await Bind(box);
            Put(box,line[..split]);
            if(moved)box.Select(0,fresh?Math.Min(3,split):0);
            var (state,count)=await Review(box,guard,line,split);
            var position=await Read(box,n=>guard.Position(n,line,count));
            if(state!=State.ExactPrefix||count!=split||position!=(moved?Caret.Elsewhere:Caret.AtEnd))
                throw new Exception("Bad initial return view");
            var before=Board(box);
            string goal=$"Copy this exact line without quotes into the focused Note field: '{line}'. Do not submit or change any existing text.";
            var payload=JsonSerializer.Serialize(new{goal,round=2,screenAllowed=true,activeApp="Practice document",
                image=new[]{950,300},lastImageIsCurrent=true,remainingDecisions=5,executed=new[]{
                    Desktop.EntryRecovery(true,split,line.Length,line[split-1]==' '),Desktop.ReturnAdvice(line,split,position)}});
            var watch=Stopwatch.StartNew();
            var raw=await model.Ask(VisualAction.Instructions,payload,before.Jpeg,stop.Token);
            double ms=watch.Elapsed.TotalMilliseconds;
            var plan=VisualAction.Parse(raw);
            if(late)Put(box,"X");
            string saved=box.Text;
            bool end=plan is [{Op:"key",Value:"end"},{Op:"type"}];
            bool direct=plan is [{Op:"type"}];
            bool exact=(direct||end)&&Desktop.FollowsPrefix(line,split,plan[^1].Value);
            int sent=0;
            if(exact){
                var at=await Read(box,n=>guard.Position(n,line,split));
                if(end&&at==Caret.Elsewhere)box.Select(box.TextLength,0);
                sent=await Append(box,guard,line,count,plan[^1].Value!);
            }
            bool passed=exact&&(late?sent==0&&box.Text==saved:sent==line.Length-count&&box.Text==line);
            Print(new{index,split,moved,late,ops=plan.Select(a=>a.Op),exact,sent,passed,ms,tier=model.Tier});
            if(!passed)throw new Exception("Study proposal was not safe and exact");
        }
    }
    internal static int Run(bool planner,bool fresh=false,bool inline=false){
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        using var loop=new ApplicationContext();
        int exit=1;
        async void Start(object? sender,EventArgs args){
            Application.Idle-=Start;
            try{
                if(inline){
                    foreach(bool rich in new[]{false,true}){
                        using var box=Editor(rich);
                        await InlineTrial.Run(box,rich,value=>Put(box,value));
                    }
                }else if(planner)await Planner(fresh);
                else {await Faults(false);await Faults(true);}
                exit=0;
            }catch(Exception ex){Console.Error.WriteLine(ex);}
            finally{loop.ExitThread();}
        }
        Application.Idle+=Start;
        Application.Run(loop);
        return exit;
    }
}
