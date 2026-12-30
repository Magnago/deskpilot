using DeskPilot;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text.Json;

// Only this recording device receives input. Translate its own key state
// against installed layouts without activating one or changing the real locks.
internal sealed partial class LayoutTypingTrial(nint layout,bool caps,RichTextBox editor):IInteractionDevice
{
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]
    static extern int ToUnicodeEx(uint key,uint scan,byte[] state,[Out] char[] text,int size,uint flags,nint layout);
    [DllImport("user32.dll")] static extern nint SendMessageW(nint window,uint msg,nint w,nint l);
    [UnsafeAccessor(UnsafeAccessorKind.Method,Name="Type")]
    static extern Task Single(Desktop motor,KeyStroke key,int hold,Action<ushort[]> ready);
    [UnsafeAccessor(UnsafeAccessorKind.Method,Name="Send")]
    static extern void Send(Desktop motor,params Desktop.Input[] events);
    [UnsafeAccessor(UnsafeAccessorKind.Method,Name="SendUnit")]
    static extern void Unit(Desktop motor,char c);

    readonly HashSet<ushort> held=[];
    readonly List<long> stamps=[];
    readonly List<int> shifts=[];
    int up,alt,unicode,dispatched,aborts;
    bool ready=true,implicitControl=true;
    int failAt;
    nint active=layout;
    bool capsOn=caps,lostShift;
    Action<ushort>? pressed;
    public DeviceSample Sense()=>new(Cursor.Position,ready);
    public void MoveTo(Point point,CancellationToken token)=>throw new Exception("No desktop input");
    public void ReleaseOwned(){aborts++;held.Clear();}
    bool Down(ushort key)=>key switch{
        KeyLayout.Shift=>!lostShift&&held.Contains(KeyLayout.Shift),
        KeyLayout.Control=>held.Contains(KeyLayout.LeftControl)||implicitControl&&held.Contains(KeyLayout.AltGr),
        KeyLayout.Alt=>held.Contains(KeyLayout.AltGr),
        _=>held.Contains(key)
    };
    public int Dispatch(ReadOnlySpan<Desktop.Input> events,CancellationToken stop){
        foreach(var e in events){
            stop.ThrowIfCancellationRequested();
            if(e.Kind!=1||editor.Parent!=null||editor.InvokeRequired)throw new Exception("Unexpected destination");
            bool packet=(e.KeyFlags&4)!=0;
            ushort key=packet?(ushort)0:e.Key;
            bool modifier=key is KeyLayout.Shift or KeyLayout.AltGr or KeyLayout.LeftControl;
            bool release=(e.KeyFlags&2)!=0;
            if(release){
                if(!held.Remove(key))throw new Exception("Unpaired release");
                if(!modifier)up++;
            }else{
                if(!held.Add(key))throw new Exception("Repeated press");
                if(key==KeyLayout.Shift)shifts.Add(stamps.Count);
                if(key==KeyLayout.AltGr)alt++;
                if(!modifier){
                    char c;
                    if(packet){unicode++;c=(char)e.Character;}
                    else{
                        var state=new byte[256];
                        if(capsOn)state[20]=1;
                        if(Down(KeyLayout.Shift))state[16]=state[160]=128;
                        if(Down(KeyLayout.Alt))state[18]=state[165]=128;
                        if(Down(KeyLayout.Control))state[17]=state[162]=128;
                        state[key]=128;
                        char[] buf=new char[8];
                        if(ToUnicodeEx(key,e.Character,state,buf,8,4,active)!=1)throw new Exception("Bad mapping");
                        c=buf[0];
                    }
                    SendMessageW(editor.Handle,0x102,c,1); // WM_CHAR on this private control
                    stamps.Add(Stopwatch.GetTimestamp());
                }
                pressed?.Invoke(key);
            }
            if(++dispatched==failAt)return 0;
        }
        return events.Length;
    }
    void Confirm(string text,int count){
        if(editor.Parent!=null||editor.Text!=text[..count]||editor.SelectionStart!=count||
           editor.SelectionLength!=0||count!=stamps.Count)throw new Exception("Unexpected edit or caret at "+count);
    }

    // Only the candidate branch references the new methods, keeping the
    // earlier archive testable by the identical test executable.
    static async Task<(int Count,int Wait)> Mapped(Desktop motor,string text,int i,KeyStroke key,
        int gap,int hold,LayoutTypingTrial rig,nint hkl,bool locked,Func<int,Task> confirm){
        return await motor.TypeMapped(text,i,key,gap,hold,hkl,locked,true,_=>{},confirm,()=>(hkl,locked),rig.Down);
    }
    static Task Packet(Desktop motor,char c,int hold)=>motor.TypeUnicode(c,hold);
    static async Task Sample(string version,InputLanguage language,RichTextBox box,string sample,
        int seed,bool locked,bool robot){
        box.Clear();
        var rig=new LayoutTypingTrial(language.Handle,locked,box);
        using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var state=new SessionBehavior(seed);
        state.Begin("Copy the line",false);
        var hand=state.Hands;
        var motor=new Desktop(stop.Token,robot?Pace.Robot:Pace.Humanized,hand,rig);
        if(!robot)hand.TypeStart();
        using var precision=motor.TypingTimer(sample,true);
        int checkedCount=0;
        void Check(int n){
            if(n!=checkedCount++)throw new Exception("Skipped prefix");
            rig.Confirm(sample,n);
        }
        var runs=new List<int>();
        for(int i=0;i<sample.Length;){
            Check(i);
            char c=sample[i];
            if(robot){Unit(motor,c);i++;continue;}
            var key=KeyLayout.Find(c,language.Handle,locked);
            int gap=hand.CharacterGap(sample,i+1,false,key,null,true),hold=Math.Min(gap-12,hand.KeyHold());
            int wait=gap-hold,count=1;
            if(key==null){
                if(version=="28"){
                    Send(motor,new Desktop.Input{Kind=1,Character=c,KeyFlags=4});
                    try{await Task.Delay(hold,stop.Token);}
                    finally{Send(motor,new Desktop.Input{Kind=1,Character=c,KeyFlags=6});}
                }else await Packet(motor,c,hold);
            }else if(version=="28")await Single(motor,key,hold,_=>{});
            else (count,wait)=await Mapped(motor,sample,i,key,gap,hold,rig,language.Handle,locked,
                n=>{Check(i+n);return Task.CompletedTask;});
            if(count>1)runs.Add(count);
            i+=count;
            await Task.Delay(hand.ReleaseDelay(wait,i==sample.Length,true),stop.Token);
        }
        Check(sample.Length);
        if(rig.held.Count!=0||rig.up!=sample.Length||rig.aborts!=0||robot&&precision!=null)
            throw new Exception("Wrong delivery");
        using var reference=new RichTextBox{Text=sample,Size=box.Size,WordWrap=false,DetectUrls=false};
        using var actual=new Bitmap(box.Width,box.Height);
        using var expected=new Bitmap(box.Width,box.Height);
        reference.DrawToBitmap(expected,new Rectangle(Point.Empty,reference.Size));
        box.DrawToBitmap(actual,new Rectangle(Point.Empty,box.Size));
        if(new PasteEvidence(expected).Find(actual)!=PasteEvidence.Count.One)throw new Exception("Render mismatch");
        var gaps=rig.stamps.Zip(rig.stamps.Skip(1),(x,y)=>Math.Round(Stopwatch.GetElapsedTime(x,y).TotalMilliseconds,2));
        Console.WriteLine(JsonSerializer.Serialize(new{version,seed,layout=language.LayoutName,locked,robot,checkedCount,
            rig.shifts,rig.alt,rig.unicode,rig.up,runs,gaps,pixels=true}));
    }

    static Task<(int,int)> SwitchMapped(Desktop motor,string sample,KeyStroke first,nint initial,LayoutTypingTrial rig)=>
        motor.TypeMapped(sample,0,first,90,65,initial,false,true,_=>{},_=>Task.CompletedTask,
            ()=>(rig.active,rig.capsOn),rig.Down);

    // One change during the modifier lead, leaving window and pointer intact.
    static async Task Switches(string version,nint br,nint us,RichTextBox box){
        foreach(string fault in new[]{"layout","caps","shift"}){
            box.Clear();
            string text=fault=="layout"?"Ç":"A";
            var rig=new LayoutTypingTrial(br,false,box);
            rig.pressed=key=>{
                if(key!=KeyLayout.Shift)return;
                if(fault=="layout")rig.active=us;
                if(fault=="caps")rig.capsOn=true;
                if(fault=="shift")rig.lostShift=true;
            };
            var state=new SessionBehavior(10436);
            state.Begin("Copy the line",false);
            var motor=new Desktop(default,Pace.Humanized,state.Hands,rig);
            var key=KeyLayout.Find(text[0],br,false)!;
            bool stopped=false;
            try{
                if(version=="28")await Single(motor,key,65,_=>{});
                else await SwitchMapped(motor,text,key,br,rig);
            }catch(Exception ex)when(ex is Reobserve or InteractionChangedException){stopped=true;}
            bool wrong=box.Text.Length>0&&box.Text!=text;
            Console.WriteLine(JsonSerializer.Serialize(new{version,fault,stopped,wrong,count=box.Text.Length,held=rig.held.Count}));
            if(rig.held.Count!=0||(version=="29"?(!stopped||box.Text.Length!=0):(!wrong||stopped)))
                throw new Exception("Unexpected switch outcome");
        }
    }

    static async Task Faults(InputLanguage language,RichTextBox editor){
        nint hkl=language.Handle;
        foreach(string fault in new[]{"shift","layout","caps","layout2","caps2","prefix","focus","cancel","feedback",
            "alt","control","explicit","partial1","partial2","partial3","partial4","partial5","partial6",
            "no-proof","careful","precise","symbol","digit","accent","long","wait","stop-unicode"}){
            bool graph=fault is "alt" or "control" or "explicit";
            string text=fault switch{
                "symbol"=>"A!","digit"=>"A1","accent"=>"AÃ","long"=>"ABCDE",
                "alt" or "control" or "explicit"=>"²","stop-unicode"=>"ã",_=>"AB"
            };
            editor.Clear();
            var rig=new LayoutTypingTrial(hkl,false,editor){implicitControl=fault!="explicit"};
            using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(4));
            var state=new SessionBehavior(31415);
            state.Begin(fault=="precise"?"Copy exactly the line":"Copy the line",false);
            if(fault=="careful")state.Trouble(RecoveryCause.Interrupted);
            var motor=new Desktop(stop.Token,Pace.Humanized,state.Hands,rig);
            state.Hands.TypeStart();
            var first=KeyLayout.Find(text[0],hkl,false);
            if(graph&&first is not {Held:[KeyLayout.AltGr]})throw new Exception("Need ABNT2 AltGr");
            if(fault.StartsWith("partial"))rig.failAt=int.Parse(fault[7..]);
            rig.pressed=k=>{if(fault=="stop-unicode"||fault=="cancel"&&k==65)stop.Cancel();};
            bool Down(ushort k)=>!(fault=="shift"&&k==16||fault=="alt"&&k==18||fault=="control"&&k==17)&&rig.Down(k);
            bool changed=false;
            (nint,bool) Current()=>(fault=="layout"&&rig.held.Contains(16)||changed&&fault=="layout2"?0:hkl,
                fault=="caps"&&rig.held.Contains(16)||changed&&fault=="caps2");
            Task Confirm(int n){
                rig.Confirm(text,n);
                if(!rig.held.SetEquals([KeyLayout.Shift]))throw new Exception("Only Shift should remain");
                changed=true;
                if(fault=="feedback")rig.ready=false;
                if(fault=="prefix")throw new Reobserve("Synthetic mismatch");
                return Task.CompletedTask;
            }
            bool rejected=false;
            try{
                if(fault=="stop-unicode")await motor.TypeUnicode(text[0],55);
                else await motor.TypeMapped(text,0,first!,fault=="wait"?205:65,41,hkl,false,fault!="no-proof",
                    _=>{if(changed&&fault=="focus")throw new Reobserve("Synthetic focus change");},Confirm,Current,Down);
            }catch(Exception ex)when(ex is Handoff or Reobserve or InteractionChangedException or OperationCanceledException){
                rejected=true;
            }
            int expected=fault switch{
                "layout" or "caps" or "shift" or "alt" or "control" or "partial1"=>0,
                "partial4" or "partial5" or "partial6"=>2,
                "long"=>4,_=>1
            };
            bool success=fault is "no-proof" or "careful" or "precise" or "symbol" or "digit" or "accent" or "explicit" or "long" or "wait";
            if(success==rejected||rig.held.Count!=0||editor.Text!=text[..expected])
                throw new Exception($"Fault {fault}, stopped={rejected}, letters={editor.Text.Length}, held={rig.held.Count}");
            Console.WriteLine($"PASS  {fault} delivered={expected} stopped={rejected} held=0");
        }
    }

    internal static int Run(string version){
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        using var loop=new ApplicationContext();
        using var box=new RichTextBox{Size=new(900,80),WordWrap=false,DetectUrls=false};
        _=box.Handle;
        int exit=1;
        async void Start(object? sender,EventArgs args){
            Application.Idle-=Start;
            try{
                var installed=InputLanguage.InstalledInputLanguages.Cast<InputLanguage>().ToArray();
                var br=installed.First(l=>l.LayoutName.Contains("ABNT2"));
                var us=installed.First(l=>(l.Handle.ToInt64()>>16&0xffff)==0x0409);
                if(version=="faults")await Faults(br,box);
                else if(version is "31a" or "31b" or "32a" or "32b" or "33a" or "33b" or "34a" or "34b" or "37a" or "37b")await Lines(version,br,us,box);
                else{
                    await Switches(version,br.Handle,us.Handle,box);
                    foreach(var language in new[]{br,us})
                    foreach(var (sample,seed,locked) in new[]{("AULA de IA, ação e café!",1239,false),
                        ("ÇAPI LAB: 2 m² e 5%.",7108,false),("Sala ABNT e robôs",54012,true),
                        ("USP, LED e NFC na seção B",90113,false),
                        ("TCC: a sala HALL fica no bloco II.",662104,false),
                        ("O técnico mediu 12 V no USB-C.",101833,false)})
                        foreach(bool robot in new[]{false,true})await Sample(version,language,box,sample,seed,locked,robot);
                }
                exit=0;
            }catch(Exception ex){Console.Error.WriteLine(ex);}
            finally{loop.ExitThread();}
        }
        Application.Idle+=Start;
        Application.Run(loop);
        return exit;
    }
}
