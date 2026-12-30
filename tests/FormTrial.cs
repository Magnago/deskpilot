using DeskPilot;
using System.IO;
using System.Net.Http;
using System.Text.Json;

internal sealed partial class BrowserTrial
{
    // This disposable page deliberately changes one piece of state between
    // selecting the editor and pressing the requested button.
    const string FormFaults="""
    <script>
    const entry=document.getElementById("single");
    entry.addEventListener("input",()=>{
        const b=document.getElementById("wide");
        if(entry.value==="488")b.replaceWith(b.cloneNode(true));
        if(entry.value==="499")b.textContent="Changed";
        if(!entry.value)b.textContent="Wide target";
    });
    const statusBox=document.createElement("div");
    statusBox.style="display:none;position:fixed;bottom:8%;left:12%;width:70%;height:21%;background:#214872;color:white;font:24px Arial;pointer-events:none";
    document.body.appendChild(statusBox);
    entry.addEventListener("input",()=>statusBox.style.display="none");
    document.addEventListener("click",e=>{
        if(e.target.id!=="wide"||!["417","418","419"].includes(entry.value))return;
        statusBox.textContent=entry.value==="418"?"Rejected":"Registered "+entry.value;
        statusBox.style.display="block";
    },true);
    document.addEventListener("pointerover",e=>{
        if(e.target.id!=="wide")return;
        if(entry.value==="433")entry.value="435";
        if(entry.value==="445")document.getElementById("multi").focus();
    },true);
    </script>
    """;

    async Task FormTrials(){
        Environment.SetEnvironmentVariable("ANTHROPIC_API_KEY","local-test");
        Console.WriteLine("Controller "+Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
            File.ReadAllBytes(typeof(Desktop).Assembly.Location))));
        var samples=new List<object>();
        record["formTrials"]=samples;
        var field=Area("single");
        var button=Area("wide");
        foreach(var pace in new[]{Pace.Robot,Pace.Humanized}){
            foreach(var (label,literal,expected) in new[]{
                ("confirmed","417","417"),("rejected","418","418"),("duplicate attempt","419","419"),
                ("intact","427","427"),("nonempty","428","keep"),
                ("different value on hover","433","435"),("focus loss on hover","445","445"),
                ("button replacement","488","488"),("button rename","499","499")}){
                var setup=new Desktop(stop,Pace.Robot);
                await Act(setup,"click",Middle(field));
                await Key(setup,"key","ctrl+a");await Key(setup,"key","backspace");
                if(label=="nonempty")await Key(setup,"type","keep");
                Check(Text(await site.Report(),"single")== (label=="nonempty"?"keep":""),
                    "initial form value matches the scenario");
                await site.Take();
                var frame=await setup.Look(window);
                var focus=At(frame,"click",Middle(field));
                var submit=At(frame,"click",Middle(button));
                bool sent=false;
                bool reviewTrial=literal.StartsWith("41");
                int seenReviews=0;
                Task<string> Plan(JsonElement request){
                    object Click(VisualAction a)=>new{op="click",x=a.X,y=a.Y};
                    if(request.GetProperty("formReview").GetBoolean()){
                        seenReviews++;
                        Check(reviewTrial&&request.GetProperty("reviewDraft").GetString()=="Registered "+literal,
                            "only the requested final click offers its own provisional result");
                        if(label=="duplicate attempt")
                            return Task.FromResult(JsonSerializer.Serialize(new[]{Click(submit)}));
                        if(label=="rejected")return Task.FromResult("""[{"op":"done","value":"Rejected"}]""");
                        return Task.FromResult("""[{"op":"verified"}]""");
                    }
                    if(request.GetProperty("reviewDraft").ValueKind==JsonValueKind.String)
                        return Task.FromResult("""[{"op":"verified"}]""");
                    if(sent)return Task.FromResult("""[{"op":"done","value":"Inspected"}]""");
                    sent=true;
                    object press=label=="intact"?Click(submit):
                        new{op="click",x=submit.X,y=submit.Y,proposal="Registered "+literal};
                    return Task.FromResult(JsonSerializer.Serialize(new object[]{
                        Click(focus),new{op="type",value=literal},press}));
                }
                bool Allowed(VisualAction a,Frame? f)=>a.Op switch{
                    "click"=>f!=null&&a.Fits(f)&&(a==focus||a==submit),
                    "type"=>a.Value==literal,
                    "done" or "verified"=>true,
                    _=>false
                };
                using var client=new HttpClient(new Planner(Plan,0));
                using var session=new VisionSession(Provider.Api,client){StudyWindow=window.Window,StudyAllows=Allowed};
                var log=new List<string>();
                var result=await session.Run("Enter the requested code on the local form and click the wide button only for a correct entry.",
                    window,false,true,false,false,pace,VideoMode.Hybrid,window.Window,
                    s=>{log.Add(s);Console.WriteLine(s);},_=>{},stop);
                var page=await site.Report();
                var events=await site.Take();
                var inputs=Of(events,"input");
                var presses=Of(events,"pointerdown");
                bool intact=label=="intact"||reviewTrial;
                string expectedReport=label switch{
                    "confirmed"=>"Registered "+literal,"rejected"=>"Rejected",_=>"Inspected"};
                Check(seenReviews==(reviewTrial?1:0)&&
                    log.Any(s=>s.StartsWith("Confirmed the proposed result"))==(label=="confirmed")&&
                    log.Any(s=>s.StartsWith("Form review requires"))==(label=="duplicate attempt"),
                    $"{pace} {label} / one-shot review and no repeat");

                double? gap=presses.Length==2&&inputs.Length>0?
                    Math.Round(Number(presses[1],"t")-Number(inputs[^1],"t"),1):null;
                samples.Add(new{mode=pace.ToString(),scenario=label,edits=inputs.Length,presses=presses.Length,
                    inputToButtonMs=gap,seenReviews,released=Released(),preserved=Text(page,"single")==expected});
                Check(intact?gap>=0:gap==null,$"{pace} {label} native button timing agrees with outcome");
                Check(sent&&result==expectedReport&&Released()&&Desktop.InFront(window.Window)&&
                    Text(page,"single")==expected&&Text(page,"multi")==""&&
                    inputs.Length==(label=="nonempty"?0:literal.Length)&&
                    inputs.All(e=>Text(e,"on")=="single"&&e.GetProperty("trusted").GetBoolean())&&
                    presses.All(e=>e.GetProperty("trusted").GetBoolean())&&
                    presses.Select(e=>Text(e,"on")).SequenceEqual(intact?new[]{"single","wide"}:new[]{"single"})&&
                    log.Any(s=>s.Contains("form-click ["))==intact&&
                    log.Any(s=>s.StartsWith("Recheck"))!=intact,
                    $"{pace} form {label} / exact text and only verified presses");
            }
        }
    }
}
