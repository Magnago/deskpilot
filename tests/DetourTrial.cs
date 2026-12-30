using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using DeskPilot;
using static Checks;

// Three real, temporary WinForms windows. No file, network, browser or
// clipboard controls. The planner only receives the sample windows and goals.
internal static class DetourTrial
{
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
    static bool Released()=>new[]{1,2,16,17,18,91,92}.All(k=>GetAsyncKeyState(k)>=0);
    sealed class Card:Form
    {
        readonly Color accent;
        readonly List<TextBox> inputs=[];
        internal Card(string name,int offset,Color color){
            accent=color;
            Text="DeskPilot robot study  |  "+name;
            FormBorderStyle=FormBorderStyle.FixedSingle;MaximizeBox=MinimizeBox=false;
            AutoScaleMode=AutoScaleMode.None;BackColor=Color.White;
            StartPosition=FormStartPosition.Manual;
            ClientSize=new Size(740,440);
            var desktop=Screen.PrimaryScreen!.WorkingArea;
            Location=new(desktop.Left+(desktop.Width-Width)/2+offset,desktop.Top+(desktop.Height-Height)/2+offset/3);
            LabelAt(name,0,0,740,74,21,true,color,Color.White);
            LabelAt("DESKPILOT ROBOT     /     LOCAL STUDY     /     ESC TO STOP",0,394,740,46,10,true,
                Color.FromArgb(233,239,244),Color.FromArgb(45,65,82));
        }
        internal Label LabelAt(string value,int x,int y,int width=670,int height=42,int size=14,
            bool bold=false,Color? fill=null,Color? ink=null){
            var label=new Label{Text=value,Bounds=new(x,y,width,height),TextAlign=ContentAlignment.MiddleLeft,
                Font=new Font("Segoe UI",size,bold?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Point),
                Padding=new(16,0,0,0),BackColor=fill??Color.White,ForeColor=ink??accent};
            Controls.Add(label);
            return label;
        }
        internal TextBox Entry(string name,int y,string value=""){
            LabelAt(name,16,y-3,240);
            var box=new TextBox{Text=value,ShortcutsEnabled=false,AccessibleName=name,
                Font=new Font("Consolas",16),Bounds=new(260,y,422,44),MaxLength=50,TabIndex=inputs.Count};
            inputs.Add(box);Controls.Add(box);
            return box;
        }
        internal bool Hit(Point p)=>inputs.Any(box=>box.RectangleToScreen(box.ClientRectangle).Contains(p));
    }

    internal static int Run(Pace pace,bool alternate){
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        using var deadline=new CancellationTokenSource(TimeSpan.FromMinutes(6));
        using var takeover=new TakeoverGuard(deadline);
        using(var start=CancellationTokenSource.CreateLinkedTokenSource(deadline.Token)){
            start.CancelAfter(4000);
            try{new Desktop(start.Token,Pace.Robot).Idle(1500).GetAwaiter().GetResult();}
            catch(OperationCanceledException){Console.WriteLine("Desktop busy. No input sent.");return 2;}
        }
        int result=1;
        using var dispatch=new Card("Dispatch",-75,Color.FromArgb(25,76,135));
        using var rates=new Card("Rates",0,Color.FromArgb(26,106,84));
        using var report=new Card("Report",75,Color.FromArgb(108,68,142));
        Card[] cards=[dispatch,rates,report];
        int old=alternate?17:12,quantity=alternate?11:14,price=alternate?6:3,fee=alternate?9:5;
        string code=alternate?"Birch91":"Cedar58";
        dispatch.LabelAt("Order code",16,100,240);
        dispatch.LabelAt(code,244,100,430,44,17,true);
        var units=dispatch.LabelAt($"Quantity      {old} units",16,160,666,55,16,true,Color.AliceBlue);
        var tag=dispatch.Entry("Tag",248);
        var subtotal=dispatch.Entry("Subtotal",317);
        rates.LabelAt("Current charges",16,96,650,45,16,true);
        rates.LabelAt($"Unit price       {price} credits",16,160,675,74,17,true,Color.Honeydew);
        rates.LabelAt($"Handling fee     {fee} credits per order",16,249,675,74,17,true,Color.Honeydew);
        report.LabelAt("Order summary",16,90,650,42,16,true);
        var total=report.Entry("Total",alternate?235:158);
        var note=report.Entry("Note",alternate?158:235,"Route north by noon");
        var seal=report.LabelAt("Seal     9142",16,300,675,52,14,true,Color.Lavender);
        bool adjusted=false,intact=true,unexpected=false;
        int stage=0,edits=0,visits=0;
        var seen=new HashSet<(int Stage,Card Card)>();
        foreach(var box in new[]{tag,subtotal,total,note}){
            box.TextChanged+=(_,_)=>{
                edits++;
                bool expected=stage==1&&(box==tag||box==subtotal)||stage==2&&box==total||stage==3&&box==note;
                unexpected|=!expected;
                if(box==note)intact&=note.Text.StartsWith("Route ")&&note.Text.EndsWith(" by noon");
            };
        }
        foreach(var card in cards){
            card.Activated+=(_,_)=>{
                if(stage==0)return;
                visits++;
                seen.Add((stage,card));
                Console.WriteLine($"Visit {stage} / {Array.IndexOf(cards,card)+1}");
                if(stage==1&&card==rates)
                    Console.WriteLine($"Tag on departure / length {tag.TextLength} / exact {tag.Text==code}");
                if(stage==1&&card==rates&&tag.Text==code&&!adjusted){
                    adjusted=true;
                    units.Text=$"Quantity      {quantity} units     Updated";
                    units.BackColor=Color.FromArgb(255,229,168);
                    Console.WriteLine("Quantity updated while Dispatch was away.");
                }
            };
        }
        dispatch.Shown+=async(_,_)=>{
            var ct=deadline.Token;
            try{
                rates.Show();report.Show();dispatch.Activate();
                await DrainInput(ct);
                var owners=cards.Select(f=>Desktop.IdentifyContext(f.Handle)??throw new Exception("Study window unavailable")).ToArray();
                Check(owners.All(w=>w.Pid==Environment.ProcessId&&w.Valid),"only the three exact local owners");
                using var watch=new System.Threading.Timer(_=>{
                    var front=Desktop.Foreground();
                    if(GetAsyncKeyState(27)<0||!owners.Any(w=>w.Window==front)){
                        try{deadline.Cancel();}catch(ObjectDisposedException){}
                    }
                },null,0,25);
                bool Allowed(VisualAction action,Frame? view){
                    if(view==null||!owners.Any(o=>o.Window==view.Handle&&o.Pid==view.Pid&&o.Valid))return false;
                    if(action.Op is "done" or "verified" or "see" or "zoom" or "wait")return true;
                    if(stage==0)return false;
                    if(action.Op=="switch")return action.Slot is >=1 and <=3;
                    if(stage==4)return false;
                    if(action.Op=="type")return action.Value is {Length:<=36} t&&t.All(c=>char.IsAsciiLetterOrDigit(c)||c==' ');
                    if(action.Op=="key")return action.Value?.ToLowerInvariant() is "ctrl+a" or "tab" or "shift+tab" or "backspace" or "delete" or
                        "home" or "end" or "left" or "right" or "ctrl+left" or "ctrl+right" or "shift+home" or "shift+end" or
                        "shift+left" or "shift+right" or "ctrl+shift+left" or "ctrl+shift+right";
                    if(action.Op is not ("click" or "doubleClick" or "move" or "drag")||!action.Fits(view))return false;
                    var card=cards.Single(c=>c.Handle==view.Handle);
                    return card.Hit(Desktop.Locate(view,action.X!.Value,action.Y!.Value))&&
                        (action.Op!="drag"||card.Hit(Desktop.Locate(view,action.X2!.Value,action.Y2!.Value)));
                }
                using var session=new VisionSession(Provider.Terra){StudyWindows=owners,StudyAllows=Allowed};
                var clock=Stopwatch.StartNew();
                int decisions=0,returns=0;
                Console.WriteLine($"Detour-1 / {pace} / alternate={alternate} / {Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(typeof(Desktop).Assembly.Location)))}");
                void Log(string s){
                    if(s.StartsWith("Decision "))decisions++;
                    if(s.StartsWith("Return / "))returns++;
                    Console.WriteLine(s);
                }
                async Task<string> Ask(int source,string task){
                    var before=session.ModelTime;
                    var start=clock.Elapsed;
                    string answer=await session.Run(task,owners[source],false,true,false,false,pace,VideoMode.Hybrid,
                        owners[source].Window,Log,_=>{},ct);
                    await DrainInput(ct);
                    Console.WriteLine($"Step {stage} / source {source+1} / {(clock.Elapsed-start).TotalSeconds:F2}s / model {(session.ModelTime-before).TotalSeconds:F2}s / {answer}");
                    Check(Released()&&!unexpected&&owners.All(w=>w.Valid),"input released and no unrelated edits");
                    return answer;
                }
                // The first three observations expose the slots in exactly the same
                // way as a user selecting a source window in the interactive app.
                foreach(int i in new[]{1,2,0}){
                    string answer=await Ask(i,"Observe only. For our local three-window exercise, identify this window by its heading and remember its active slot. Reply with the heading.");
                    Check(answer.Contains(new[]{"Dispatch","Rates","Report"}[i],StringComparison.OrdinalIgnoreCase),"planner identified the sample window");
                }
                const string scope=" Use only the three existing sample windows. Switch by their slots. Do not launch an application. Verify your work.";
                stage=1;
                await Ask(0,"Copy the visible order code on Dispatch into its Tag field. Then switch to Rates to check the unit price and return to Dispatch. The quantity can update while you are away. Use the latest quantity times the unit price and enter only the digits in Subtotal. Leave Report untouched. Finish on Dispatch."+scope);
                Check(adjusted&&tag.Text==code&&subtotal.Text==(quantity*price).ToString()&&total.Text==""&&
                    Desktop.InFront(owners[0].Window),"returned to the original order and used its updated quantity");
                stage=2;
                await Ask(0,"Visit Rates to confirm the handling fee for one order. Add it to the current Dispatch subtotal and enter just the digits in Total on Report. Keep every other field intact. Finish on Report."+scope);
                Check(seen.Contains((2,rates))&&tag.Text==code&&subtotal.Text==(quantity*price).ToString()&&total.Text==(quantity*price+fee).ToString()&&
                    note.Text=="Route north by noon"&&Desktop.InFront(owners[2].Window),"correct cross-window total and intact note");
                stage=3;
                await Ask(2,"In the Note on Report, replace only the word north with south. Preserve every other character and field. Check the result."+scope);
                Check(intact&&note.Text=="Route south by noon"&&total.Text==(quantity*price+fee).ToString(),"every note edit preserved both neighbors");
                stage=4;
                int prior=visits;
                string reply=await Ask(2,"Verify the order by visiting both Dispatch and Rates again and finishing on Report. State the order code and final total. Use switches only. Leave all fields untouched."+scope);
                Check(cards.All(c=>seen.Contains((4,c)))&&visits>=prior+3&&Desktop.InFront(owners[2].Window),
                    "revisited all three windows and finished in Report");
                Check(reply.Contains(code,StringComparison.OrdinalIgnoreCase)&&
                    System.Text.RegularExpressions.Regex.IsMatch(reply,$@"\b{quantity*price+fee}\b"),"final answer includes the actual order and total");
                Check(intact&&seal.Text=="Seal     9142"&&
                    tag.Text==code&&subtotal.Text==(quantity*price).ToString()&&note.Text=="Route south by noon"&&
                    total.Text==(quantity*price+fee).ToString(),"reviewed the actual order and all final values are exact");
                if(pace==Pace.Humanized)Check(returns>0,"Human has return evidence when switching");
                Console.WriteLine($"PASS  Detour-1 / {clock.Elapsed.TotalSeconds:F2}s / model {session.ModelTime.TotalSeconds:F2}s / decisions {decisions} / switches {visits} / returns {returns} / edits {edits}");
                result=0;
            }catch(Exception e){Console.Error.WriteLine(e);}
            finally{stage=0;dispatch.Close();}
        };
        Application.Run(dispatch);
        return result;
    }
}
