using System.Diagnostics;
using System.Text.RegularExpressions;

namespace DeskPilot;

// The ETA is advisory. Only actual reading work can request a new observation.
// Reading is counted in words, first from the request, then from the views.
// The clock cannot start an action or hold a completed request open.
internal sealed class TaskForecast
{
    readonly Stopwatch watch=new();
    readonly Func<double> now;
    double planning=6,actionCost=2,deadline,planStart,actionStart,currentCost,unplannedTyping;
    int rounds,panelsLeft;
    internal void ObservedGroup(int remaining){
        // An observed group replaces the rough number of rounds inferred from
        // wording. Reserve one source check and the final result review.
        panelsLeft=Math.Clamp(remaining,0,12);
        rounds=Math.Max((int)Math.Ceiling(Unread/ViewWords)+1,panelsLeft+3);
        deadline=Elapsed+Ahead(rounds);
    }
    internal void PanelsLeft(int remaining){
        // One observation for each pending panel, plus result review.
        panelsLeft=Math.Clamp(remaining,0,12);
        if(panelsLeft>0)rounds=Math.Max(rounds,panelsLeft+2);
    }
    // About 60 words per minute, as Human types.
    const double KeySeconds=.2,TypedWordSeconds=1.1;
    const double WordSeconds=60/197d,ViewWords=260;
    // Reading and deciding for each question the request announces.
    const double QuestionSeconds=33;
    double expected,seen,glide,pondering;
    readonly bool unknownAtStart;
    bool measuredExtent;
    internal int ExpectedWords=>(int)expected;
    double Unread=>Math.Max(0,expected-seen);
    // Decisions overlap the reading of the view they are based on.
    double Ahead(int count)=>count*planning+Math.Max(0,count-1)*actionCost+unplannedTyping+pondering+
        Unread*WordSeconds-Math.Min(count,Math.Ceiling(Unread/ViewWords))*planning;
    internal void Viewed(int words,double seconds,double? projected){
        seen+=words;
        if(projected is >0 and <=60000 and var total&&total>seen){expected=total;measuredExtent=true;}
        expected=Math.Max(expected,seen);
        rounds=Math.Clamp(Math.Max(rounds,(int)Math.Ceiling(Unread/ViewWords)+1),1,60);
        deadline=Elapsed+Math.Max(seconds,planning)+actionCost+Ahead(rounds-1);
    }
    internal ReadingWork? Reading{get;}
    bool terminal;
    internal double InitialSeconds{get;}
    internal int Plans{get;private set;}
    internal int Actions{get;private set;}
    internal double Elapsed=>now();
    internal double Remaining=>Math.Max(0,deadline-Elapsed);
    // A first screen is not a measurement of the whole task. Distinguish
    // work already observed from an estimate of the remaining document.
    internal string Caption=>Remaining<1?"Updating…":
        unknownAtStart&&!measuredExtent?(seen==0?"Estimating…":"~"+Duration(Remaining)+" known"):
        "~"+Duration(Remaining)+" left";
    internal string Summary=>$"Auto estimate / initial {(unknownAtStart?"unknown":"~"+Duration(InitialSeconds))} · active {Duration(Elapsed)} · {Plans} plans · {Actions} actions";
    internal static string Duration(double seconds){
        int s=(int)Math.Ceiling(seconds);
        return s<60?$"{s}s":$"{s/60}m {s%60:00}s";
    }
    internal TaskForecast(string request,Func<double>? time=null,Provider? provider=null){
        now=time??(()=>watch.Elapsed.TotalSeconds);
        var intent=PageReview.Infer(request)??SessionBehavior.Classify(request);
        if(!InputRules.Sensitive(request)&&
           !InputRules.Has(request,@"\b(?:skip|skim|ignore|pule|desconsidere)\b")&&
           intent is AttentionTask.Study or AttentionTask.Compare or AttentionTask.Calculate)
            Reading=new ReadingWork(intent);
        // Initial per-decision allowance for the Terra visual planner, including
        // observation overhead. The first actual response supersedes this prior.
        if(provider?.IsTerra()==true)planning=4;
        // Initial round counts are rough priors. Use task complexity, not a
        // human reading rate, to forecast the program's own runtime.
        rounds=intent switch{
            AttentionTask.Compare=>6,AttentionTask.Locate=>5,AttentionTask.Study=>4,
            AttentionTask.Orient=>2, _=>3
        };
        if(InputRules.Has(request,@"research|verify|fact.check|pesquis\w*|verifi\w*"))rounds=Math.Max(rounds,6);
        if(InputRules.Has(request,@"screenshot|capture|launch|open|abrir|abra|captur\w*"))rounds=Math.Max(rounds,3);
        int compare=TaskCadence.ComparisonSize(request);
        int words=TaskCadence.ReadLength(request);
        int pages=(words+349)/350;
        int units=0;
        foreach(Match match in Regex.Matches(request,@"\b([1-9]\d{0,2})\s+(?:questions?|pages?|files?|documents?|items?|(?:in[- ]page )?tabs?|panels?|perguntas?|páginas?|arquivos?|itens|abas?|painéis)\b",
            RegexOptions.IgnoreCase|RegexOptions.CultureInvariant|RegexOptions.NonBacktracking))
            if(int.TryParse(match.Groups[1].Value,out int n))units+=n;
        int steps=Regex.Count(request,@"\b(?:then|next|afterwards|depois|em seguida)\b|[?]",RegexOptions.IgnoreCase);
        rounds=Math.Min(60,Math.Max(rounds,Math.Max(compare*2,pages+1))+Math.Min(12,steps)+Math.Min(35,units));
        planning+=Math.Min(5,ReviewEstimate.Analyze(request).Words/200d);
        // Explicit typing length is provisional until a real batch arrives.
        var typing=Regex.Match(request,@"\b(?:type|enter|transcribe|digite|transcreva)\s+([1-9]\d{0,3})\s+(words?|characters?|palavras?|caracteres)\b",
            RegexOptions.IgnoreCase|RegexOptions.CultureInvariant|RegexOptions.NonBacktracking);
        if(int.TryParse(typing.Groups[1].Value,out int length)){
            bool wordsUnit=typing.Groups[2].Value.ToLowerInvariant() is "word" or "words" or "palavra" or "palavras";
            unplannedTyping=length*(wordsUnit?TypedWordSeconds:KeySeconds);
        }
        // Wording an answer costs thought as well as typing.
        var writing=Regex.Match(request,@"\b(?:summary|answer|reply|paragraph|note|essay|resumo|resposta|parágrafo|texto)\s+(?:of|with|in|de|com|em)\s+(?:about\s+|around\s+|cerca de\s+)?([1-9]\d{0,3})\s+(?:words|palavras)\b",
            RegexOptions.IgnoreCase|RegexOptions.CultureInvariant|RegexOptions.NonBacktracking);
        if(unplannedTyping==0&&int.TryParse(writing.Groups[1].Value,out int composed))
            unplannedTyping=composed*TypedWordSeconds+Math.Clamp(composed*.45,2.5,30);
        unknownAtStart=words==0&&SessionBehavior.DocumentRead(request)&&!InputRules.NoScreen(request);
        var questions=Regex.Match(request,@"\b([1-9]\d?)\s+(?:\p{L}+\s+)?(?:questions|perguntas|questões)\b",
            RegexOptions.IgnoreCase|RegexOptions.CultureInvariant|RegexOptions.NonBacktracking);
        if(int.TryParse(questions.Groups[1].Value,out int asked))pondering=asked*QuestionSeconds;
        expected=words;
        InitialSeconds=deadline=Ahead(rounds);
        watch.Start();
    }

    internal void Pause()=>watch.Stop();
    internal void Resume()=>watch.Start();
    internal void BeginPlan(){
        planStart=Elapsed;
        // Re-open after a proposed finish if the existing review needs more evidence.
        if(terminal){rounds=1;terminal=false;}
        deadline=planStart+Ahead(rounds);
    }
    double Cost(VisualAction action)=>action.Op switch{
        "type"=>Math.Max(actionCost,(action.Value?.Length??0)*KeySeconds),
        "open" or "switch"=>Math.Max(1.5,actionCost),
        "wait"=>Math.Max(.1,(action.Amount??1000)/1000d),
        _=>actionCost
    };
    // Time for reading and deciding that only became known with the plan.
    internal void Studying(double seconds){
        pondering=Math.Max(0,pondering-seconds);
        deadline=Math.Max(deadline,Elapsed)+seconds;
    }
    internal void ReviewPending(){
        // This extra observation does not consume the still-pending action.
        deadline=Elapsed+planning;
        rounds=Math.Max(1,rounds);
        terminal=false;
    }
    internal void ReadingReview(double? latency=null){
        ObserveLatency(latency);
        deadline=Elapsed+Ahead(rounds);
    }
    void ObserveLatency(double? latency=null){
        double observed=Math.Clamp(latency??Elapsed-planStart,.25,120);
        planning=.55*planning+.45*observed;
        Plans++;
    }
    internal void Plan(VisualAction[] batch,double? latency=null,double glideSeconds=0){
        double at=Elapsed;
        ObserveLatency(latency);
        glide=batch is [{Op:"scroll"},..]?glideSeconds:0;
        terminal=batch.Length>0&&batch[0].Op is "verified" or "done";
        if(terminal){expected=seen;pondering=0;}
        rounds=terminal?0:Math.Max(1,rounds-1);
        if(terminal||batch.Any(a=>a.Op is "type" or "paste"))unplannedTyping=0;
        double pending=0;
        if(!terminal){
            pending=batch.Sum(Cost)+glide;
            // A loading response is not progress through the requested steps.
            if(batch is [{Op:"wait" or "see"}])rounds=Math.Max(2,rounds+1);
            if(panelsLeft>0)rounds=Math.Max(rounds,panelsLeft+1);
            if(batch.Any(a=>a.Op=="type"))rounds=Math.Max(2,rounds);
            // A browser launch or a scroll normally needs another observation.
            if(batch.Any(a=>a.Op is "open" or "scroll" or "visit"))rounds=Math.Max(2,rounds);
        }
        deadline=at+pending+Ahead(rounds);
    }
    internal void BeginAction(VisualAction action){
        actionStart=Elapsed;
        currentCost=Cost(action)+(action.Op=="scroll"?glide:0);
        deadline=Math.Max(deadline,actionStart+currentCost+rounds*planning);
    }
    internal void Completed(string op,double reading=0){
        Actions++;
        double at=Elapsed;
        if(op is not ("type" or "wait" or "see"))actionCost=.7*actionCost+.3*Math.Clamp(at-actionStart-reading,.1,12);
        deadline=Math.Max(deadline+(at-actionStart)-currentCost,at+rounds*planning);
    }
}
