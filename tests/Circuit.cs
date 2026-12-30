using DeskPilot;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;

// Local long-session probe. Private browser, lab-only action allowlist, Escape
// watcher and outer time limit live in BrowserTrial. No synthetic decisions.
internal sealed partial class BrowserTrial
{
    // A separate fixture digest keeps these diagnostic runs out of the matched study.
    static bool ReturnOnly(string name)=>name is "return-continuity-smoke" or "robot-return-continuity-smoke";
    static bool TypingAudit(string name)=>ReturnOnly(name)||name is "typing-continuity-smoke" or "robot-typing-continuity-smoke";
    static string WithTypingAudit(string page){
        const string summary="intervalMs:median(s.intervals),";
        const string resume="stats.resume=round(t-enabledAt);";
        if(page.Split(summary).Length!=2||page.Split(resume).Length!=2)
            throw new InvalidOperationException("Unexpected continuity measurement hooks.");
        // Keep only aggregate timing. The first key after unlock identifies
        // the interrupted interval even if some other pause is longer.
        return page.Replace(resume,"{stats.resume=round(t-enabledAt);stats.crossing=stats.intervals.length;}")
            .Replace(summary,summary+"""
                typing:(()=>{
                    const xs=s.intervals, i=s.crossing, bridge=xs[i]??null;
                    const active=xs.filter((_,j)=>j!==i);
                    const tenth=x=>Math.round(x*10)/10;
                    const sum=a=>tenth(a.reduce((total,x)=>total+x,0));
                    return {spanMs:sum(xs),bridgeMs:bridge===null?null:tenth(bridge),
                        activeMs:sum(active),shortPairs:active.filter(x=>x<=100).length,
                        shortestMs:active.length?tenth(Math.min(...active)):null,
                        longestMs:active.length?tenth(Math.max(...active)):null};
                })(),
                """);
    }
    static bool LongStudy(string name)=>TypingAudit(name)||name is "robot-continuity" or "robot-continuity-smoke" or "continuity" or "balanced-continuity" or "continuity-smoke";
    static bool CircuitStage(string name)=>LongStudy(name)||name is "circuit" or "balanced-circuit" or "lap" or "balanced-lap";
    async Task Circuit(string stage,string? output){
        bool continuity=LongStudy(stage);
        bool extended=stage.EndsWith("circuit")||stage.EndsWith("continuity");
        int minutes=continuity?30:15;
        int maxCases=continuity?210:84;
        Pace pace=stage.StartsWith("robot-")?Pace.Robot:stage.StartsWith("balanced")?Pace.Balanced:Pace.Humanized;
        var opener=new Desktop(stop,pace);
        var first=await opener.Look(window);
        var begin=Middle(Area("begin"));
        await opener.Pointer(window,first,At(first,"click",begin));
        string[] jobs=["Select a route","Compare stock weights","Calculate a cost","Find a log tag",
                       "Copy a dispatch note","Edit only the requested part","Resume interrupted typing"];
        string[] keys=["ctrl+a","backspace","delete","home","end","left","right","ctrl+left","ctrl+right",
                       "shift+home","shift+end","shift+left","shift+right","ctrl+shift+left","ctrl+shift+right",
                       "up","down","pageup","pagedown"];
        bool InPage(Frame f,int? x,int? y)=>x!=null&&y!=null&&x>0&&x<f.ImageSize.Width&&
            y>f.ImageSize.Height*.16&&y<f.ImageSize.Height-2;
        bool Allowed(VisualAction a,Frame? f)=>a.Op switch{
            "done" or "verified" or "see" or "wait" or "zoom"=>true,
            "key"=>keys.Contains(a.Value,StringComparer.OrdinalIgnoreCase),
            "type"=>a.Value is {Length:<=64} value&&value.All(c=>char.IsAsciiLetterOrDigit(c)||c==' '),
            "move" or "click" or "scroll" or "doubleClick" or "drag"=>f!=null&&a.Fits(f)&&
                InPage(f,a.X,a.Y)&&(a.Op!="drag"||InPage(f,a.X2,a.Y2)),
            _=>false
        };
        string? denied=null;
        bool Permit(VisualAction a,Frame? f){
            if(Allowed(a,f))return true;
            // The parser limits key names to the controller's catalog. Do
            // not log typed values, coordinates, browser content or images.
            denied=a.Op=="key"?"key "+a.Value!.ToLowerInvariant():a.Op;
            Console.WriteLine("Study refused "+denied);
            return false;
        }
        using var session=new VisionSession(Provider.Terra){StudyWindow=window.Window,StudyAllows=Permit};
        List<object> outcomes=[];
        var elapsed=Stopwatch.StartNew();
        int completed=0,passed=0;
        record["pace"]=pace.ToString();record["outcomes"]=outcomes;
        if(continuity){
            record["controller"]=typeof(Desktop).Assembly.GetName().Version!.ToString();
            record["controllerBuild"]=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
                File.ReadAllBytes(typeof(Desktop).Assembly.Location)));
            record["fixture"]=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(site.Page)));
            record["plannedMinutes"]=extended?minutes:0;
            record["planner"]="Terra Medium";
        }
        void Save(JsonElement page){
            record["elapsedSeconds"]=elapsed.Elapsed.TotalSeconds;
            record["study"]=page.GetProperty("summary").Clone();
            record["usage"]=session.Total.Summary();
            if(output!=null)File.WriteAllText(output,JsonSerializer.Serialize(record,new JsonSerializerOptions{WriteIndented=true}));
        }
        // A single diagnostic starts cold at the interruption. It must never
        // be counted as a seven-case preflight or a sustained session.
        int offset=ReturnOnly(stage)?6:0;
        if(offset!=0)record["diagnostic"]="interruption-only";
        for(int index=1+offset;index<=maxCases&&(index<=7||extended&&elapsed.Elapsed.TotalMinutes<minutes);index++){
            stop.ThrowIfCancellationRequested();
            var page=await site.Report();
            Check(Number(page,"index")==index&&Desktop.InFront(window.Window),$"case {index} ready on local page");
            if(index>1&&(index-1)%7==0){
                // Bound model context growth per work order. The conversation,
                // current window, history and Humanized state stay intact.
                session.Interrupt();
                Console.WriteLine("New planner context, same controller session");
            }
            string goal=$"Complete only Case {index} on this local inventory exercise. {jobs[(index-1)%7]}. Use the visible case brief and sample records. Use the page buttons and Entry field only. No external navigation. File once if required. Stop as soon as Case {index+1} appears. Leave that case untouched. If entry pauses, wait until it is enabled and check the existing text before resuming.";
            if(InputRules.Scope(goal,true).ObserveOnly)throw new InvalidOperationException("Unexpected observe-only prompt.");
            var timer=Stopwatch.StartNew();
            var before=session.ModelTime;
            var usage=session.Total;
            string reply;
            denied=null;
            string? editRetry=null;
            try{
                reply=await session.Run(goal,Desktop.Refresh(window),false,true,false,false,pace,VideoMode.Hybrid,
                    window.Window,Console.WriteLine,_=>{},stop);
                if(continuity&&reply=="Action outside study scope."&&denied is "key space" or "key ctrl+z" or "type"){
                    var still=await site.Report();
                    if(Number(still,"index")==index&&Released()&&Desktop.InFront(window.Window)){
                        stop.ThrowIfCancellationRequested();
                        editRetry=denied;
                        Console.WriteLine($"Case {index} / one fresh edit review after refused {editRetry}. Same limits.");
                        const string correction=" The last edit was refused. Check the current entry and spacing before proceeding. Do not replay a refused command. Use an allowed selection and type letters or digits with any necessary spaces together. Only these editing keys are allowed: ";
                        reply=await session.Run(goal+correction+string.Join(", ",keys)+".",Desktop.Refresh(window),false,true,false,false,
                            pace,VideoMode.Hybrid,window.Window,Console.WriteLine,_=>{},stop);
                    }
                }
            }catch(Exception e)when(continuity){
                outcomes.Add(new{index,editRetry,denied,advanced=false,success=false,released=Released(),seconds=timer.Elapsed.TotalSeconds,
                    error=e.GetType().Name,inference=(session.ModelTime-before).TotalSeconds,calls=(session.Total-usage).Calls});
                Save(page);
                throw;
            }
            var after=await site.Report();
            bool released=Released(),advanced=Number(after,"index")==index+1;
            var rows=after.GetProperty("summary").GetProperty("rows");
            int rowCount=index-offset;
            bool success=advanced&&rows.GetArrayLength()==rowCount&&rows[rowCount-1].GetProperty("success").GetBoolean();
            outcomes.Add(new{index,editRetry,denied,advanced,success,released,seconds=timer.Elapsed.TotalSeconds,
                inference=(session.ModelTime-before).TotalSeconds,calls=(session.Total-usage).Calls,
                load=session.Behavior.Load,layouts=session.Behavior.Stored});
            Save(after);
            Console.WriteLine($"CASE {index} {(success?"PASS":"FAIL")} {elapsed.Elapsed.TotalSeconds:F1}s / {reply}");
            Check(advanced&&released&&rows.GetArrayLength()==rowCount,$"case {index} advanced once, no stuck input");
            Check(rows[rowCount-1].GetProperty("trusted").GetBoolean(),$"case {index} received Windows events");
            completed++;if(success)passed++;
        }
        Console.WriteLine($"RESULT {passed}/{completed} correct at {elapsed.Elapsed.TotalSeconds:F2}s, {pace}, {session.Total.Summary()}");
        if(extended)Check(elapsed.Elapsed.TotalMinutes>=minutes,$"at least {minutes} minutes of active work");
        Check(passed==completed,"all cases have exact outcomes");
    }
}
