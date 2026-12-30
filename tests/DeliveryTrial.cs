using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using DeskPilot;
using static Checks;

// Same test executable can run against the archived preview 5 controller.
// Only disposable native controls. Activation reads the exact state at the
// handoff before the harness yields or drains any queued input.
internal static class DeliveryTrial
{
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
    static bool Released()=>new[]{1,2,16,17,18,91,92}.All(k=>GetAsyncKeyState(k)>=0);
    internal static int Run(Pace pace){
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        using var deadline=new CancellationTokenSource(TimeSpan.FromSeconds(90));
        using var takeover=new TakeoverGuard(deadline);
        using(var idle=CancellationTokenSource.CreateLinkedTokenSource(deadline.Token)){
            idle.CancelAfter(4500);
            try{new Desktop(idle.Token,Pace.Robot).Idle(1600).GetAwaiter().GetResult();}
            catch(OperationCanceledException){Console.WriteLine("Desktop busy. No input sent.");return 2;}
        }
        using var edit=new Form{Text="DeskPilot robot  |  Order entry  |  Esc to stop",StartPosition=FormStartPosition.CenterScreen,
            ClientSize=new Size(600,190),AutoScaleMode=AutoScaleMode.None};
        using var other=new Form{Text="DeskPilot robot  |  Reference  |  Esc to stop",StartPosition=FormStartPosition.CenterScreen,
            ClientSize=new Size(560,180),AutoScaleMode=AutoScaleMode.None,KeyPreview=true};
        var input=new TextBox{AccessibleName="Order tag",Bounds=new(30,84,515,42),Font=new Font("Consolas",16),ShortcutsEnabled=false};
        var catchBox=new TextBox{AccessibleName="Should stay blank",Bounds=new(30,84,465,42),Font=new Font("Consolas",16),ShortcutsEnabled=false};
        edit.Controls.AddRange([input,new Label{Text="Temporary order code",Bounds=new(30,25,450,40),Font=new Font("Segoe UI",14)}]);
        other.Controls.AddRange([catchBox,new Label{Text="This field must stay empty",Bounds=new(30,25,450,40),Font=new Font("Segoe UI",14)}]);
        string? onArrival=null;
        int received=0;
        other.Activated+=(_,_)=>onArrival=input.Text;
        other.KeyDown+=(_,_)=>received++;
        int result=1;
        edit.Shown+=async(_,_)=>{
            var token=deadline.Token;
            try{
                other.Show();edit.Activate();
                await DrainInput(token);
                var a=Desktop.IdentifyContext(edit.Handle)!;
                var b=Desktop.IdentifyContext(other.Handle)!;
                Check(a.Pid==Environment.ProcessId&&b.Pid==a.Pid&&a.Valid&&b.Valid,"private source and receiver only");
                using var escape=new System.Threading.Timer(_=>{
                    var front=Desktop.Foreground();
                    if(GetAsyncKeyState(27)<0||front!=a.Window&&front!=b.Window){
                        try{deadline.Cancel();}catch(ObjectDisposedException){}
                    }
                },null,0,20);
                Console.WriteLine($"Delivery / {pace} / {Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(typeof(Desktop).Assembly.Location)))}");
                int runs=pace==Pace.Humanized?6:24;
                var hands=new SessionBehavior(403).Hands;
                int success=0,exact=0;
                for(int i=0;i<runs;i++){
                    token.ThrowIfCancellationRequested();
                    var desktop=new Desktop(token,pace,hands);
                    await desktop.Activate(a);
                    input.Clear();input.Focus();
                    await DrainInput(token);
                    onArrival=null;received=0;catchBox.Clear();
                    string code=new[]{"Fir","Stone","Cedar","PineLake"}[i%4]+(10+i);
                    var start=Stopwatch.GetTimestamp();
                    await desktop.Keyboard(a,new("type",code),null);
                    var duration=Stopwatch.GetElapsedTime(start).TotalMilliseconds;
                    await desktop.Activate(b);
                    await DrainInput(token);
                    string sample=onArrival??throw new Exception("Missing receiver activation.");
                    bool handed=sample==code,complete=input.Text==code&&catchBox.TextLength==0&&received==0;
                    if(handed)exact++;
                    if(handed&&complete)success++;
                    Console.WriteLine($"Attempt {i+1} / expected {code.Length} / arrival {sample.Length} / source {input.TextLength} / receiver {catchBox.TextLength} / keydowns {received} / exact {handed&&complete} / {duration:F1} ms");
                    if(!Released()||!Desktop.InFront(b.Window))throw new Exception("Input release or focus error");
                }
                Console.WriteLine($"RESULT {success}/{runs} correct at handoff and after drain, {exact}/{runs} exact at activation");
                Check(success==runs,"all entries accepted before switching and no stray keys");
                result=0;
            }catch(Exception e){Console.Error.WriteLine(e);}
            finally{edit.Close();}
        };
        Application.Run(edit);
        return result;
    }
}
