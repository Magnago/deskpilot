using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Windows.Automation;
using System.Windows.Forms;
using DeskPilot;

// Drives a real browser window with the production input code and lets a local page
// report what arrived. The page only listens. The browser uses a throwaway profile and
// cannot resolve any address except this computer.
// The stages share the one mouse and keyboard, so never run two at the same time.
// Usage: --browser-check [find] [keyboard] [keys] [pointer] [interrupt] [scroll] [session] [--edge] [--record file.json]
internal sealed partial class BrowserTrial
{
    const string Script="""
    const log=[],clicks={};let hovered=0,sent=0;
    // Exercise Ctrl+C key ordering without replacing the user's clipboard.
    addEventListener("copy",e=>e.preventDefault(),true);
    const note=(k,e,x)=>log.push(Object.assign({k,t:performance.now(),trusted:e.isTrusted,on:e.target?.id||e.target?.tagName||''},x));
    for(const k of ['keydown','keyup'])addEventListener(k,e=>note(k,e,{key:e.key,code:e.code,location:e.location,shift:e.shiftKey,ctrl:e.ctrlKey,alt:e.altKey,graph:e.getModifierState('AltGraph'),repeat:e.repeat}),true);
    for(const k of ['beforeinput','input'])addEventListener(k,e=>note(k,e,{data:e.data,type:e.inputType,entry:e.target.id==='single'?e.target.value:null}),true);
    for(const k of ['pointerdown','pointerup','click','dblclick'])addEventListener(k,e=>note(k,e,{x:e.clientX,y:e.clientY,button:e.button}),true);
    addEventListener('pointermove',e=>{for(const p of e.getCoalescedEvents())log.push({k:'move',t:p.timeStamp,trusted:p.isTrusted,on:e.target?.id||'',x:p.clientX,y:p.clientY})},true);
    addEventListener('wheel',e=>note('wheel',e,{dy:e.deltaY,mode:e.deltaMode,x:e.clientX,y:e.clientY}),{capture:true,passive:true});
    addEventListener('scroll',e=>note('scroll',e,{top:e.target.scrollTop??scrollY,page:scrollY}),true);
    addEventListener('click',e=>{clicks[e.target.id]=(clicks[e.target.id]||0)+1},true);
    const value=id=>document.getElementById(id)?.value??'';
    async function post(){
      const body=JSON.stringify({n:++sent,path:location.pathname,events:log.splice(0),single:value('single'),multi:value('multi'),selected:document.getElementById('single')?.selectionEnd-document.getElementById('single')?.selectionStart,
        pane:document.getElementById('pane')?.scrollTop??0,page:scrollY,view:innerHeight,dpr:devicePixelRatio,hovered,clicks});
      try{await fetch('/log',{method:'POST',body})}catch{}
      setTimeout(post,15);
    }
    post();
    """;
    const string Controls="""
    <!doctype html><meta charset="utf-8"><title>DeskPilot input diagnostic</title>
    <style>body{margin:0;font:16px Segoe UI;background:#fff}button,a,input,textarea,#pane{position:absolute;box-sizing:border-box}
    button{border:1px solid #666;background:#eee;font:16px Segoe UI}#hover:hover{background:#ffd27f}#list{display:none}
    #menu:hover #list,#list:hover{display:block}#menu{position:absolute;left:62%;top:120px}#menu button{position:static;width:150px;height:36px;display:block}</style>
    <button id="tl" style="left:0;top:0;width:110px;height:34px">Top left</button>
    <button id="tr" style="right:0;top:0;width:110px;height:34px">Top right</button>
    <button id="bl" style="left:0;bottom:0;width:110px;height:34px">Low left</button>
    <button id="br" style="right:0;bottom:0;width:110px;height:34px">Low right</button>
    <button id="near" style="left:150px;top:60px;width:120px;height:40px">Near</button>
    <button id="next" style="left:285px;top:60px;width:120px;height:40px">Next</button>
    <button id="wide" style="left:62%;top:56px;width:230px;height:48px">Wide target</button>
    <button id="tiny" style="left:46%;top:70px;width:18px;height:18px">x</button>
    <button id="hover" style="left:46%;top:120px;width:130px;height:40px">Hover me</button>
    <a id="link" href="#here" style="left:46%;top:180px">A plain text link</a>
    <a id="article" href="/read" style="left:46%;top:215px">Reading page</a>
    <div id="menu"><button id="open">Hover menu</button><div id="list"><button id="item1">First item</button><button id="item2">Second item</button></div></div>
    <input id="single" aria-label="Single line" autocomplete="off" spellcheck="false" style="left:40px;top:130px;width:420px;height:36px;font:18px Consolas">
    <textarea id="multi" aria-label="Several lines" spellcheck="false" style="left:40px;top:185px;width:420px;height:120px;font:18px Consolas"></textarea>
    <div style="position:absolute;right:40px;top:355px;background:#e7f1fa;padding:16px;font:20px Segoe UI"><b>Lab table &nbsp; / &nbsp; Cost</b><br>Balsa &nbsp; 12<br>Steel &nbsp; 21<br>Copper &nbsp; 29</div>
    <div id="pane" tabindex="0" style="left:40px;top:330px;width:560px;height:230px;overflow-y:scroll;border:1px solid #888"></div>
    <script>const h=document.getElementById('hover');h.onpointerenter=()=>{hovered++;h.textContent='Hovering'};h.onpointerleave=()=>h.textContent='Hover me';
    var hovered=0;document.getElementById('pane').innerHTML=Array.from({length:160},(_,i)=>`<p>Pane line ${i+1}: ${'abcdefghij'.slice(i%7)} ${i*7919%1000}</p>`).join('');</script>
    """;
    const string BoundaryPage="""
    <script>
    const editor=document.getElementById("multi");
    let turn=0, incident=-1, armed=true, twice=false;
    editor.oninput=function(){
        if(!this.value){armed=true;twice=false;return;}
        if(this.value.length===4&&armed){incident=turn++%8;armed=false;}
        else if(incident===5&&this.value.length===7&&!twice){twice=true;}
        else if(incident===7&&this.value.length===8&&!twice){
            twice=true;this.setSelectionRange(0,0);return;
        }
        else return;
        this.disabled=true;
        setTimeout(()=>{
            if(incident===6)this.value=this.value.slice(0,2);
            this.disabled=false;
            if(incident===3){document.getElementById("single").focus();return;}
            this.focus();
            if(incident===1)this.setSelectionRange(0,0);
            else if(incident===2)this.setSelectionRange(1,3);
            else this.setSelectionRange(this.value.length,this.value.length);
        },530);
    };
    editor.onkeydown=function(e){
        if(incident===4&&e.key==="Home")this.value="kept by editor";
        if(incident===7&&twice&&e.key==="End"){
            // Deliver one End asynchronously. No timer in the controller.
            e.preventDefault();
            setTimeout(()=>this.setSelectionRange(this.value.length,this.value.length),65);
        }
    };
    </script>
    """;
    const string InterruptionSeries="""
    <script>
    const target=document.getElementById("multi");
    let turn=0;
    target.oninput=function(){
        if(this.value.length!==[3,7,11,5][turn%4])return;
        turn++;
        this.disabled=true;
        setTimeout(()=>this.disabled=false,550);
    };
    </script>
    """;
    const string Recoveries="""
    <script>
    const sample=document.getElementById("multi");
    let incident=0;
    let ready=true;
    sample.oninput=function(){
        if(!this.value){ready=true;document.body.style.backgroundColor="";return;}
        if(this.value.length!==4||!ready)return;
        ready=false;
        const entered=this.value, mode=incident++%7;
        this.disabled=true;
        setTimeout(()=>{
            this.value=[entered.slice(0,2),entered+" extra","","q7chg",entered,entered,entered][mode];
            if(mode===5)document.body.style.backgroundColor="#28375f";
            this.disabled=false;
        },900);
    };
    </script>
    """;
    const string Replacement="""
    <button id="replace" style="right:35px;top:290px;width:130px;height:42px">Original</button>
    <script>
    document.getElementById("multi").oninput=function(){
      if(this.value.length===4){
        this.oninput=null;this.disabled=true;setTimeout(()=>this.disabled=false,1400);
      }
    };
    document.getElementById("replace").onpointerenter=function(){
      const b=this.cloneNode(false);b.id="replacement";b.textContent="Changed";this.replaceWith(b);
    }</script>
    """;
    const string Reading="""
    <!doctype html><meta charset="utf-8"><title>DeskPilot reading diagnostic</title>
    <style>body{margin:0;font:18px/1.55 Georgia}header{position:fixed;top:0;left:0;right:0;height:52px;background:#246;color:#fff;padding:10px 24px;box-sizing:border-box}
    main{margin:70px 26% 0 24px}aside{position:fixed;right:0;top:52px;width:22%;bottom:0;overflow-y:scroll;background:#eef}</style>
    <header>Reading page</header><aside id="side"></aside><main id="text"></main>
    <script>let s=7;const r=()=>s=(s*16807)%2147483647;const w=()=>Array.from({length:3+r()%9},()=>'etaoinshrdlu'[r()%12]).join('');
    const p=n=>Array.from({length:n},w).join(' ');document.getElementById('text').innerHTML=Array.from({length:90},(_,i)=>`<p>${i+1}. ${p(20+r()%60)}.</p>`).join('');
    document.getElementById('side').innerHTML=Array.from({length:70},(_,i)=>`<p>Note ${i+1} ${p(4)}</p>`).join('');</script>
    """;

    // LOCAL PAGE AND REPORTS
    static string StudyPage(){
        using var file=typeof(BrowserTrial).Assembly.GetManifestResourceStream("SessionLab.html")!;
        using var reader=new StreamReader(file);
        return reader.ReadToEnd().Replace("const fixture=false;","const fixture=true;").Replace("</html>","""
            <script>
            async function progress(){
                try{await fetch('/log',{method:'POST',body:JSON.stringify({events:[],index,summary:result()})})}catch{}
                setTimeout(progress,70)
            }
            progress()
            </script></html>
            """);
    }
    sealed class Site:IDisposable
    {
        readonly TcpListener listener=new(IPAddress.Loopback,0);
        readonly Lock gate=new();
        readonly List<JsonElement> events=[];
        JsonElement latest;
        int posts;
        internal string Address{get;}
        readonly bool swap;
        readonly string? study;
        internal string Page=>study??throw new InvalidOperationException();
        readonly bool recoveries,series,boundaries,forms;
        internal Site(bool feedback,bool lab,bool circuit,bool continuity,bool recovery=false,bool stress=false,bool boundary=false,bool typingAudit=false,bool returnOnly=false,bool formTrial=false,bool parity=false){
            forms=formTrial;
            boundaries=boundary;
            series=stress;
            recoveries=recovery;
            if(circuit){
                using var file=typeof(BrowserTrial).Assembly.GetManifestResourceStream(continuity?"ContinuityLab.html":"DeskLab.html")!;
                using var reader=new StreamReader(file);
                study=reader.ReadToEnd();
                if(typingAudit)study=WithTypingAudit(study);
                if(returnOnly){
                    if(!study.Contains("let step=0,rows=[]"))throw new InvalidOperationException("Unexpected initial exercise.");
                    study=study.Replace("let step=0,rows=[]","let step=6,rows=[]");
                }
            }else if(lab)study=StudyPage();
            else if(parity)study=ParityPage+"<script>"+Script+"</script>";
            swap=feedback;
            listener.Start();
            Address=$"http://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}/";
            _=Task.Run(async()=>{try{while(true){var client=await listener.AcceptTcpClientAsync();_=Task.Run(()=>Serve(client));}}catch(Exception e)when(e is SocketException or ObjectDisposedException){}});
        }
        async Task Serve(TcpClient client){
            using(client)try{
                var stream=client.GetStream();
                var buffer=new MemoryStream();
                var chunk=new byte[16384];
                int body=-1,length=0;
                string head="";
                while(body<0||buffer.Length<body+length){
                    int read=await stream.ReadAsync(chunk);
                    if(read==0)return;
                    buffer.Write(chunk,0,read);
                    if(body<0&&buffer.GetBuffer().AsSpan(0,(int)buffer.Length).IndexOf("\r\n\r\n"u8) is >=0 and var end){
                        body=end+4;
                        head=Encoding.ASCII.GetString(buffer.GetBuffer(),0,end);
                        foreach(var line in head.Split("\r\n"))if(line.StartsWith("Content-Length:",StringComparison.OrdinalIgnoreCase))length=int.Parse(line[15..]);
                    }
                }
                string path=head.Split(' ')[1],reply="";
                if(path=="/log"){
                    var report=JsonDocument.Parse(buffer.ToArray().AsMemory(body,length)).RootElement;
                    lock(gate){events.AddRange(report.GetProperty("events").EnumerateArray());latest=report;posts++;}
                }else if(path=="/"&&study!=null)reply=study;
                else if(path is "/" or "/read")reply=(path=="/"?Controls+(swap?Replacement:recoveries?Recoveries:series?InterruptionSeries:boundaries?BoundaryPage:forms?FormFaults:""):Reading)+"<script>"+Script.Replace("let hovered=0,sent=0",path=="/"?"let sent=0":"let hovered=0,sent=0")+"</script>";
                var data=Encoding.UTF8.GetBytes(reply);
                await stream.WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 200 OK\r\nContent-Type: text/html; charset=utf-8\r\nContent-Length: {data.Length}\r\nConnection: close\r\n\r\n"));
                await stream.WriteAsync(data);
            }catch(Exception e)when(e is IOException or SocketException or JsonException or ObjectDisposedException){}
        }
        internal async Task<JsonElement> Report(){
            int from;lock(gate)from=posts;
            // The first new post may have been composed before the last event.
            for(int i=0;i<400;i++){lock(gate)if(posts>=from+2)return latest;await Task.Delay(10);}
            throw new InvalidOperationException("The local page stopped reporting.");
        }
        internal async Task<JsonElement[]> Take(){await Report();lock(gate){var all=events.ToArray();events.Clear();return all;}}
        public void Dispose()=>listener.Stop();
    }

    [DllImport("user32.dll")] static extern bool PostMessageW(nint window,uint message,nint w,nint l);
    [DllImport("user32.dll")] static extern bool SetWindowPos(nint window,nint after,int x,int y,int width,int height,uint flags);
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll",EntryPoint="mouse_event")] static extern void MouseEvent(uint flags,int x,int y,int data,nint extra);
    [DllImport("user32.dll",EntryPoint="keybd_event")] static extern void KeyboardEvent(byte key,byte scan,uint flags,nint extra);
    static void Check(bool ok,string title){
        if(!ok)throw new InvalidOperationException(title);
        Console.WriteLine("PASS  "+title);
    }
    static string Text(JsonElement e,string name)=>e.TryGetProperty(name,out var v)?v.ToString():"";
    static double Number(JsonElement e,string name)=>e.GetProperty(name).GetDouble();
    static JsonElement[] Of(IEnumerable<JsonElement> all,params string[] kinds)=>[..all.Where(e=>kinds.Contains(Text(e,"k")))];
    static double[] Gaps(IEnumerable<double> times){var t=times.ToArray();return [..t.Zip(t.Skip(1),(a,b)=>b-a)];}

    readonly Site site;
    readonly CancellationToken stop;
    readonly Dictionary<string,object> record=[];
    readonly List<Desktop.Sent> sent=[];
    WindowContext window;
    BrowserTrial(Site site,WindowContext window,CancellationToken stop){this.site=site;this.window=window;this.stop=stop;}

    Desktop Hands(StrokeKind? force=null,CancellationToken? cancel=null)=>
        new(cancel??stop,Pace.Humanized,new HumanInput{Force=force});
    AutomationElement Find(string id){
        for(int i=0;i<60;i++){
            var found=AutomationElement.FromHandle(window.Window).FindFirst(TreeScope.Descendants,new PropertyCondition(AutomationElement.AutomationIdProperty,id));
            if(found!=null&&!found.Current.BoundingRectangle.IsEmpty)return found;
            Thread.Sleep(80);
        }
        throw new InvalidOperationException("The page control is missing: "+id);
    }
    // The controls never move, and searching the accessibility tree is slow.
    readonly Dictionary<string,Rectangle> areas=[];
    Rectangle Area(string id){
        if(areas.TryGetValue(id,out var known))return known;
        var r=Find(id).Current.BoundingRectangle;
        return areas[id]=new((int)r.X,(int)r.Y,(int)r.Width,(int)r.Height);
    }
    static Point Middle(Rectangle r)=>new(r.X+r.Width/2,r.Y+r.Height/2);
    static VisualAction At(Frame f,string op,Point p,int? amount=null)=>new(op,Amount:amount,
        X:(int)((p.X-f.Bounds.X+.5)*f.ImageSize.Width/f.Bounds.Width),Y:(int)((p.Y-f.Bounds.Y+.5)*f.ImageSize.Height/f.Bounds.Height));
    async Task Act(Desktop desktop,string op,Point p,int? amount=null){
        window=Desktop.Refresh(window);
        var frame=await desktop.Look(window);
        await desktop.Pointer(window,frame,At(frame,op,p,amount));
        // The session also waits here. A page keeps the mouse captured for a moment.
        if(desktop.Human!=null)await Task.Delay(desktop.Human.AfterAction(new(op)),stop);
    }
    async Task Key(Desktop desktop,string op,string value)=>await desktop.Keyboard(window=Desktop.Refresh(window),new(op,value),null);
    static bool Released()=>new[]{1,2,16,17,18,0xA0,0xA2,0xA5}.All(k=>GetAsyncKeyState(k)>=0);

    // Force the Find counter to appear even when the live model uses another route.
    async Task FindReview(){
        var desktop=new Desktop(stop,Pace.Humanized,new SessionBehavior(7).Hands);
        await Key(desktop,"key","ctrl+f");
        await Task.Delay(500,stop);
        var before=await desktop.FocusedEditorArea(window)??throw new Exception("Find did not open");
        await Key(desktop,"type","Copper");
        await Task.Delay(350,stop);
        var edit=desktop.LastBrowserEdit??throw new Exception("Missing Find evidence");
        Check(Desktop.BrowserEdit.Narrowed(before,edit.Area),"Chrome reserved space for the match count");
        Check(edit.MatchesFocus()&&!(edit with{Area=before}).MatchesFocus(),
            "only the exact post-entry bounds confirm the Find field");
        await Key(desktop,"type","z");
        Check(!edit.MatchesFocus(),"a changed query fails the original confirmation");
        Check(Released(),"all keys released after Find");
    }

    // KEYBOARD
    async Task Keyboard(){
        var desktop=Hands();
        var focus=window.Window;
        nint original=KeyLayout.Of(focus);
        var samples=new (string Name,string Text)[]{
            ("letters","Quick Fox"),("digits","01 23456789"),("symbols","!@#$%^&*()_+{}|:\"<>?-=[];',./"),
            ("accents","çã é Ü ñ"),("emoji","ok 😀👍🏽 end")};
        List<object> table=[];
        try{
            foreach(var language in InputLanguage.InstalledInputLanguages.Cast<InputLanguage>()){
                nint layout=language.Handle;
                PostMessageW(window.Window,0x50,0,layout);
                for(int i=0;i<40&&KeyLayout.Of(focus)!=layout;i++)await Task.Delay(25);
                if(KeyLayout.Of(focus)!=layout){Console.WriteLine("SKIP  the browser did not accept "+language.LayoutName);continue;}
                await Act(desktop,"click",Middle(Area("single")));
                foreach(var (name,text) in samples){
                    await Key(desktop,"key","ctrl+a");
                    await site.Take();
                    await Key(desktop,"type",text);
                    var all=await site.Take();
                    string value=Text(await site.Report(),"single");
                    Check(value==text,$"{language.LayoutName}: {name} arrive exactly");
                    CheckKeys(all,text,layout,language.LayoutName+": "+name);
                    table.AddRange(Of(all,"keydown","keyup").Select(e=>new{layout=language.LayoutName,sample=name,ev=Text(e,"k"),key=Text(e,"key"),code=Text(e,"code"),location=Number(e,"location"),t=Number(e,"t")}));
                }
                if(language.LayoutName.Contains("ABNT2")){
                    await Key(desktop,"key","ctrl+a");await site.Take();
                    await Key(desktop,"type","m² §");
                    var graph=await site.Take();
                    Check(Text(await site.Report(),"single")=="m² §","ABNT2: AltGr characters arrive exactly");
                    Check(Of(graph,"keydown").Where(e=>Text(e,"key") is "²" or "§").All(e=>Text(e,"code")!=""&&e.GetProperty("graph").GetBoolean()),"ABNT2: AltGr characters report their physical key and modifier");
                    Check(Released(),"ABNT2: AltGr is released");
                }
            }
        }finally{PostMessageW(window.Window,0x50,0,original);await Task.Delay(150);}
        record["keyboard"]=table;
    }
    async Task Keys(){
        var desktop=Hands();
        await Act(desktop,"click",Middle(Area("single")));
        // Caps Lock belongs to the user. Text must still be exact while it is on.
        bool was=KeyLayout.CapsLock;
        void Toggle(){KeyboardEvent(20,0x3a,0,0);KeyboardEvent(20,0x3a,2,0);}
        await Key(desktop,"key","ctrl+a");
        Toggle();await Task.Delay(120);
        try{
            await Key(desktop,"type","Mixed CASE 1!");
            Check(KeyLayout.CapsLock!=was&&Text(await site.Report(),"single")=="Mixed CASE 1!","Caps Lock does not change the typed text");
        }finally{Toggle();await Task.Delay(120);}
        Check(KeyLayout.CapsLock==was,"Caps Lock is left as it was");
        // Enter and Tab are keys of their own in a page.
        await Act(desktop,"click",Middle(Area("multi")));
        await Key(desktop,"type","First");await Key(desktop,"key","enter");await Key(desktop,"type","Second");
        Check(Text(await site.Report(),"multi")=="First\nSecond","Enter starts a new line in the larger editor");
        await Key(desktop,"key","shift+tab");await Key(desktop,"key","tab");
        var keys=Of(await site.Take(),"keydown");
        Check(keys.Any(e=>Text(e,"key")=="Enter"&&Text(e,"code")=="Enter")&&keys.Count(e=>Text(e,"key")=="Tab"&&Text(e,"code")=="Tab")==2,"Enter and Tab report key and code");
        Check(Of(keys,"keydown").Where(e=>Text(e,"key")=="Tab").Select(e=>e.GetProperty("shift").GetBoolean()).SequenceEqual([true,false]),"Shift applies to one Tab only");
        await Act(desktop,"click",Middle(Area("single")));
        await Key(desktop,"key","ctrl+a");await site.Take();
        await Key(desktop,"key","ctrl+c");
        var copy=Of(await site.Take(),"keydown","keyup").Select(e=>Text(e,"k")+":"+Text(e,"code")).ToArray();
        Check(copy.SequenceEqual(["keydown:ControlLeft","keydown:KeyC","keyup:KeyC","keyup:ControlLeft"]),"shortcuts press and release in order with physical keys");
        // Stop at the most delicate moments: Shift alone is down, then Shift and the letter.
        foreach(bool letter in new[]{false,true}){
            await Key(desktop,"key","ctrl+a");await Key(desktop,"key","delete");
            using var cancel=new CancellationTokenSource();
            int presses=0;
            void Trip(Desktop.Sent x){
                if(x.Kind!=1||(x.Flags&2)!=0)return;
                presses++;
                if(letter?presses==4:presses==3)cancel.Cancel();
            }
            Desktop.InputProbe+=Trip;
            bool cancelled=false;
            try{await Hands(cancel:cancel.Token).Keyboard(window,new("type","ABCDEF"),null);}
            catch(OperationCanceledException){cancelled=true;}
            finally{Desktop.InputProbe-=Trip;}
            await Task.Delay(120);
            string left=Text(await site.Report(),"single");
            Check(cancelled&&Released()&&left==(letter?"AB":"A"),$"cancelling with {(letter?"Shift and a letter":"Shift")} down releases everything ({left})");
        }
        // The user moves the mouse while Shift is down.
        await Key(desktop,"key","ctrl+a");await Key(desktop,"key","delete");
        int downs=0;
        void Nudge(Desktop.Sent x){if(x.Kind==1&&(x.Flags&2)==0&&++downs==3)MouseEvent(1,40,25,0,0);}
        Desktop.InputProbe+=Nudge;
        bool interrupted=false;
        try{await Key(desktop,"type","ABCDEF");}catch(InteractionChangedException){interrupted=true;}
        finally{Desktop.InputProbe-=Nudge;}
        await Task.Delay(120);
        Check(interrupted&&Released()&&Text(await site.Report(),"single")=="A","moving the mouse while Shift is down stops before the letter");
    }
    static void CheckKeys(JsonElement[] all,string text,nint layout,string name){
        var keys=Of(all,"keydown","keyup");
        Check(all.All(e=>e.GetProperty("trusted").GetBoolean()),name+" are native input");
        List<string> held=[];
        bool ordered=true;
        foreach(var e in keys){
            string id=Text(e,"code")+"/"+(Text(e,"code")==""?"":Number(e,"location"));
            if(Text(e,"k")=="keydown"){ordered&=!e.GetProperty("repeat").GetBoolean();held.Add(id);}else ordered&=held.Remove(id);
        }
        Check(ordered&&held.Count==0,name+" have one release for every press");
        // Every character the layout can type reports its physical key, and nothing else does.
        var typed=Of(keys,"keydown").Where(e=>Text(e,"key") is not ("Shift" or "Control" or "Alt" or "AltGraph")).ToArray();
        var mapped=text.Where(c=>KeyLayout.Find(c,layout,false)!=null).Select(c=>c.ToString()).ToArray();
        Check(typed.Where(e=>Text(e,"code")!="").Select(e=>Text(e,"key")).SequenceEqual(mapped),$"{name} report key and code ({mapped.Length} of {text.Length} on the layout)");
        Check(typed.Where(e=>Text(e,"code")!="").All(e=>{
            var stroke=KeyLayout.Find(Text(e,"key")[0],layout,false)!;
            return e.GetProperty("shift").GetBoolean()==stroke.Held.Contains(KeyLayout.Shift)&&Number(e,"location")==0;
        }),name+" have the right modifiers and location");
        Check(Of(keys,"keydown").Where(e=>Text(e,"key")=="Shift").All(e=>Text(e,"code")=="ShiftLeft"&&Number(e,"location")==1),name+" use the left Shift key");
        // keydown, beforeinput, input for each character, before its release.
        string order=string.Concat(all.Where(e=>Text(e,"key") is not ("Shift" or "Control" or "Alt" or "AltGraph")).Select(e=>Text(e,"k") switch{"keydown"=>"d","beforeinput"=>"b","input"=>"i","keyup"=>"u",_=>""}));
        if(mapped.Length==text.Length)Check(order==string.Concat(Enumerable.Repeat("dbiu",text.Length)),name+" keep the browser's event order");
    }

    // Only measure the disposable fixture text. Keep intervals, not key values.
    async Task Cadence(bool rhythm=false){
        Console.WriteLine("Controller "+Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
            File.ReadAllBytes(typeof(Desktop).Assembly.Location))));
        string sample=rhythm?"The morning train was on time, so we walked to the river. We had lunch at the old mill.":
            "we will meet at the north gate at noon";
        List<object> rounds=[];
        var clear=new Desktop(stop,Pace.Robot);
        var field=Middle(Area("single"));
        await Act(clear,"click",field);
        List<int[]> intervals=[];
        foreach(int seed in rhythm?new[]{762,762}:new[]{127,481}){
            if(intervals.Count>0){
                await Key(clear,"key","ctrl+a");
                await Key(clear,"key","backspace");
            }
            Check(Text(await site.Report(),"single")=="","empty temporary line");
            var session=new SessionBehavior(seed);
            session.Begin(rhythm&&rounds.Count>0?"Draft a note":"Copy the sample text",false);
            var hands=new Desktop(stop,Pace.Humanized,session.Hands);
            await site.Take();
            await Key(hands,"type",sample);
            var page=await site.Report();
            var all=await site.Take();
            var keys=Of(all,"keydown").Where(e=>Text(e,"key").Length==1).ToArray();
            var edits=Of(all,"input");
            Check(Text(page,"single")==sample&&Text(page,"multi")==""&&edits.Length==sample.Length&&
                keys.Length==sample.Length&&keys.Concat(edits).All(e=>Text(e,"on")=="single"&&e.GetProperty("trusted").GetBoolean())&&
                Released()&&Desktop.InFront(window.Window),"exact text, trusted events, no stray input, full release");
            int[] ms=[..Gaps(keys.Select(e=>Number(e,"t"))).Select(x=>(int)Math.Round(x))];
            Check(ms.All(x=>x>=0)&&ms.Distinct().Count()>=8,"inter-key intervals vary within the line");
            Console.WriteLine($"Cadence seed {seed} / {ms.Length} gaps / {ms.Distinct().Count()} distinct / {ms.Min()}..{ms.Max()} ms / mean {ms.Average():F1} ms");
            if(rhythm){
                // Aggregate timings on this fixture only. Do not record actual keys.
                List<int> holds=[];
                List<bool> overlap=[];
                List<string> group=[];
                Dictionary<string,double> held=[];
                int index=0;
                foreach(var e in Of(all,"keydown","keyup")){
                    string key=Text(e,"key");
                    if(key.Length!=1)continue;
                    string code=Text(e,"code");
                    double now=Number(e,"t");
                    if(Text(e,"on")!="single"||!e.GetProperty("trusted").GetBoolean())
                        throw new Exception("Wrong target or event source");
                    if(Text(e,"k")=="keyup"){
                        if(!held.Remove(code,out double down))throw new Exception("Unmatched release");
                        holds.Add((int)Math.Round(now-down));
                        continue;
                    }
                    if(index>=sample.Length||key[0]!=sample[index]||held.ContainsKey(code)||held.Count>1)
                        throw new Exception("Key order, character or overlap mismatch");
                    if(index>0){
                        var prev=sample[index-1];
                        group.Add(prev==' '?(index>=2&&sample[index-2] is ',' or '.'?"clause":"word"):
                            char.IsLetter(prev)&&char.IsLetter(sample[index])?"inside":"other");
                        overlap.Add(held.Count>0);
                    }
                    held.Add(code,now);index++;
                }
                Check(index==sample.Length&&held.Count==0&&holds.Count==index&&holds.All(x=>x>=0),
                    "one press and release per character, at most two simultaneous letters");
                rounds.Add(new{intent=session.Intent.ToString(),group,holds,overlap});
                Console.WriteLine($"{session.Intent} / {ms.Length} gaps / {overlap.Count(x=>x)} overlaps / {12000/ms.Average():F1} WPM");
            }
            intervals.Add(ms);
        }
        Check(!intervals[0].SequenceEqual(intervals[1]),"same line has distinct rhythms in two sessions");
        record["intervals"]=intervals;
        if(rhythm)record["rhythm"]=rounds;
    }

    // Short session-paced A/B sample on the local buttons. No model calls.
    async Task Tempo(){
        Console.WriteLine("Controller "+Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
            File.ReadAllBytes(typeof(Desktop).Assembly.Location))));
        string[] targets=["next","wide","br","bl","near","tiny","wide","next","near"];
        foreach(string id in targets.Distinct())Area(id);
        await Act(Hands(),"move",Middle(Area("near")));
        var state=new SessionBehavior(3489);
        state.Begin("Click the requested button.",false);
        var d=new Desktop(stop,Pace.Humanized,state.Hands);
        List<object> results=[];
        foreach(string id in targets){
            stop.ThrowIfCancellationRequested();
            var area=Area(id);
            var origin=Cursor.Position;
            var before=Clicks(await site.Report(),id);
            var f=await d.Look(window);
            state.Observe(window,f);
            await site.Take();
            var action=At(f,"click",Middle(area));
            var start=Stopwatch.GetTimestamp();
            await d.Pointer(window,f,action);
            var dispatch=Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            var sentAt=Environment.TickCount64;
            await InputPacing.Transition(Pace.Humanized,d.Human,action,new("click"),sentAt,null,stop);
            var total=Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            var all=await site.Take();
            var press=Of(all,"pointerdown").Single();
            var release=Of(all,"pointerup").Single();
            // A pressed button can repaint and produce a stationary pointer
            // event. Only motion delivered before the button went down counts.
            var moves=Of(all.TakeWhile(e=>Text(e,"k")!="pointerdown"),"move");
            Check(moves.Length>=3&&moves.All(e=>e.GetProperty("trusted").GetBoolean())&&
                press.GetProperty("trusted").GetBoolean()&&release.GetProperty("trusted").GetBoolean()&&
                Text(press,"on")==id&&Text(release,"on")==id&&area.Contains(Cursor.Position)&&
                Clicks(await site.Report(),id)==before+1&&Released()&&Desktop.InFront(window.Window),
                $"one trusted click and release on {id}");
            var travel=Number(moves[^1],"t")-Number(moves[0],"t");
            var dwell=Number(press,"t")-Number(moves[^1],"t");
            var hold=Number(release,"t")-Number(press,"t");
            double jump=moves.Zip(moves.Skip(1),(a,b)=>Math.Sqrt(Math.Pow(Number(a,"x")-Number(b,"x"),2)+
                Math.Pow(Number(a,"y")-Number(b,"y"),2))/Math.Max(1,(Number(b,"t")-Number(a,"t"))/16.7)).Max();
            var distance=Math.Sqrt(Math.Pow(Cursor.Position.X-origin.X,2)+Math.Pow(Cursor.Position.Y-origin.Y,2));
            Console.WriteLine($"Sample {id} / {distance:F0}px / travel {travel:F0} / dwell {dwell:F0} / hold {hold:F0} / click {dispatch:F0} / batch {total:F0} / step {jump:F1}");
            Check(hold is >=35 and <=260&&jump<=75&&dwell>=0,"bounded click hold and normalized movement step");
            results.Add(new{id,distance,travel,dwell,hold,dispatch,total,jump});
        }
        record["tempo"]=results;
    }
    // POINTER
    async Task Pointer(){
        await Act(Hands(),"move",Middle(Area("pane")));
        await site.Take();
        List<object> strokes=[];
        // Each family once on a long approach, then varied distances and edges.
        async Task Press(string id,StrokeKind? force){
            var desktop=Hands(force);
            var area=Area(id);
            var from=Cursor.Position;
            double before=Clicks(await site.Report(),id);
            await site.Take();
            await Act(desktop,"click",Middle(area));
            var all=await site.Take();
            var path=desktop.Human!.Latest!;
            var press=Of(all,"pointerdown").Single();var release=Of(all,"pointerup").Single();
            double hold=Number(release,"t")-Number(press,"t");
            var moves=Of(all,"move");
            double[] gaps=[..Gaps(moves.Select(e=>Number(e,"t"))).Where(g=>g>0)];
            // Windows may merge two steps into one event. Then twice the time has passed as well.
            double jump=moves.Zip(moves.Skip(1),(a,b)=>Math.Sqrt(Math.Pow(Number(a,"x")-Number(b,"x"),2)+Math.Pow(Number(a,"y")-Number(b,"y"),2))/Math.Max(1,(Number(b,"t")-Number(a,"t"))/16.7)).DefaultIfEmpty(0).Max();
            Check(Clicks(await site.Report(),id)==before+1&&Text(press,"on")==id&&area.Contains(Cursor.Position)&&path.Kind is var kind&&(force==null||kind==force),
                $"{path.Kind} stroke of {Math.Sqrt(Math.Pow(Cursor.Position.X-from.X,2)+Math.Pow(Cursor.Position.Y-from.Y,2)):F0} px clicks {id} once");
            Check(hold is >=35 and <=260&&jump<=75,$"{id}: hold {hold:F0} ms, longest step {jump:F0} px");
            strokes.Add(new{id,kind=path.Kind.ToString(),planned=path.Milliseconds,hold,jump,meanGap=gaps.DefaultIfEmpty(0).Average(),
                offset=new[]{Cursor.Position.X-Middle(area).X,Cursor.Position.Y-Middle(area).Y},path=moves.Select(e=>new[]{Number(e,"t"),Number(e,"x"),Number(e,"y")})});
        }
        await Press("wide",StrokeKind.Overshoot);
        await Press("bl",StrokeKind.Correction);
        await Press("tr",StrokeKind.Sweep);
        await Press("near",null);
        await Press("next",StrokeKind.Direct);
        foreach(var id in new[]{"tl","br","tiny","link","hover"})await Press(id,null);
        Check(Number(await site.Report(),"hovered")>=1,"a control that changes under the pointer is still clicked");
        // Hover opens the menu. The item only exists while the pointer rests there.
        await Act(Hands(),"move",Middle(Area("open")));
        await Press("item2",null);
        // Endpoints of repeated visits to one control.
        List<Point> ends=[];
        foreach(var id in new[]{"near","wide","near","wide","near","wide"}){await Act(Hands(),"click",Middle(Area(id)));if(id=="wide")ends.Add(new(Cursor.Position.X-Area(id).X,Cursor.Position.Y-Area(id).Y));}
        Check(ends.Distinct().Count()>1,"repeated visits end at different places inside the control");
        // A text field needs the exact point, because it places the caret.
        var field=Middle(Area("single"));
        await Act(Hands(),"click",field);
        Check(Math.Abs(Cursor.Position.X-field.X)<=2&&Math.Abs(Cursor.Position.Y-field.Y)<=2,"a text field is clicked at the requested point");
        record["pointer"]=strokes;
    }
    async Task Interrupt(){
        // While the control is being identified, before the pointer has moved at all.
        foreach(bool nudge in new[]{true,false}){
            Cursor.Position=Middle(Area("pane"));
            double before=Clicks(await site.Report(),"wide");
            using var cancel=new CancellationTokenSource();
            var desktop=Hands(cancel:cancel.Token);
            var frame=await desktop.Look(window=Desktop.Refresh(window));
            var pressing=desktop.Pointer(window,frame,At(frame,"click",Middle(Area("wide"))));
            bool early=desktop.Human!.Latest==null;
            if(nudge)MouseEvent(1,45,30,0,0);else cancel.Cancel();
            string outcome="click completed";
            try{await pressing;}
            catch(InteractionChangedException){outcome="interrupted";}
            catch(OperationCanceledException){outcome="cancelled";}
            Check(early&&desktop.Human.Latest==null&&outcome==(nudge?"interrupted":"cancelled")&&Clicks(await site.Report(),"wide")==before,
                $"{(nudge?"mouse movement":"cancelling")} while the control is identified prevents the click ({outcome})");
        }
        // Interrupt and cancel during each new phase.
        foreach(var kind in new[]{StrokeKind.Overshoot,StrokeKind.Correction})
            foreach(bool resting in new[]{true,false})
                foreach(bool nudge in new[]{true,false}){
                    Cursor.Position=Middle(Area("pane"));
                    var target=Area("wide");
                    double before=Clicks(await site.Report(),"wide");
                    using var cancel=new CancellationTokenSource();
                    var desktop=Hands(kind,cancel.Token);
                    using var over=new CancellationTokenSource();
                    bool reached=false;
                    var watch=Task.Run(()=>{
                        while(!over.IsCancellationRequested){
                            if(desktop.Human!.Latest is {} p&&(resting?p.Resting&&p.Index==0:p.Index==1&&!p.Done)){
                                reached=true;
                                if(nudge)MouseEvent(1,45,30,0,0);else cancel.Cancel();
                                return;
                            }
                            Thread.SpinWait(100);
                        }
                    });
                    string outcome="click completed";
                    try{await Act(desktop,"click",Middle(target));}
                    catch(InteractionChangedException){outcome="interrupted";}
                    catch(OperationCanceledException){outcome="cancelled";}
                    over.Cancel();await watch;
                    Check(reached&&outcome==(nudge?"interrupted":"cancelled")&&Clicks(await site.Report(),"wide")==before&&Released(),
                        $"{(nudge?"mouse movement":"cancelling")} {(resting?"in the pause before":"during")} the final part of a {kind} stroke prevents the click ({outcome})");
                }
    }
    static double Clicks(JsonElement report,string id)=>report.GetProperty("clicks").TryGetProperty(id,out var n)?n.GetDouble():0;

    // SCROLLING
    async Task Scroll(){
        var pane=Middle(Area("pane"));
#if CONTINUITY_CANDIDATE
        var state=new SessionBehavior(213);
        state.Begin("Find a line in this pane",false);
        var careful=new Desktop(stop,Pace.Humanized,state.Hands);
        await site.Take();
        await Act(careful,"scroll",pane,6);
        var topEvents=Of(await site.Take(),"wheel");
        Check(careful.WheelSent==0&&topEvents.Length==0&&Number(await site.Report(),"pane")==0&&
              careful.WheelStop!=null,"no wheel events spill out of a known pane at the top");
#endif
        List<object> wheels=[];
        double dpr=Number(await site.Report(),"dpr");
        foreach(int amount in new[]{-5,-8,-6,3}){
            await site.Take();
            double top=Number(await site.Report(),"pane");
            await Act(Hands(),"scroll",pane,amount);
            await Task.Delay(350);
            var ticks=Of(await site.Take(),"wheel");
            var now=await site.Report();
            double[] gaps=Gaps(ticks.Select(e=>Number(e,"t")));
            Check(ticks.Length==Math.Abs(amount)&&ticks.All(e=>Math.Sign(Number(e,"dy"))==-Math.Sign(amount)),$"scroll {amount} arrives as {ticks.Length} single ticks");
            Check(Math.Sign(Number(now,"pane")-top)==-Math.Sign(amount)&&Number(now,"page")==0,$"only the region under the pointer moves ({Number(now,"pane")-top:F0} px)");
            Check(gaps.All(g=>g is >=25 and <=950),$"ticks arrive one at a time without long stalls ({string.Join(" ",gaps.Select(g=>g.ToString("F0")))} ms)");
            wheels.Add(new{amount,gaps,moved=Number(now,"pane")-top,delta=ticks.Select(e=>Number(e,"dy"))});
        }
        // Stop inside a gesture, once by cancelling and once with the mouse.
        foreach(bool nudge in new[]{true,false}){
            Cursor.Position=pane;
            using var cancel=new CancellationTokenSource();
            int count=0;
            void Trip(Desktop.Sent x){if((x.Mouse&0x800)!=0&&++count==4){if(nudge)MouseEvent(1,45,30,0,0);else cancel.Cancel();}}
            Desktop.InputProbe+=Trip;
            string outcome="scroll completed";
            try{await Act(Hands(cancel:cancel.Token),"scroll",pane,-10);}
            catch(InteractionChangedException){outcome="interrupted";}
            catch(OperationCanceledException){outcome="cancelled";}
            finally{Desktop.InputProbe-=Trip;}
            await Task.Delay(300);
            Check(count==4&&outcome==(nudge?"interrupted":"cancelled"),$"{(nudge?"mouse movement":"cancelling")} between ticks stops the scroll at once ({count} of 10 ticks)");
        }
        // The address bar, typed by the same code that production uses.
        var desktop=Hands();
        string address=site.Address+"read";
        await Key(desktop,"key","ctrl+l");
        await desktop.Keyboard(window=Desktop.Refresh(window),new("type",address),null,addressOnly:true);
        bool ready=await desktop.AddressReady(window,address)||await desktop.AddressReady(window,address);
        Check(ready,"the typed address is read back exactly");
        await Key(desktop,"key","enter");
        for(int i=0;i<100&&Text(await site.Report(),"path")!="/read";i++)await Task.Delay(50);
        window=Desktop.IdentifyContext(window.Window)!;
        await Task.Delay(500);
        Find("side");
        var first=await desktop.Look(window);
        HashSet<Point> places=[];
        for(int i=0;i<6;i++)places.Add(await desktop.ReadingPoint(window,first));
        Check(places.Count>1,$"the reading position varies over the article ({places.Count} places in 6)");
        Check(desktop.ReadingTicks(window,first) is >=3 and <=6,"a reading step suits the size of the view");
        // A fixed step, so that the strip shared by the last two views always holds text.
        // A blank strip gives no answer by design, and then nothing is corrected.
        const int step=4;
        async Task<(ScrollShift.Moved? Seen,double Real,Frame After,double View)> Step(int ticks,Point place){
            var view=await desktop.Look(window);
            double from=Number(await site.Report(),"page");
            await desktop.Pointer(window,view,new("scroll",X:place.X,Y:place.Y,Amount:ticks));
            await Task.Delay(500);
            var after=await desktop.Look(window);
            var report=await site.Report();
            double scale=dpr*after.ImageSize.Height/after.Bounds.Height;
            return (ScrollShift.Measure(view,after,Math.Abs(ticks)*Desktop.TickHeight(window,view)),(Number(report,"page")-from)*scale,after,Number(report,"view")*scale);
        }
        var place=places.First();
        var normal=await Step(-step,place);
        Check(normal.Real>0&&normal.Seen is {} m&&Math.Abs(m.Shift-normal.Real)<=2&&ScrollShift.Back(m,step)==0,
            $"a reading step of {step} ticks is measured from the picture and needs no correction ({normal.Seen?.Shift} of {normal.Real:F0} px)");
        // Make the window shorter until a fixed step skips lines, then take it back.
        var bounds=Frame.Rect(window.Window);
        double tick=normal.Real/step*bounds.Height/first.ImageSize.Height;
        double chrome=bounds.Height-normal.View*bounds.Height/first.ImageSize.Height,header=52*dpr;
        SetWindowPos(window.Window,0,bounds.X,bounds.Y,bounds.Width,(int)(chrome+header+tick*5/.945),0x14);
        await Task.Delay(700);
        window=Desktop.IdentifyContext(window.Window)!;
        var skipped=await Step(-5,place with{Y=place.Y*2/3});
        int back=skipped.Seen is {} seen?ScrollShift.Back(seen,5):0;
        Check(skipped.Seen!=null&&Math.Abs(skipped.Seen.Value.Shift-skipped.Real)<=2&&back is 1 or 2,
            $"a step that skips lines is noticed ({skipped.Seen?.Shift} of {skipped.Seen?.Band} px, {back} back)");
        var returned=await Step(back,place with{Y=place.Y*2/3});
        Check(returned.Real<0&&-returned.Real<skipped.Real/2,$"one small correction brings the skipped lines back ({returned.Real:F0} px)");
        record["scroll"]=new{wheels,step,normal=normal.Real,skipped=skipped.Real,corrected=returned.Real};
    }

    // COMPLETE SESSIONS
    // Stands in for the model. Requests never leave this process: this handler answers them.
    sealed class Planner(Func<JsonElement,Task<string>> plan,int responseMs=300):HttpMessageHandler
    {
        internal int Calls;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken stop){
            Calls++;
            using var body=JsonDocument.Parse(await request.Content!.ReadAsStringAsync(stop));
            var text=body.RootElement.GetProperty("messages")[0].GetProperty("content").EnumerateArray().Last().GetProperty("text").GetString()!;
            using var payload=JsonDocument.Parse(text);
            string reply=await plan(payload.RootElement);
            if(responseMs>0)await Task.Delay(responseMs,stop);
            return new(HttpStatusCode.OK){Content=new StringContent(JsonSerializer.Serialize(new{type="message",stop_reason="end_turn",
                content=new[]{new{type="text",text=reply}},usage=new{input_tokens=1,output_tokens=1}}))};
        }
    }
    // Runs the production session loop again and again over the same page. Every step is chosen
    // from what the page reports, so work that was lost or done twice shows up as a wrong result.
    async Task Session(bool sustained=false){
        Environment.SetEnvironmentVariable("ANTHROPIC_API_KEY","local-test");
        var duration=Stopwatch.StartNew();
        string expected="";double clicks=0,pane=0;bool read=false,back=false;
        async Task<string> Plan(JsonElement payload){
            if(payload.GetProperty("reviewDraft").ValueKind==JsonValueKind.String)return """[{"op":"verified"}]""";
            var page=await site.Report();
            var size=payload.GetProperty("image");
            var bounds=Frame.Rect(window.Window);
            object Aim(string op,Point p,int? amount=null,bool ahead=false){
                int x=(int)((p.X-bounds.X+.5)*size[0].GetInt32()/bounds.Width),y=(int)((p.Y-bounds.Y+.5)*size[1].GetInt32()/bounds.Height);
                return amount is {} n?new{op,x,y,amount=n}:ahead?new{op,x,y,readAhead=true}:new{op,x,y};
            }
            object[] next;
            if(Text(page,"path")=="/read"){read|=Number(page,"page")>0;back=true;next=[new{op="key",value="alt+left"}];}
            else if(payload.GetProperty("resume").GetBoolean()&&Text(page,"single") is {Length:>0} prefix&&
                    prefix.Length<expected.Length&&expected.StartsWith(prefix,StringComparison.Ordinal))
                next=[new{op="type",value=expected[prefix.Length..]}];
            else if(Text(page,"single")!=expected)next=[Aim("click",Middle(areas["single"])),new{op="key",value="ctrl+a"},new{op="type",value=expected}];
            else if(Number(page,"pane")==pane)next=[Aim("scroll",Middle(areas["pane"]),pane>2000?5:-5)];
            else if(Clicks(page,"near")==clicks)next=[Aim("click",Middle(areas["near"]))];
            else if(!back)next=[Aim("click",Middle(areas["article"]),ahead:true)];
            else next=[new{op="done",value="Finished "+expected}];
            return JsonSerializer.Serialize(next);
        }
        // The scroll stage leaves the browser on the other page, in a shorter window.
        SetWindowPos(window.Window,0,60,20,1240,820,0x14);
        var opener=Hands();
        if(Text(await site.Report(),"path")=="/read"){
            await Key(opener,"key","alt+left");
            for(int i=0;i<100&&Text(await site.Report(),"path")!="/";i++)await Task.Delay(50);
        }
        await Task.Delay(400);
        window=Desktop.IdentifyContext(window.Window)!;
        // Chrome only builds its accessibility tree once a program has asked for it.
        await opener.Look(window);
        areas.Clear();
        foreach(var id in new[]{"single","pane","near","article"})Area(id);
        using var planner=new Planner(Plan);
        using var client=new HttpClient(planner);
        using var session=new VisionSession(Provider.Api,client);
        List<string> log=[];
        List<double> seconds=[],gaps=[];
        long last=0;
        void Watch(Desktop.Sent x){long now=Stopwatch.GetTimestamp();if(last!=0)gaps.Add(Stopwatch.GetElapsedTime(last,now).TotalMilliseconds);last=now;}
        async Task<string> Round(string text,bool visit,CancellationToken cancel,bool resume=false){
            var now=await site.Report();
            if(!resume){expected=text;clicks=Clicks(now,"near");pane=Number(now,"pane");read=false;back=!visit;}
            window=Desktop.IdentifyContext(window.Window)!;
            return await session.Run("Fill in the form on this page",window,resume,true,false,false,Pace.Humanized,VideoMode.Hybrid,window.Window,log.Add,_=>{},cancel);
        }
        Desktop.InputProbe+=Watch;
        try{
            for(int i=1;i<=10||sustained&&duration.Elapsed<TimeSpan.FromMinutes(15);i++){
                bool visit=i%3==0,nudge=i is 4 or 8;
                int events=0;
                void Bump(Desktop.Sent x){
                    // Once in the middle of the text, once in the middle of a scroll.
                    if((i==4?x.Kind==1&&(x.Flags&2)==0:(x.Mouse&0x800)!=0)&&++events==(i==4?7:3))MouseEvent(1,45,30,0,0);
                }
                if(nudge)Desktop.InputProbe+=Bump;
                log.Clear();last=0;
                var clock=Stopwatch.StartNew();
                string result;
                bool yielded=false;
                try{result=await Round($"Round {i} is ok",visit,stop);}
                catch(OperatorIntervention)when(nudge){yielded=true;result="";}
                finally{if(nudge)Desktop.InputProbe-=Bump;}
                if(nudge){
                    Check(yielded&&Released()&&session.PausedRequest!=null,"simulated intervention yields control");
                    stop.ThrowIfCancellationRequested();
                    result=await Round("",visit,stop,resume:true);
                }
                seconds.Add(clock.Elapsed.TotalSeconds);
                var page=await site.Report();
                string text=Text(page,"single");double pressed=Clicks(page,"near")-clicks,moved=Number(page,"pane")-pane;
                Check(result=="Finished "+expected&&(visit||text==expected&&pressed==1&&moved!=0),
                    $"round {i} finished {(visit?"with a visit to another page ":"")}{(nudge?"after an interruption ":"")}in {clock.Elapsed.TotalSeconds:F1} s"+(result=="Finished "+expected?"":" / "+result+" / "+string.Join(" / ",log.TakeLast(8))));
                if(visit)Check(read,$"round {i} read two views of the article");
                Check(yielded==nudge&&Released(),$"round {i} {(nudge?"noticed the interruption":"ran without interruption")} and holds nothing down");
            }
            // Stop inside the text, then continue the same request.
            using(var cancel=CancellationTokenSource.CreateLinkedTokenSource(stop)){
                int presses=0;
                void Trip(Desktop.Sent x){if(x.Kind==1&&(x.Flags&2)==0&&++presses==8)cancel.Cancel();}
                Desktop.InputProbe+=Trip;
                bool stopped=false;
                try{await Round("Stopped and resumed",false,cancel.Token);}catch(OperationCanceledException){stopped=true;}
                finally{Desktop.InputProbe-=Trip;}
                int at=presses;
                await Task.Delay(300);
                Check(stopped&&presses==at&&Released()&&Text(await site.Report(),"single")!=expected,"stopping a session ends input at once");
                string result=await Round("",false,stop,resume:true);
                var page=await site.Report();
                Check(result=="Finished "+expected&&Text(page,"single")==expected&&Clicks(page,"near")-clicks==1,"a stopped session continues and does nothing twice");
            }
        }finally{Desktop.InputProbe-=Watch;}
        double[] plain=[..seconds.Where((_,i)=>(i+1)%3!=0&&i is not (3 or 7))];
        Check(plain.Last()<plain.First()*1.5&&plain.Max()<plain.Order().ElementAt(plain.Length/2)*1.6,$"later rounds are not slower ({string.Join(" ",plain.Select(x=>x.ToString("F1")))} s)");
        Check(gaps.Max()<15000,$"no wait without input is long ({gaps.Max()/1000:F1} s at most, {planner.Calls} decisions)");
        Check(session.Behavior.Requests==seconds.Count+1&&session.Behavior.Stored is >0 and <=24,"resume preserves request count and memory is bounded");
        if(sustained)Check(duration.Elapsed.TotalMinutes>=15,$"endurance {seconds.Count} rounds in {duration.Elapsed.TotalMinutes:F2} minutes");
        record["session"]=new{seconds,gaps,elapsed=duration.Elapsed.TotalSeconds,requests=session.Behavior.Requests};
    }

    async Task Feedback(){
        var desktop=new Desktop(stop,Pace.Humanized,new SessionBehavior(7).Hands);
        await Act(desktop,"move",Middle(Area("near")));
        var p=Middle(Area("replace"));
        bool rejected=false;
        try{await Act(desktop,"click",p);}
        catch(Reobserve ex){Console.WriteLine(ex.Message);rejected=true;}
        var report=await site.Report();
        Check(rejected&&Clicks(report,"replace")==0&&Clicks(report,"replacement")==0&&
            Find("replacement").Current.Name=="Changed","replacement at identical coordinates receives no click");
        await Act(desktop,"click",Middle(Area("single")));
        await Key(desktop,"key","ctrl+a");
        await site.Take();
        const string phrase="minimum typing winter summer river mountain";
        await Key(desktop,"type",phrase);
        var events=Of(await site.Take(),"keydown","keyup");
        var held=new HashSet<string>();int overlap=0;
        foreach(var e in events){
            string code=Text(e,"code");
            if(Text(e,"k")=="keydown"){
                if(held.Count>0)overlap++;
                if(!held.Add(code)||held.Count>2)throw new Exception("Unexpected repeated or third key");
            }else if(!held.Remove(code))throw new Exception("Release without key");
        }
        Check(held.Count==0&&overlap>0&&Text(await site.Report(),"single")==phrase,$"coordinated typing has {overlap} overlaps, exact text and balanced releases");
        await Key(desktop,"key","ctrl+a");
        using var cancel=CancellationTokenSource.CreateLinkedTokenSource(stop);
        int down=0;bool stopped=false;
        void Watch(Desktop.Sent input){
            if(input.Kind!=1)return;
            down+=(input.Flags&2)==0?1:-1;
            if(down==2)cancel.Cancel();
        }
        Desktop.InputProbe+=Watch;
        try{await Key(new Desktop(cancel.Token,Pace.Humanized,new SessionBehavior(7).Hands),"type",phrase);}
        catch(OperationCanceledException){stopped=true;}
        finally{Desktop.InputProbe-=Watch;}
        Check(stopped&&down==0&&Released(),"cancelling an overlapping pair releases both keys");

        await Act(desktop,"click",Middle(Area("multi")));
        int dispatched=0;
        void Count(Desktop.Sent key){if(key.Kind==1&&(key.Flags&2)==0)dispatched++;}
        Desktop.InputProbe+=Count;
        bool caught=false;
        const string sample="one more sample";
        try{await Key(desktop,"type",sample);}
        catch(Reobserve ex){
            Console.WriteLine(ex.Message);
            caught=ex.Message.Contains("4 of 15")&&ex.Message.Contains("space")&&ex.Message.Contains("started empty");
        }finally{Desktop.InputProbe-=Count;}
        Check(caught&&dispatched==4&&Text(await site.Report(),"multi")=="one "&&Released(),
            "disabled web field stops after the trailing space without dispatching a fifth key");
#if CONTINUITY_CANDIDATE
        var cue=await desktop.ReviewPausedEntry(window);
        Console.WriteLine("Entry review / "+cue);
        Check(cue!=null&&cue.Contains("first 4 units")&&!cue.Contains(sample)&&Released(),
            "wait for the disabled field to re-enable and verify the prefix without disclosing text");
        Check(await desktop.ReviewPausedEntry(window)==null,"interrupt evidence consumed once");
        await Act(desktop,"click",Middle(Area("multi")));
        await Key(desktop,"key","end");
        await Key(desktop,"type",sample[4..]);
        Check(Text(await site.Report(),"multi")==sample&&Released(),"resumed suffix preserves the trailing space and exact text");
#else
        await Task.Delay(1450,stop);
        await Act(desktop,"click",Middle(Area("multi")));
        await Key(desktop,"key","ctrl+a");
        await Key(desktop,"type",sample);
        Check(Text(await site.Report(),"multi")==sample&&Released(),"verified replacement of only the interrupted sample is exact");
#endif
    }

    async Task Exam(){
        // Only the local page is available. The real planner sees screenshots,
        // never these expected answers or the event reports.
        var targets=new[]{"single","multi","near","next","wide"}.Select(Area).ToArray();
        bool Permit(VisualAction a,Frame? f)=>a.Op switch{
            "done" or "verified" or "see" or "wait" or "zoom"=>true,
            "key"=>a.Value?.ToLowerInvariant() is "ctrl+a" or "tab" or "shift+tab" or "backspace",
            "type"=>a.Value is {Length:<60} value&&value.All(c=>char.IsAsciiLetterOrDigit(c)||c==' '),
            "click" or "move"=>f!=null&&a.Fits(f)&&targets.Any(t=>t.Contains(Desktop.Locate(f,a.X!.Value,a.Y!.Value))),
            _=>false
        };
        using var session=new VisionSession(Provider.Terra){StudyWindow=window.Window,StudyAllows=Permit};
        var tasks=new[]{
            ("Read the lab table. Type only the name of the lowest cost material into the small single-line field at left. Then click Near once.","Balsa","","near"),
            ("Compare costs in the lab table. Type only the difference between highest and lowest cost as digits into the large multiline field at left. Click Next once.","Balsa","17","next"),
            ("Replace the text in the small single-line field with the name of the highest cost material. Preserve the large field. Click Wide target once.","Copper","17","wide")
        };
        int passed=0;
        foreach(var (goal,single,multi,id) in tasks){
            var prior=await site.Report();
            var sw=Stopwatch.StartNew();
            string answer=await session.Run(goal+" Stay on this local page, no navigation. Verify the fields visually, then finish.",Desktop.Refresh(window),false,true,false,false,Pace.Humanized,VideoMode.Hybrid,window.Window,Console.WriteLine,_=>{},stop);
            var page=await site.Report();
            bool ok=Text(page,"single")==single&&Text(page,"multi")==multi&&
                new[]{"near","next","wide"}.All(k=>Clicks(page,k)-Clicks(prior,k)==(k==id?1:0));
            if(ok)passed++;
            Console.WriteLine($"REAL {id} {(ok?"PASS":"FAIL")} {sw.Elapsed.TotalSeconds:F2}s | {answer}");
        }
        Check(passed==tasks.Length,$"real planner completed {passed}/{tasks.Length} local tasks with exact fields and clicks");
    }

    async Task Study(Pace pace){
        var opener=new Desktop(stop,pace);
        await opener.Look(window);
        var begin=Middle(Area("begin"));
        var frame=await opener.Look(window);
        await opener.Pointer(window,frame,At(frame,"click",begin));
        await Task.Delay(400,stop);
        // All browser interaction stays within this single temporary Chrome window.
        // Never disclose a task's expected answers, layout or event reports to the planner.
        bool Permit(VisualAction action,Frame? view)=>action.Op switch{
            "done" or "verified" or "see" or "wait" or "zoom"=>true,
            "key"=>action.Value?.ToLowerInvariant() is "ctrl+a" or "tab" or "shift+tab" or "backspace" or "down" or "end" or "home",
            "type"=>action.Value is {Length:<=56} value&&value.All(c=>char.IsAsciiLetterOrDigit(c)||c==' '),
            "move" or "click" or "scroll"=>view!=null&&action.Fits(view)&&action.Y>view.ImageSize.Height*.13,
            _=>false
        };
        using var session=new VisionSession(Provider.Terra){StudyWindow=window.Window,StudyAllows=Permit};
        string[] steps=["Click the requested button once","Copy the sample","Compare weights","Find the requested code by scrolling the list","Resume typing after the brief interruption","Compare the new weights"];
        for(int i=0;i<steps.Length;i++){
            var page=await site.Report();
            Check(Number(page,"index")==i,$"ready for task {i+1}");
            string goal=$"Complete only task {i+1} on this local lab page. {steps[i]}. Follow its exercise instructions using the visible samples. Click Continue once if present. Never skip. Stay on this page. Stop when the next task or Session complete appears. Leave the next task untouched. If interrupted while typing, wait until the answer field is available, inspect it and finish just that sample.";
            if(InputRules.Scope(goal,true).ObserveOnly)throw new InvalidOperationException("Exercise instructions unexpectedly request observation.");
            string answer=await session.Run(goal,Desktop.Refresh(window),false,true,false,false,pace,VideoMode.Hybrid,window.Window,Console.WriteLine,_=>{},stop);
            Console.WriteLine($"Study task {i+1} / {answer}");
            var after=await site.Report();
            record["study"]=after.GetProperty("summary").Clone();
            record["pace"]=pace.ToString();
            Check(Number(after,"index")==i+1,$"task {i+1} advanced exactly once");
        }
        var rows=(await site.Report()).GetProperty("summary").GetProperty("rows").EnumerateArray().ToArray();
        int correct=rows.Count(row=>row.GetProperty("success").GetBoolean());
        Check(correct==6,$"study {correct}/6 correct with {pace}");
    }

    // Deterministic decisions in the actual session loop. Only a temporary local
    // editor, no external provider and no artificial planner or typing speedup.
    async Task Refocus(){
        Environment.SetEnvironmentVariable("ANTHROPIC_API_KEY","local-test");
        Console.WriteLine("Controller "+Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
            File.ReadAllBytes(typeof(Desktop).Assembly.Location))));
        await Hands().Look(window);
        var area=Area("multi");
        Point point=Middle(area);
        foreach(var speed in new[]{Pace.Humanized,Pace.Robot}){
            // The series page advances to its next threshold on every
            // interruption, even during a suffix. Exercise both stops.
            var phrase=speed==Pace.Humanized?"top box up":"top box red x";
            int[] cuts=speed==Pace.Humanized?[3,7]:[11];
            if(speed==Pace.Robot){
                var clear=new Desktop(stop,Pace.Robot);
                await Act(clear,"click",point);
                await Key(clear,"key","ctrl+a");
                await Key(clear,"key","backspace");
            }
            Check(Text(await site.Report(),"multi")=="","empty refocus fixture");
            await site.Take();
            int step=0;
            async Task<string> Plan(JsonElement payload){
                var page=await site.Report();
                var size=payload.GetProperty("image");
                var bounds=Frame.Rect(window.Window);
                var click=new{op="click",x=(int)((point.X-bounds.X+.5)*size[0].GetInt32()/bounds.Width),
                    y=(int)((point.Y-bounds.Y+.5)*size[1].GetInt32()/bounds.Height)};
                var value=Text(page,"multi");
                if(payload.GetProperty("reviewDraft").ValueKind==JsonValueKind.String&&value==phrase)
                    return """[{"op":"verified"}]""";
                object[] plan=step++ switch{
                    0 when value==""=>[click,new{op="type",value=phrase}],
                    int n when n>0&&n<=cuts.Length&&value==phrase[..cuts[n-1]]=>
                        [click,new{op="key",value="end"},new{op="type",value=phrase[cuts[n-1]..]}],
                    int n when n==cuts.Length+1&&value==phrase=>[new{op="done",value="Confirmed"}],
                    _=>throw new InvalidOperationException("Unexpected refocus state")
                };
                return JsonSerializer.Serialize(plan);
            }
            bool Allowed(VisualAction a,Frame? f)=>a.Op switch{
                "click"=>f!=null&&a.Fits(f)&&area.Contains(Desktop.Locate(f,a.X!.Value,a.Y!.Value)),
                "key"=>a.Value=="end",
                "type"=>a.Value==phrase||cuts.Any(c=>a.Value==phrase[c..]),
                "done" or "verified"=>true,
                _=>false
            };
            using var planner=new Planner(Plan,0);
            using var client=new HttpClient(planner);
            using var session=new VisionSession(Provider.Api,client){StudyWindow=window.Window,StudyAllows=Allowed};
            var log=new List<string>();
            string result=await session.Run("Enter the requested short note in the local form and check it.",
                window,false,true,false,false,speed,VideoMode.Hybrid,window.Window,
                s=>{log.Add(s);Console.WriteLine(s);},_=>{},stop);
            var final=await site.Report();
            var events=await site.Take();
            var edits=Of(events,"input");
            Check(result=="Confirmed"&&Text(final,"multi")==phrase&&Text(final,"single")==""&&
                edits.Length==phrase.Length&&edits.All(e=>Text(e,"on")=="multi"&&e.GetProperty("trusted").GetBoolean())&&
                Released()&&Desktop.InFront(window.Window),$"{speed} exact interrupted text, trusted edits and release");
            Check(log.Count(s=>s.Contains("No End key needed"))==cuts.Length&&Of(events,"keydown").All(e=>Text(e,"key")!="End"),
                $"{speed} verified the insertion point without sending End");
            Check(log.Count(s=>s.Contains("Conditional suffix confirmed"))==cuts.Length,
                $"{speed} each conditional plan waited for the enabled field");
            bool overlap=log.Any(s=>System.Text.RegularExpressions.Regex.IsMatch(s,@"resume-overlap \[[1-9]\d*,[1-9]\d*\]"));
            Check(overlap==(speed==Pace.Humanized),$"{speed} refocus preparation matches the selected mode");
            bool flowed=log.Any(s=>System.Text.RegularExpressions.Regex.IsMatch(s,@"resume-flow \[[1-9]\d*\]"));
            bool prepared=log.Any(s=>System.Text.RegularExpressions.Regex.IsMatch(s,@"refocus-preparation \[[1-9]\d*\]"));
            Check(flowed==(speed==Pace.Humanized)&&prepared==(speed==Pace.Humanized),
                $"{speed} fluent return applies only to the first verified suffix");
        }
    }

    async Task BoundaryTrials(){
        const string phrase="blue sky map";
        string[] labels=["restored end","caret reset","selected text","other field","late overwrite","second interruption","shorter prefix","caret moved during suffix"];
        foreach(var speed in new[]{Pace.Robot,Pace.Humanized}){
            for(int i=0;i<labels.Length;i++){
                var behavior=new SessionBehavior(257+i);
                if(i==7)behavior.Begin("Copy the note",false);
                var d=new Desktop(stop,speed,behavior.Hands);
                await Act(d,"click",Middle(Area("multi")));
                await Key(d,"key","ctrl+a");await Key(d,"key","backspace");
                Check(Text(await site.Report(),"multi")=="","editor cleared before the trial");
                await site.Take();
                async Task Refuse(string value){
                    try{await Key(d,"type",value);}
                    catch(Reobserve e){Console.WriteLine(e.Message);return;}
                    throw new Exception("Expected an interrupted or rejected entry.");
                }
                await Refuse(phrase);
                var cue=await d.ReviewPausedEntry(window);
                Console.WriteLine($"Resume {speed} {labels[i]} / {cue}");
                int cut=i==6?2:4;
                string suffix=phrase[cut..];
                var head=Of(await site.Take(),"input");
                Check(cue!=null&&!cue.Contains("blue")&&head.Length==4&&Text(await site.Report(),"multi")==phrase[..cut]&&Released(),
                    "only the four initial characters were sent");
                if(i==0){
                    await Refuse(phrase);
                    await Refuse(suffix.TrimStart());
                }
                if(i is 1 or 2 or 3){
                    await Refuse(suffix);
                    Check(Of(await site.Take(),"input").Length==0,"wrong caret or field blocked before typing");
                    if(i==3)await Act(d,"click",Middle(Area("multi")));
                }
                if(i==4){
                    await Key(d,"key","home");await site.Take();
                    await Refuse(suffix);
                    Check(Text(await site.Report(),"multi")=="kept by editor"&&Of(await site.Take(),"input").Length==0&&Released(),
                        "a late replacement survives a stale suffix plan");
                    continue;
                }
                var timer=Stopwatch.StartNew();
                bool omitted=await d.RedundantEnd(window,new("key","end"),new("type",suffix));
                if(!omitted)await Key(d,"key","end");
                if(i==5){
                    await Refuse(suffix);
                    var nextCue=await d.ReviewPausedEntry(window);
                    Check(nextCue?.Contains("first 7 units")==true&&Text(await site.Report(),"multi")==phrase[..7]&&Released(),
                        "the second interruption retained the full original prefix");
                    suffix=phrase[7..];
                }
                if(i==7){
                    await Refuse(suffix);
                    var moved=await d.ReviewPausedEntry(window);
                    Check(moved?.Contains("insertion point changed")==true&&
                        Text(await site.Report(),"multi")==phrase[..8]&&Released(),
                        $"{speed} stopped on a mid-suffix caret move before another printable key");
                    await Key(d,"key","end");
                    if(speed==Pace.Robot){
                        Console.WriteLine(d.Metrics.Report());
                        Check(d.Metrics.Report().Contains("resume-end ["),
                            "Robot confirmed delayed End before continuing");
                    }
                    suffix=phrase[8..];
                }
                await Key(d,"type",suffix);
                var final=await site.Report();
                var events=await site.Take();
                var edits=Of(events,"input");
                int ends=Of(events,"keydown").Count(e=>Text(e,"key")=="End");
                Console.WriteLine($"{speed} {labels[i]} / omitted={omitted}, End={ends}, edits={edits.Length}, {timer.ElapsedMilliseconds}ms");
                Check((i==3||omitted==(i is 0 or 5 or 6 or 7))&&ends==(omitted&&i!=7?0:1)&&
                    Text(final,"multi")==phrase&&Text(final,"single")==""&&edits.Length==phrase.Length-cut&&
                    edits.All(e=>Text(e,"on")=="multi"&&e.GetProperty("trusted").GetBoolean())&&Released(),
                    $"{speed} {labels[i]} resumed exactly once at the correct boundary");
            }
        }
    }
    async Task Series(){
        int[] lengths=[3,7,11,5];
        const string phrase="five samples go here";
        Console.WriteLine("Controller "+Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
            File.ReadAllBytes(typeof(Desktop).Assembly.Location))));
        int exact=0;
        for(int i=0;i<32;i++){
            // Each trial starts a separate request, as in VisionSession.Run.
            var lab=new Desktop(stop,Pace.Robot);
            int count=lengths[i%4];
            await Act(lab,"click",Middle(Area("multi")));
            await Key(lab,"key","ctrl+a");
            await Key(lab,"key","backspace");
            Check(Text(await site.Report(),"multi")=="","temporary editor is empty");
            await site.Take();
            bool stopped=false;
            int sent=0;
            void CountSent(Desktop.Sent e){if(e.Kind==1&&(e.Flags&2)==0)sent++;}
            Desktop.InputProbe+=CountSent;
            try{await Key(lab,"type",phrase);}
            catch(Reobserve){stopped=true;}
            finally{Desktop.InputProbe-=CountSent;}
            var cue=await lab.ReviewPausedEntry(window);
            var accepted=Of(await site.Take(),"input");
            var page=await site.Report();
            bool correct=sent==count&&cue!=null&&cue.Contains($"first {count} units");
            Check(stopped&&accepted.Length==count&&Text(page,"multi")==phrase[..count]&&
                accepted.All(e=>e.GetProperty("trusted").GetBoolean())&&Released()&&
                Text(page,"single")=="",$"trial {i+1} sent={sent}, accepted={count}, feedback={correct}, released");
            if(correct)exact++;
        }
        Check(exact==32,$"{exact}/32 lossless stops with precise recovery");
    }
    async Task RecoveryTrials(){
        string[] cues=["shorter prefix","extra content","empty again","differs","first 4 units","first 4 units","first 4 units"];
        string[] observed=["mo","moon extra","","q7chg","moon","moon","moon"];
        foreach(var pace in new[]{Pace.Humanized,Pace.Robot}){
            var hands=new SessionBehavior(73).Hands;
            for(int i=0;i<cues.Length;i++){
                var lab=new Desktop(stop,pace,hands);
                await Act(lab,"click",Middle(Area("multi")));
                await Key(lab,"key","ctrl+a");
                await Key(lab,"key","backspace");
                Check(Text(await site.Report(),"multi")=="","empty sample ready");
                await site.Take();
                bool stopped=false;
                int dispatched=0;
                void CountSent(Desktop.Sent key){if(key.Kind==1&&(key.Flags&2)==0)dispatched++;}
                Desktop.InputProbe+=CountSent;
                try{await Key(lab,"type","moon river");}
                catch(Reobserve e){Console.WriteLine(e.Message);stopped=true;}
                finally{Desktop.InputProbe-=CountSent;}
                var cue=await lab.ReviewPausedEntry(window,early:true);
                Check(lab.AwaitingEditor&&cue!=null&&!cue.Contains("moon")&&!cue.Contains("river"),
                    $"{pace} prepares only a conditional plan from a disabled editor");
                var view=await lab.Look(window);
                var plan=new VisualAction[]{At(view,"click",Middle(Area(i==6?"single":"multi"))),new("key","end"),new("type"," river")};
                var receipts=new List<string>();
                var eligible=await lab.ConfirmReturn(window,view,plan,receipts.Add);
                var hint=receipts.FirstOrDefault();
                if(i==5)Check(receipts.Any(s=>s.Contains("changed visually")||s.Contains("layout changed")),
                    $"{pace} changed scene discards an otherwise exact return");
                if(i==6)Check(receipts.Any(s=>s.Contains("outside the original field")),
                    $"{pace} incorrect return coordinates rejected");
                Check(eligible==(i==4)&&!lab.AwaitingEditor&&
                    !await lab.ConfirmReturn(window,view,plan,_=>{}),
                    $"{pace} one-shot conditional review accepts only the intact prefix");
                var events=Of(await site.Take(),"input");
                var actual=Text(await site.Report(),"multi");
                Console.WriteLine($"Review {pace} {i}: stopped={stopped}, expected={hint?.Contains(cues[i])}, observed={actual==observed[i]}, events={events.Length}, sent={dispatched}, released={Released()}");
                Check(stopped&&hint!=null&&hint.Contains(cues[i])&&!hint.Contains("moon")&&
                    !hint.Contains("q7chg")&&actual==observed[i]&&events.Length==4&&dispatched==events.Length&&
                    events.All(e=>e.GetProperty("trusted").GetBoolean())&&Released()&&
                    await lab.ReviewPausedEntry(window)==null,
                    $"{pace} {cues[i]} recognized once, no replay or disclosed text");
                if(i==4){
                    await Act(lab,"click",Middle(Area("single")));
                    await site.Take();
                    bool blockedEnd=false,blockedSuffix=false;
                    try{await lab.Keyboard(window,new("key","end"),null,conditional:true);}catch(Reobserve){blockedEnd=true;}
                    try{await lab.Keyboard(window,new("type"," river"),null,conditional:true);}catch(Reobserve){blockedSuffix=true;}
                    Check(blockedEnd&&blockedSuffix&&Of(await site.Take(),"input","keydown").Length==0&&Released(),
                        $"{pace} lost focus after validation blocks both End and suffix");
                }
                if(i is 1 or 2 or 3){
                    await Act(lab,"click",Middle(Area("multi")));
                    await site.Take();
                    bool blocked=false,protectedText=false;
                    try{await Key(lab,"type"," river");}catch(Reobserve){blocked=true;}
                    try{await Key(lab,"key","backspace");}catch(Reobserve){protectedText=true;}
                    Check(blocked&&protectedText&&Of(await site.Take(),"input","keydown").Length==0&&
                          Text(await site.Report(),"multi")==observed[i]&&Released(),
                          "no stale suffix or destructive key on a changed editor");
                    if(i==2){
                        await Key(lab,"type","moon river");
                        Check(Text(await site.Report(),"multi")=="moon river"&&Released(),"explicit complete entry after verified reset");
                    }
                }
            }
        }
    }
    async Task WordEdges(){
        foreach(var pace in new[]{Pace.Robot,Pace.Humanized}){
            var lab=new Desktop(stop,pace,new SessionBehavior(73).Hands){PreserveWordEdges=true};
            var field=Area("single");
            if(pace==Pace.Humanized){
                var before=Cursor.Position;
                var aim=Middle(Area("wide"));
                var frame=await lab.Look(window);
                var button=At(frame,"click",aim);
                var early=await lab.Approach(window,frame,button,stop);
                Check(Cursor.Position==before&&Clicks(await site.Report(),"wide")==0,"prefetch button identity without activating its hover state");
                await lab.Pointer(window,frame,button,prior:early);
                Check(Clicks(await site.Report(),"wide")==1&&Area("wide").Contains(Cursor.Position),"one aimed movement and a single verified click");
            }
            await Act(lab,"click",Middle(field));
            await site.Report();
            await Key(lab,"key","ctrl+a");
            await Key(lab,"type","Go Aspen by noon");
            var initial=await site.Report();
            Check(Text(initial,"single")=="Go Aspen by noon","native sample entered for "+pace);
            foreach(bool includeSpace in new[]{false,true})
            foreach(bool mouse in new[]{false,true}){
                if(mouse){
                    int scale=(int)Math.Round(Number(initial,"dpr")*55);
                    await Act(lab,"doubleClick",new Point(field.Left+scale,field.Top+field.Height/2));
                }else{
                    await Key(lab,"key","home");await Key(lab,"key","ctrl+right");
                    await Key(lab,"key","ctrl+shift+right");
                }
                double length=Number(await site.Report(),"selected");
                Check(length==6,$"{pace} {(mouse?"double click":"keyboard")} selected word and separator ({length})");
                await site.Take();
                string replacement=mouse?"Cedar":"Delta";
                await Key(lab,"type",replacement+(includeSpace?" ":""));
                var changes=Of(await site.Take(),"input");
                Check(changes.Length==replacement.Length&&changes.Select((e,i)=>e.GetProperty("trusted").GetBoolean()&&
                    Text(e,"entry")=="Go "+replacement[..(i+1)]+" by noon").All(v=>v)&&Released(),
                    $"{pace} retained every neighboring character at every native input event (separator in plan={includeSpace})");
            }
        }
    }

    // RUN
    static readonly string[] Stages=["keyboard","keys","pointer","interrupt","scroll","session"];
    static nint WindowOf(Process process){process.Refresh();return process.HasExited?0:process.MainWindowHandle;}
    internal static int Main(string[] args){
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        string[] stages=[..args.Where(a=>Stages.Contains(a))];
        if(args.Contains("find"))stages=["find"];
        if(args.Contains("parity"))stages=["parity"];
        if(args.Contains("forms"))stages=["forms"];
        if(args.Contains("boundaries"))stages=["boundaries"];
        if(args.Contains("refocus"))stages=["refocus"];
        if(args.Contains("tempo"))stages=["tempo"];
        if(args.Contains("cadence"))stages=["cadence"];
        if(args.Contains("rhythm"))stages=["rhythm"];
        if(args.Contains("series"))stages=["series"];
        if(args.Contains("recovery"))stages=["recovery"];
        if(args.Contains("edges"))stages=["edges"];
        if(args.Contains("exam")||args.Contains("feedback"))stages=[..args.Where(s=>s is "exam" or "feedback")];
        if(args.Contains("endurance"))stages=["endurance"];
        if(args.Contains("study"))stages=["study"];
        if(args.Contains("balanced-study"))stages=["balanced-study"];
        if(args.Any(CircuitStage))stages=[args.Single(CircuitStage)];
        if(stages.Length==0)stages=Stages;
        int at=Array.IndexOf(args,"--record");
        try{return Start(stages,args.Contains("--edge")?"Edge":"Chrome",at>=0&&at+1<args.Length?args[at+1]:null).GetAwaiter().GetResult();}
        catch(Exception e){Console.Error.WriteLine(e);return 1;}
    }
    static async Task<int> Start(string[] stages,string browser,string? output){
        var app=AppSpec.ByName(browser);
        if(app is not {Exe:{} exe}||!File.Exists(exe)){Console.Error.WriteLine(browser+" is not installed.");return 2;}
        bool extendedStudy=stages.Any(LongStudy);
        bool guarded=extendedStudy||stages.All(s=>s is "find" or "parity" or "forms" or "rhythm" or "cadence" or "tempo" or "refocus" or "edges" or "boundaries" or "series" or "recovery" or "feedback" or "scroll" or "keyboard" or "keys" or "pointer" or "interrupt" or "session" or "exam");
        using var limit=new CancellationTokenSource(TimeSpan.FromSeconds(extendedStudy?stages.Any(s=>s.EndsWith("continuity-smoke"))?360:2200:stages.Contains("endurance")||stages.Any(CircuitStage)?1150:420));
        using var takeover=guarded?new TakeoverGuard(limit):null;
        if(guarded){
            using var idle=CancellationTokenSource.CreateLinkedTokenSource(limit.Token);
            idle.CancelAfter(5000);
            await new Desktop(idle.Token,Pace.Humanized).Idle(2000);
        }
        using var site=new Site(stages.Contains("feedback"),stages.Any(s=>s.EndsWith("study")),stages.Any(CircuitStage),extendedStudy,stages.Contains("recovery"),stages.Contains("series")||stages.Contains("refocus"),stages.Contains("boundaries"),stages.Any(TypingAudit),stages.Any(ReturnOnly),stages.Contains("forms"),stages.Contains("parity"));
        string profile=Path.Combine(Path.GetTempPath(),"DeskPilot-input-"+Guid.NewGuid().ToString("N"));
        var pointer=Cursor.Position;
        var start=new ProcessStartInfo(exe){UseShellExecute=false};
        if(stages.Contains("parity"))start.ArgumentList.Add("--disable-gpu");
        foreach(var option in new[]{"--user-data-dir="+profile,"--no-first-run","--no-default-browser-check","--disable-search-engine-choice-screen",
            "--disable-background-networking","--disable-component-update","--disable-sync","--disable-extensions","--disable-default-apps",
            "--host-resolver-rules=MAP * ~NOTFOUND , EXCLUDE 127.0.0.1","--window-position=60,20","--window-size=1240,820","--new-window",site.Address})
            start.ArgumentList.Add(option);
        using var process=Process.Start(start)!;
        // Keep Escape active even between dispatches and during model calls.
        using var escape=new System.Threading.Timer(_=>{
            if(GetAsyncKeyState(27)<0)try{limit.Cancel();}catch(ObjectDisposedException){}
        },null,0,20);
        try{
            nint handle=0;
            for(int i=0;i<200&&(handle=WindowOf(process))==0;i++)await Task.Delay(75);
            Check(handle!=0,"the browser window opened");
            await site.Report();
            var context=Desktop.IdentifyContext(handle);
            Check(context?.App?.Name==browser,$"production code recognises the browser ({context?.App?.Name??"none"})");
            // Bring it forward the way production does, after the user has paused.
            var opener=new Desktop(limit.Token,Pace.Humanized);
            for(int i=0;i<20;i++){
                await opener.Idle(400);
                context=Desktop.IdentifyContext(handle)??context;
                try{await opener.Activate(context!);break;}
                catch(Exception e)when(i<19&&e is InteractionChangedException or StaleCapture){await Task.Delay(250);}
            }
            Check(Desktop.InFront(handle),"the browser window is in front");
            using var focusWatch=guarded?new System.Threading.Timer(_=>{
                if(!Desktop.InFront(handle)&&!limit.IsCancellationRequested)try{
                    limit.Cancel();
                    Console.WriteLine("Trial stopped after browser foreground loss.");
                }catch(ObjectDisposedException){}
            },null,0,30):null;
            var trial=new BrowserTrial(site,context!,limit.Token);
            foreach(var stage in stages){
                Console.WriteLine("INPUT STAGE  "+stage);
                var clock=Stopwatch.StartNew();
                try{await(stage switch{"find"=>trial.FindReview(),"parity"=>trial.Parity(),"forms"=>trial.FormTrials(),"rhythm"=>trial.Cadence(true),"cadence"=>trial.Cadence(),"tempo"=>trial.Tempo(),"refocus"=>trial.Refocus(), "boundaries"=>trial.BoundaryTrials(),"series"=>trial.Series(),"recovery"=>trial.RecoveryTrials(),"edges"=>trial.WordEdges(),_ when CircuitStage(stage)=>trial.Circuit(stage,output),"study"=>trial.Study(Pace.Humanized),"balanced-study"=>trial.Study(Pace.Balanced),"endurance"=>trial.Session(true),"exam"=>trial.Exam(),"feedback"=>trial.Feedback(),"keyboard"=>trial.Keyboard(),"keys"=>trial.Keys(),"pointer"=>trial.Pointer(),"interrupt"=>trial.Interrupt(),"session"=>trial.Session(),_=>trial.Scroll()});}
                finally{
                    if(output!=null&&(stage.EndsWith("study")||CircuitStage(stage)))
                        File.WriteAllText(output,JsonSerializer.Serialize(trial.record,new JsonSerializerOptions{WriteIndented=true}));
                }
                Console.WriteLine($"{stage} finished in {clock.Elapsed.TotalSeconds:F0} s");
            }
            if(output!=null){
                File.WriteAllText(output,JsonSerializer.Serialize(trial.record,new JsonSerializerOptions{WriteIndented=true}));
                Console.WriteLine("Recording saved to "+output);
            }
            Console.WriteLine("Local browser input checks passed.");
            return 0;
        }finally{
            Desktop.ResetInputProbe();
            // Only the browser started here, never one that belongs to the user.
            try{if(!process.HasExited){process.CloseMainWindow();if(!process.WaitForExit(5000))process.Kill(true);}}catch(InvalidOperationException){}
            if(!guarded&&!limit.IsCancellationRequested)Cursor.Position=pointer;
            for(int i=0;i<10&&Directory.Exists(profile);i++)try{Directory.Delete(profile,true);}catch(Exception e)when(e is IOException or UnauthorizedAccessException){await Task.Delay(300);}
        }
    }
}
