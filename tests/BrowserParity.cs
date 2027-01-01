using System.Net.Http;
using System.Text.Json;
using DeskPilot;

// --browser-check parity. Local, scripted decisions with real Windows input.
internal sealed partial class BrowserTrial
{
    const string ParityPage="""
    <!doctype html><meta charset="utf-8"><title>DeskPilot mode trial</title>
    <style>
      body {font:20px Segoe UI}
      button,input,div {position:absolute; font:inherit; padding:12px}
      #raise {top:35px; left:35px}
      #target {top:35px;left:365px;background:#153e67;color:white;width:290px;height:66px}
      #target.lower {top:131px}
      #single {top:230px;left:40px;width:320px}
      #card,#box {top:340px; width:180px;height:85px}
      #card {left:40px;background:#cfeadc}
      #box {left:460px;border:2px dashed #25476f}
      #pane {top:230px;left:735px;width:220px;height:200px;overflow:auto}
    </style>
    <button id="raise" onclick="resetPage()">Shift</button>
    <button id="target">Confirm sample 8247</button>
    <input id="single" placeholder="Search for a sample" autocomplete="off" spellcheck="false">
    <div role="button" tabindex="0" aria-label="Sample" id="card" draggable="true" ondragstart="event.dataTransfer.setData('text/plain','sample')">Sample</div>
    <div role="button" tabindex="0" aria-label="Folder" id="box" ondragover="event.preventDefault()" ondrop="event.preventDefault();clicks.drops=(clicks.drops||0)+1">Folder</div>
    <div role="region" aria-label="Records" tabindex="0" id="pane"></div>
    <script>
      const pane=document.getElementById('pane');
      pane.innerHTML=Array.from({length:80},(_,i)=>'<p>Record '+i+'</p>').join('');
      function resetPage(){
        document.getElementById('target').classList.toggle('lower');
        pane.scrollTop=0;
        const field=document.getElementById('single');
        field.value='';
        field.addEventListener('input',()=>{
          const next=field.cloneNode();
          field.replaceWith(next);
          next.focus();
          next.setSelectionRange(next.value.length,next.value.length);
          clicks.replaced=(clicks.replaced||0)+1;
        },{once:true});
      }
    </script>
    """;

    async Task Parity(){
        Environment.SetEnvironmentVariable("ANTHROPIC_API_KEY","local-test");
        foreach(var pace in new[]{Pace.Robot,Pace.Humanized}){
            var desktop=new Desktop(stop,pace,new SessionBehavior(123).Hands);
            window=Desktop.Refresh(window);
            await desktop.Look(window);
            areas.Clear();
            Area("target");
            var before=await desktop.Look(window);
            var old=At(before,"click",Middle(Area("target")));
            var initial=await site.Report();
            await Act(desktop,"click",Middle(Area("raise")));
            Check(Clicks(await site.Report(),"raise")==Clicks(initial,"raise")+1,"the fixture shifted the button");
            await Task.Delay(200,stop);
            var shifted=await desktop.Look(window);
            Check(!Desktop.Stable(before,shifted,old),"the shifted button is visible in the capture");
            await desktop.Pointer(window,before,old);
            Check(Clicks(await site.Report(),"target")==Clicks(initial,"target")+1,pace+" follows one vertical shift exactly once");
            await site.Take();
            int turn=0;
            const string sample="green leaf";
            string Plan(JsonElement payload){
                if(Text(payload,"webGuidance")!=PageLinks.Guidance)throw new Exception("Missing browser guidance");
                if(Text(payload,"reviewDraft")!="")return """{"op":"verified"}""";
                var field=At(before,"click",Middle(Area("single")));
                var from=At(before,"drag",Middle(Area("card")));
                var to=At(before,"move",Middle(Area("box")));
                var wheel=At(before,"scroll",Middle(Area("pane")));
                return ++turn switch{
                    1=>"Next. "+JsonSerializer.Serialize(new object[]{new{op="click",x=field.X,y=field.Y},
                        new{op="key",value="ctrl+a"},new{op="type",value=sample}}),
                    2=>JsonSerializer.Serialize(new{op="drag",x=from.X,y=from.Y,x2=to.X,y2=to.Y}),
                    3=>JsonSerializer.Serialize(new{op="scroll",x=wheel.X,y=wheel.Y,amount=-2}),
                    4=>"""{"op":"done","value":"Checked {page}"}""",
                    _=>throw new Exception("Unexpected extra decision")
                };
            }
            using var planner=new Planner(p=>Task.FromResult(Plan(p)));
            using var client=new HttpClient(planner);
            using var session=new VisionSession(Provider.Api,client){StudyWindow=window.Window};
            string answer=await session.Run("Fill in the search box, move the card to the folder, scroll the records down two ticks and give the page link.",
                window,false,true,false,false,pace,VideoMode.Hybrid,window.Window,Console.WriteLine,_=>{},stop);
            var page=await site.Report();
            var events=await site.Take();
            Check(answer=="Checked "+site.Address,pace+" resolves the exact address after review");
            Check(Clicks(page,"replaced")==Clicks(initial,"replaced")+1&&Text(page,"single")==sample&&
                Of(events,"input").Length==sample.Length,pace+" enters each character once across a replacement field");
            Check(Clicks(page,"drops")==Clicks(initial,"drops")+1&&Released(),pace+" delivers one native drop and releases input");
            Check(Number(page,"pane")>0&&Number(page,"page")==0,pace+" scrolls the requested pane");
            if(pace==Pace.Humanized){
                var keys=Of(events,"input");
                Check(Number(keys[^1],"t")-Number(keys[0],"t")>350&&Of(events,"move").Length>8,
                    "Human retains timed typing and continuous pointer travel");
            }
        }
    }
}
