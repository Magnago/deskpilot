using System.Diagnostics;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace DeskPilot;

// One Human request. Time limits, user waits and verification stay outside
// this class. The target cannot start an action or keep a completed task open.
internal sealed class TaskCadence
{
    readonly Func<long> clock;
    readonly long started;
    readonly int target;
    readonly ulong salt=BitConverter.ToUInt64(System.Security.Cryptography.RandomNumberGenerator.GetBytes(8));
    readonly Dictionary<ulong,int> seen=[];
    readonly bool comparing;
    readonly int options;
    // Only an explicit input length for a full read, never a requested
    // summary length. Keep the count alone. It cannot mark any text seen.
    internal int SourceWords{get;}
    internal int CalibratedViews{get;private set;}
    readonly bool fullRead;
    ReadingExtent? extent;
    internal bool CanSample(int direction)=>fullRead&&Fallbacks==0&&
        (ReadViews==0?direction==0:direction==-1&&extent!=null);
    internal bool SameReadingWindow(WindowContext owner,Rectangle bounds)=>
        extent is {} prior&&prior.At.Owner==owner&&prior.At.Window==bounds;
    internal bool Advanced(ReadingExtent.Position? current)=>extent!=null&&
        CanSample(-1)&&ReadingExtent.Continuous(extent,current);
    static readonly Regex SourceLength=new(
        @"^\s*(?:please\s+)?read\s+(?:(?:the|this|a)\s+)?(?:(?:entire|full)\s+)?(?<en>[1-9][0-9]{1,4}|[1-9][0-9]?,[0-9]{3})[- ]word\s+(?:article|report|passage|document|paper|text|chapter|essay)\b"+
        @"|^\s*(?:por favor[ ,]+)?leia\s+(?:(?:o|a|este|esta|esse|essa|todo o|toda a)\s+)?(?:artigo|relatório|relatorio|trecho|documento|texto|capítulo|capitulo|ensaio)\s+de\s+(?<pt>[1-9][0-9]{1,4}|[1-9][0-9]?\.[0-9]{3})\s+palavras\b",
        RegexOptions.IgnoreCase|RegexOptions.CultureInvariant|RegexOptions.NonBacktracking);
    internal static int ReadLength(string goal){
        if(goal.Length>4096)return 0;
        var match=SourceLength.Match(goal);
        if(!match.Success||InputRules.Has(goal,@"\b(?:only|skip|skim|excerpt|except|apenas|somente|exceto|pule|ignore)\b"))return 0;
        var digits=match.Groups["en"].Value+match.Groups["pt"].Value;
        return int.TryParse(digits.Replace(",","").Replace(".",""),out int count)&&count is >=40 and <=18000?count:0;
    }
    // A pacing hint and a veto for incomplete partial comparisons. This
    // count never establishes that an item was seen or authorizes a scroll.
    internal static int ComparisonSize(string goal){
        const string verb=@"\b(?:compare|contrast|comparar|confronte|read|leia)\s+";
        const string article=@"(?:(?:all|the|these|todos|todas|as|os|estas|estes)\s+){0,2}";
        const string count=@"(three|four|five|six|tr[eê]s|quatro|cinco|seis|[3-6])\s+";
        const string items=@"(?:\p{L}+\s+)?(?:options|offers|plans|proposals|quotes|reports|documents|articles|choices|suppliers|providers|rentals|venues|estimates|descriptions|products|packages|bids|listings|passages|entries|items|opções|ofertas|planos|propostas|orçamentos|relatórios|documentos|artigos|fornecedores|descrições|produtos|pacotes|itens|alternativas)\b";
        var match=Regex.Match(goal,verb+article+count+items,RegexOptions.IgnoreCase|RegexOptions.CultureInvariant|RegexOptions.NonBacktracking);
        return match.Groups[1].Value.ToLowerInvariant() switch{
            "three" or "três" or "tres" or "3"=>3,
            "four" or "quatro" or "4"=>4,
            "five" or "cinco" or "5"=>5,
            "six" or "seis" or "6"=>6,
            _=>0
        };
    }
    // Natural pace has no target. Each view takes as long as its new text
    // needs, so the length of the work decides how long the task lasts.
    internal bool Natural{get;}
    readonly Random random=new();
    internal double Owed{get;private set;}
    internal double ReadingMs{get;private set;}
    internal int LastWords{get;private set;}
    internal void Pay(double ms){Owed=Math.Max(0,Owed-ms);ReadingMs+=ms;}
    double Vary(double spread)=>Math.Exp(spread*(random.NextDouble()+random.NextDouble()+random.NextDouble()-1.5)*2);
    internal static TaskCadence AtNaturalPace(Func<long> clock,AttentionTask intent,string goal)=>new(1,clock,intent,goal,true);
    internal ReadingGlide? Glide(int amount)=>Natural&&amount<=-2&&Owed>=1500?new(this,amount,random):null;
    // What the finished decision needs from the reader. Timing only.
    internal readonly record struct Outlook(double GlideShare,int ThinkMs);
    internal Outlook Foresee(string reply,string goal,AttentionTask intent,double modelMs,double viewTicks){
        if(reply.Length>14000)return default;
        VisualAction[] batch;
        try{batch=VisualAction.Parse(reply,true,true,true,false,true);}
        catch(System.Text.Json.JsonException){return default;}
        // Whatever follows a scroll is planned again on the next view.
        if(batch is [{Op:"scroll",Amount:<=-2 and var amount,ReadAhead:false},..])
            return new(viewTicks>0?Math.Clamp(-amount/viewTicks*.9,.35,.75):.5,0);
        // Wording an answer takes thought. Copying supplied text does not.
        if(intent is AttentionTask.Transcribe or AttentionTask.Edit)return default;
        int words=batch.Where(a=>a.Op=="type"&&!goal.Contains(a.Value!,StringComparison.Ordinal))
            .Sum(a=>a.Value!.Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries).Length);
        return words<12?default:new(0,(int)Math.Max(0,Math.Clamp(words*450*Vary(.15),2500,30000)-Math.Max(0,modelMs)));
    }
    internal static string ReadingNote(Estimate view,double seconds){
        double current=view.Milliseconds/1000d;
        double carry=Math.Max(0,seconds-current);
        return $"Reading / about {view.Words} new words / {current:F1} s this view"+
            (carry>=.05?$" + {carry:F1} s carried over":"")+(view.Extent==null?"":" / position known");
    }
    internal async Task ReadNaturally(Frame frame,int glance,double patience,bool careful,CancellationToken stop,
        Task<Outlook> decision,ReadingExtent.Position? position=null,Action<Estimate,double>? measured=null,int panelWords=0){
        long start=Stopwatch.GetTimestamp();
        LastWords=0;
        var phrases=await Measure(frame,stop);
        stop.ThrowIfCancellationRequested();
        var estimate=Plan(phrases,glance,patience,careful,position:position,panelWords:panelWords);
        double total=estimate.Milliseconds+Owed;
        measured?.Invoke(estimate,total/1000);
        double Elapsed()=>Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        async Task Until(double ms){
            double left=ms-Elapsed();
            if(left>0)await Task.Delay((int)left,stop);
        }
        var limit=Until(total);
        await Task.WhenAny(limit,decision);
        // A failed decision cancels this read, leaving the passage unread.
        var next=await decision.WaitAsync(stop);
        double glide=0;
        if(next.GlideShare>0&&estimate.Words>=40)
            glide=Math.Max(0,total-Math.Max(total*(1-next.GlideShare),Elapsed()));
        if(glide>0)await Until(total-glide);else await limit;
        if(next.ThinkMs>0)await Task.Delay(next.ThinkMs,stop);
        stop.ThrowIfCancellationRequested();
        Commit(estimate);
        LastWords=estimate.Words;
        Owed=glide;
        ReadingMs+=total-glide;
    }
    internal TaskCadence(int seconds,Func<long> clock,AttentionTask intent=AttentionTask.Study,string goal="",bool natural=false){
        Natural=natural;
        SourceWords=intent==AttentionTask.Study||natural?ReadLength(goal):0;
        fullRead=natural?intent!=AttentionTask.Compare:intent==AttentionTask.Study&&ReadingExtent.Requested(goal,SourceWords);
        options=intent==AttentionTask.Compare?ComparisonSize(goal):0;
        comparing=intent==AttentionTask.Compare;
        if(seconds is <1 or >3600)throw new ArgumentOutOfRangeException(nameof(seconds));
        this.clock=clock;started=clock();target=seconds*1000;
    }
    int Remaining=>Natural?int.MaxValue/2:(int)Math.Max(0,target-Math.Max(0,clock()-started));
    // Keep accustomed motor timing for most of the task. Late in a task,
    // speed up only routine movements, by at most seven percent.
    internal double RoutineScale=>Natural?1:1-.07*Math.Clamp(1-Remaining/(target*.2),0,1);
    internal int NewWords{get;private set;}
    internal int Fallbacks{get;private set;}
    internal int ReadViews{get;private set;}
    [StructLayout(LayoutKind.Sequential)]
    internal readonly record struct Phrase(ulong Id,int Words,int Overlap=0);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32)]
    [DllImport("DeskCapture.dll",ExactSpelling=true)]
    static extern int CountProsePhrases(nint pixels,int width,int height,ulong salt,[Out]Phrase[] phrases,int capacity);
    static readonly SemaphoreSlim single=new(1);
    static Phrase[]? Recognize(Frame frame,ulong salt){
        using var stream=new MemoryStream(frame.Jpeg);
        using var image=new Bitmap(stream);
        if(image.Width>4096||image.Height>4096)return null;
        var data=image.LockBits(new(Point.Empty,image.Size),ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
        try{
            if(data.Stride!=image.Width*4)return null;
            var phrases=new Phrase[4096];
            int n=CountProsePhrases(data.Scan0,image.Width,image.Height,salt,phrases,phrases.Length);
            return n>=0&&n<=phrases.Length?phrases[..n]:null;
        }finally{image.UnlockBits(data);}
    }
    internal Task<Phrase[]?> Measure(Frame frame,CancellationToken stop)=>Measure(frame,salt,stop);
    internal static async Task<Phrase[]?> Measure(Frame frame,ulong salt,CancellationToken stop){
        stop.ThrowIfCancellationRequested();
        if(!single.Wait(0))return null;
        var pending=Task.Run(()=>{
            try{return Recognize(frame,salt);}
            catch(Exception){return null;}
            finally{single.Release();}
        });
        try{return await pending.WaitAsync(TimeSpan.FromMilliseconds(1500),stop);}
        catch(TimeoutException){return null;}
    }
    // Each match covers a span of words. Adjacent phrases share four words,
    // so charge for the union of new words instead of summing phrase sizes.
    internal sealed record Estimate(int Milliseconds,int Words,Dictionary<ulong,int>? Counts,int Nominal=0){
        internal ReadingExtent? Extent{get;init;}
        internal bool Calibrated{get;init;}
    }
    // Both manual and automatic review count the union of unseen phrase spans.
    internal static (int Words,Dictionary<ulong,int>? Counts) Unseen(Phrase[] phrases,Dictionary<ulong,int> seen){
        var counts=new Dictionary<ulong,int>();
        int end=0,covered=0,lastMatch=0;
        foreach(var phrase in phrases){
            if(phrase.Words is <5 or >80)continue;
            if(phrase.Overlap<0||phrase.Overlap>Math.Min(end,phrase.Words-1))return (0,null);
            int start=end-phrase.Overlap;
            end=start+phrase.Words;
            int n=counts[phrase.Id]=counts.GetValueOrDefault(phrase.Id)+1;
            if(n>seen.GetValueOrDefault(phrase.Id))continue;
            covered+=end-Math.Max(lastMatch,start);
            lastMatch=end;
        }
        int words=end-covered;
        if(words<15)return (0,null);
        return (words,counts);
    }
    internal static void Remember(Dictionary<ulong,int> seen,Dictionary<ulong,int> counts){
        if(seen.Count+counts.Count>32768)seen.Clear();
        foreach(var pair in counts)seen[pair.Key]=Math.Max(pair.Value,seen.GetValueOrDefault(pair.Key));
    }
    internal Estimate Plan(Phrase[]? phrases,int glance,double patience,bool careful,int? atStart=null,ReadingExtent.Position? position=null,int panelWords=0){
        if(phrases==null){Fallbacks++;phrases=[];}
        var (words,counts)=Unseen(phrases,seen);
        // Short changes can carry the entire fact. Use the larger observation
        // because OCR and the visible panel overlap. Never sum the two.
        if(panelWords>0){
            words=Math.Max(words,Math.Min(panelWords,600));
            counts??=[];
        }
        if(counts==null)return new(glance,0,null);
        // Repeated wording in a newly shown part still has to be read. When
        // the pane confirms forward travel, count that share of the view.
        if(Natural&&position is {Direction:-1} moved&&extent!=null&&ReadingExtent.Continuous(extent,moved)){
            int visible=0;
            foreach(var phrase in phrases)if(phrase.Words is >=5 and <=80)visible+=phrase.Words-phrase.Overlap;
            words=Math.Max(words,(int)Math.Round(visible*Math.Min(1,ReadingExtent.Screens(extent.At,moved))));
        }
        // 238 wpm is an English nonfiction reference. Use only plausible
        // rates, even when the target is implausible for the visible text.
        // Text that has to be summarized or answered from is read more slowly.
        double rate=Natural?(careful?175:ScreenReading.StudyRate+(0.5-patience)*26):careful?195:238+(0.5-patience)*26;
        // A comparison requires pairing each item with its values. Keep the
        // same effort factor as visual scans, applied only to new material.
        if(comparing)rate=Math.Max(Natural?155:175,rate/SessionBehavior.ComparisonFactor);
        // Attention drifts between passages. Keep the average rate.
        if(Natural)rate=Math.Clamp(rate*Vary(.06),145,250);
        double nominal=words*60000d/rate;
        double available=Math.Max(0,(atStart??Remaining)-1300);
        // Spread a feasible target over the unread share, recalculating
        // after each view from real elapsed time. Page changes, clicks,
        // planning stalls and revisits spend time without earning words.
        // Reserve one final check. Do not stretch a short text to fill a
        // long slot, accelerate uncertain reads, or trust a stale count.
        var measured=position is {} pos&&CanSample(pos.Direction)?
            ReadingExtent.Advance(extent,pos,NewWords,words):null;
        int? corrected=careful?null:measured?.Adjusted(extent,SourceWords);
        int left=(corrected??SourceWords)-NewWords;
        if(!Natural&&left>=15&&Fallbacks==0&&words<=left*1.10){
            double share=Math.Max(0,(atStart??Remaining)-2000)*Math.Min(1d,(double)words/left);
            double fastest=careful?nominal:words*60000d/300;
            nominal=Math.Clamp(share,fastest,words*60000d/195);
        }
        // Extra time is headroom. A tighter target must never slow a read.
        double duration=Math.Min(nominal,Math.Max(available,words*60000d/(careful?220:300)));
        return new(Math.Max(glance,(int)Math.Min(Natural?240000:90000,Math.Round(duration))),words,counts,(int)Math.Round(nominal)){Extent=measured,Calibrated=corrected.HasValue};
    }
    void Commit(Estimate estimate){
        extent=estimate.Extent;
        if(estimate.Calibrated)CalibratedViews++;
        if(estimate.Counts==null)return;
        Remember(seen,estimate.Counts);
        ReadViews++;NewWords+=estimate.Words;
    }
    internal void Forget(){seen.Clear();extent=null;Owed=0;}
    internal int Duration(Phrase[]? phrases,int glance,double patience,bool careful,ReadingExtent.Position? position=null){
        var estimate=Plan(phrases,glance,patience,careful,position:position);
        Commit(estimate);
        return estimate.Milliseconds;
    }
    // One signal per view. A finished decision may change reading time only.
    // Keep neither the decision text nor its coordinates. The executor still
    // has to parse and validate the command against a fresh view.
    internal sealed class NextView(int previousDirection,bool initialComparison,bool firstDecision=false){
        internal readonly record struct Cue(int Reserve,bool Continuing,bool Click);
        readonly TaskCompletionSource<Cue> signal=new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal Task<Cue> Decision=>signal.Task;
        internal void Report(string reply,Frame frame,bool allowPair,double modelMs,Point? pointer=null){
            int reserve=0;
            bool continuing=false,click=false;
            if(double.IsFinite(modelMs)&&modelMs>=0&&reply.Length<=14000&&
               (reply.Contains("scroll",StringComparison.Ordinal)||pointer.HasValue&&reply.Contains("click",StringComparison.Ordinal)||
                initialComparison&&reply.Contains("see",StringComparison.Ordinal))){
                try{
                    var batch=VisualAction.Parse(reply,false,false,false,false,allowPair);
                    int decision=(int)Math.Clamp(modelMs,950,2200);
                    if(pointer is {} start&&batch is [{Op:"click",ReadAhead:false,X:{} x,Y:{} y} press]&&press.Fits(frame)){
                        // A single click can be followed by a result and a separate
                        // review. Use the journey estimate without drawing a path
                        // or consuming motor randomness. The current plan overlaps
                        // reading, so only reserve time for the next two decisions.
                        var end=Desktop.Locate(frame,x,y);
                        double distance=double.Hypot((double)end.X-start.X,(double)end.Y-start.Y);
                        int travel=distance<1?0:(int)Math.Min(1100,HumanInput.Travel(distance));
                        // The first call can include session startup. Do not
                        // project all of that cost onto both warm reviews.
                        // A very slow first call still gets the full reserve.
                        double reviewMs=firstDecision&&modelMs>2000?2000+(modelMs-2000)*.5:modelMs;
                        reserve=travel+650+2*(int)Math.Clamp(reviewMs,1500,3000);
                        click=true;
                    }else if(initialComparison&&batch is [{Op:"see"}]){
                        // The planner wants a fresh view first. Include that
                        // decision, keeping the refresh and revalidation intact.
                        reserve=2100+3*decision;
                    }else if(batch is [{Op:"scroll"} scroll]&&scroll.Fits(frame)){
                        // Allow a wheel transition, selection and two short
                        // decisions. Bound the influence of provider stalls.
                        // Leave room for a further passage after continued
                        // travel. Reversals and single-notch adjustments
                        // often return to text that was already inspected.
                        int ticks=scroll.Amount!.Value;
                        continuing=Math.Abs(ticks)>=2&&Math.Sign(ticks)==previousDirection;
                        reserve=2100+2*decision;
                    }
                }catch(System.Text.Json.JsonException){ }
            }
            signal.TrySetResult(new(reserve,continuing,click));
        }
    }
    internal NextView? Forecast(bool freeScroll,int previousDirection=0,bool firstDecision=false)=>comparing&&freeScroll?
        new(previousDirection,options>0&&ReadViews==0&&previousDirection==0,firstDecision):null;
    internal int Budget(Estimate estimate,int atStart,int reserve,int glance,bool careful,bool continuing=false,bool click=false){
        if(!comparing||reserve<=0||estimate.Words==0)return estimate.Milliseconds;
        // Only use the item count on initial or sustained forward progress.
        // A completed reading view spends one share of this estimate. A
        // reversal or fine adjustment keeps the review reserve alone.
        int available=Math.Max(0,atStart-reserve);
        // A click does not imply another page of prose, even on the first view.
        if(!click&&(ReadViews==0||continuing)){
            int ahead=Math.Max(1,options-ReadViews-1);
            // Leave a quarter-share of headroom per unknown passage in a
            // multi-item comparison. A short opening can precede dense terms.
            double shares=1+ahead*(ahead>1?1.25:1);
            available=(int)(Math.Max(0,available-1200*ahead)/shares);
        }
        int floor=Math.Max(glance,(int)Math.Round(estimate.Words*60000d/(careful?220:300)));
        return Math.Min(estimate.Milliseconds,Math.Max(floor,Math.Min(estimate.Nominal,available)));
    }
    internal async Task Read(Frame frame,int glance,double patience,bool careful,CancellationToken stop,
        NextView? next=null,ReadingExtent.Position? position=null){
        long start=Stopwatch.GetTimestamp();
        int atStart=Remaining;
        stop.ThrowIfCancellationRequested();
        var phrases=await Measure(frame,stop);
        stop.ThrowIfCancellationRequested();
        var estimate=Plan(phrases,glance,patience,careful,atStart,position);
        int Left(int ms)=>Math.Max(0,ms-(int)Stopwatch.GetElapsedTime(start).TotalMilliseconds);
        int duration=estimate.Milliseconds;
        if(next!=null&&estimate.Words>0){
            if(!next.Decision.IsCompleted){
                using var timer=CancellationTokenSource.CreateLinkedTokenSource(stop);
                var limit=Task.Delay(Left(duration),timer.Token);
                await Task.WhenAny(limit,next.Decision);
                timer.Cancel();
                stop.ThrowIfCancellationRequested();
            }
            if(next.Decision.IsCompletedSuccessfully){
                var cue=next.Decision.Result;
                duration=Budget(estimate,atStart,cue.Reserve,glance,careful,cue.Continuing,cue.Click);
            }
        }
        await Task.Delay(Left(duration),stop);
        stop.ThrowIfCancellationRequested();
        Commit(estimate);
    }
}
