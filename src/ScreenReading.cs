using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace DeskPilot;

// How long a person needs for the text in front of them when the page is not one long
// document: questions with answers, forms, instructions, search results. The text is read
// in the order the task uses it, so each answer is preceded by reading its own question.
// Timing only. Nothing here can start, choose or confirm an action.
//
// Sources: Brysbaert (2019), 190 studies, 238 words per minute for nonfiction, usual range
// 175 to 300. Carver (1992), cited there: 200 when the content has to be understood well
// enough to recognize it later. Nielsen (2008): visitors read 20 to 28% of the words on a
// web page. Kennette and McGuckin: 30 to 45 seconds for each multiple choice question in
// online tests. The time to decide is fitted so that an ordinary question with four choices,
// reading and click included, lands in that range. It was not measured separately.
internal sealed class ScreenReading
{
    internal enum Manner{Full,Form,Scan}
    internal const double StudyRate=200,FormRate=450,ScanRate=238/.25;
    const int ScanLimit=12000,FormLimit=20000;
    [StructLayout(LayoutKind.Sequential)]
    internal readonly record struct Run(ulong Id,int Line,int Words,int Top,int Bottom,int Asks);
    internal sealed class Line(int words,double fresh,int top,int bottom,bool asks,ulong[] ids)
    {
        internal int Words=>words;
        internal double Fresh{get;set;}=fresh;
        internal int Top=>top;
        internal int Bottom=>bottom;
        internal bool Asks=>asks;
        internal ulong[] Ids=>ids;
    }
    internal readonly record struct Step(int ReadMs,int ThinkMs,int Words){
        internal int Total=>ReadMs+ThinkMs;
        internal string Note=>$"Reading / {Words} new words / {ReadMs/1000d:F1} s"+(ThinkMs>0?$" + {ThinkMs/1000d:F1} s deciding":"");
    }
    readonly HashSet<ulong> seen=[];
    readonly ulong salt=BitConverter.ToUInt64(RandomNumberGenerator.GetBytes(8));
    readonly Random random;
    readonly double patience;
    readonly string goal;
    readonly bool studying,tackling;
    bool tackled;
    Line[] lines=[];
    int scanned;
    Manner manner;
    readonly HashSet<ulong> counted=[],decided=[];
    internal Manner How{get;}
    internal double ReadingMs{get;private set;}
    internal double ThinkingMs{get;private set;}
    internal int Words{get;private set;}
    internal int Answers{get;private set;}
    internal int Misses{get;private set;}
    internal ScreenReading(AttentionTask intent,string goal,double patience,int? seed=null){
        How=Classify(intent,goal);
        this.goal=goal;
        studying=intent==AttentionTask.Study;
        tackling=intent is AttentionTask.Orient or AttentionTask.Study&&Tackles(goal);
        this.patience=patience;
        random=seed is {} s?new(s):new();
    }
    static bool Questions(string goal)=>InputRules.Has(goal,@"answer (?:the|this|all|each|every|these|it|them)|questions?|questionnaires?|quiz(?:zes)?|surveys?|exams?|worksheets?|responda|perguntas?|questões|questão|questionários?|pesquisa de opinião|exercícios?");
    // "Complete this activity" does not say what is on the page. The page then decides.
    // A request that brings its own values is a form to fill in, whatever its labels ask.
    internal static bool Tackles(string goal)=>!goal.Contains(':')&&!goal.Contains('"')&&
        InputRules.Has(goal,@"complete|finish|do|take|solve|work (?:through|on)|faça|fazer|termine|resolva|conclua|finalize")&&
        InputRules.Has(goal,@"activity|activities|assignments?|tests?|tasks?|lessons?|modules?|this page|this|atividades?|provas?|tarefas?|testes?|avaliação|lição|módulos?|esta página|essa página|isto|isso");
    // "Click Review" names a button, not something to review.
    static bool Press(string goal)=>goal.Length<60&&System.Text.RegularExpressions.Regex.IsMatch(goal,@"^\s*(?:please\s+)?(?:click|press|clique|aperte)\b",System.Text.RegularExpressions.RegexOptions.IgnoreCase)&&!Questions(goal);
    internal static Manner Classify(AttentionTask intent,string goal)=>
        Questions(goal)||
        intent==AttentionTask.Compose||intent==AttentionTask.Orient&&!Press(goal)&&SessionBehavior.Reads(intent,goal)||
        SessionBehavior.DocumentRead(goal)||PageReview.Infer(goal)!=null?Manner.Full:
        intent is AttentionTask.Locate or AttentionTask.Edit or AttentionTask.Orient?Manner.Scan:Manner.Form;
    double Vary(double spread)=>Math.Exp(spread*(random.NextDouble()+random.NextDouble()+random.NextDouble()-1.5)*2);

    // A new view. Lines already read stay read after scrolling or after an answer is marked.
    // A list of search results is looked over for a promising one on any task.
    internal void View(Run[]? runs,bool results=false){
        scanned=0;
        manner=results?Manner.Scan:How;
        prose=false;
        if(runs==null){Misses++;lines=[];return;}
        lines=[..runs.GroupBy(r=>r.Line).Select(g=>{
            var first=g.First();
            ulong[] ids=[..g.Select(r=>r.Id)];
            double share=ids.Count(id=>!seen.Contains(id))/(double)ids.Length;
            return new Line(first.Words,share<.35?0:first.Words*share,first.Top,first.Bottom,first.Asks!=0,ids);
        }).OrderBy(l=>l.Top)];
        if(results)return;
        tackled|=tackling&&lines.Count(l=>l.Asks)>=2;
        int sentences=lines.Where(l=>l.Words>=6).Sum(l=>l.Words),all=lines.Sum(l=>l.Words);
        prose=sentences>=120&&sentences>=all*.6;
        if(tackled||(studying||tackling)&&prose)manner=Manner.Full;
        if(manner==Manner.Full)Meet();
    }
    // Every question seen so far, in page order. A view reached by going back up is
    // placed before the questions below it.
    bool prose;
    // A long text to read from top to bottom, and not questions to answer one by one.
    internal bool LongText=>manner==Manner.Full&&prose&&!Answering;
    // Other tasks do not wait for the page to be measured before planning.
    internal bool MayRead=>How==Manner.Full||studying||tackling;
    bool Asked=>tackled||Questions(goal);
    void Meet(){
        var asks=lines.Where(l=>l.Asks).ToArray();
        int place=met.Count;
        for(int i=asks.Length-1;i>=0;i--){
            int known=met.FindIndex(m=>Same(m,asks[i].Ids));
            if(known>=0)place=known;else met.Insert(Math.Min(place,met.Count),asks[i].Ids);
        }
    }
    // Questions on the page that the request wants answered. Each is read on its own,
    // even when the request also says to read the text above them. Once they are
    // answered, the same page is not read a second time as one long text.
    internal bool Answering=>Asked&&lines.Length>0&&(Unread<15||lines.Any(l=>l.Asks&&l.Fresh>0));
    // People take questions in the order of the page. The planner is told so, and a plan that
    // passes over an unanswered question is sent back once for that question. It is never
    // reordered here, and a request with its own order is left alone.
    internal const string Order="Work like a person reading this page from the top. Take the questions in page order: answer the first unanswered question, then the next one. Order the clicks of a batch the same way. Scroll down about half a screen at a time with the wheel, never jump with end, ctrl+end or pagedown, and submit after the last question. If the request gives another order, follow the request.";
    const int OrderLimit=4;
    readonly List<ulong[]> met=[];
    readonly HashSet<ulong> reminded=[];
    int reminders,jumps;
    internal bool Ordered=>Asked&&!InputRules.Has(goal,@"only|first|last|start with|starting|backwards?|reverse|order|question \d+|apenas|somente|só|primeir[ao]s?|últim[ao]s?|comece|ordem|pergunta \d+|questão \d+");
    static bool Same(ulong[] a,ulong[] b)=>a.Count(b.Contains)>=Math.Max(a.Length,b.Length)*.75;
    bool Decided(ulong[] ids)=>ids.Count(decided.Contains)>=ids.Length*.9;
    internal string? OutOfOrder(VisualAction[] plan){
        if(!Ordered||manner!=Manner.Full||lines.Length==0||reminders>=OrderLimit)return null;
        var asks=lines.Where(l=>l.Asks).ToArray();
        var answered=new List<ulong[]>();
        bool Open(ulong[] ids)=>!Decided(ids)&&!answered.Any(d=>Same(d,ids))&&!ids.All(reminded.Contains);
        string? Remind(ulong[] ids,string note){
            reminders++;
            reminded.UnionWith(ids);
            return note;
        }
        foreach(var a in plan){
            if(a.Op=="click"&&a.Y is {} y){
                var at=asks.LastOrDefault(l=>l.Top<=y);
                if(at==null||BlockEnd(at.Top,null)<y-4)continue;
                int target=met.FindIndex(m=>Same(m,at.Ids));
                if(met.Take(Math.Max(0,target)).FirstOrDefault(Open) is {} earlier)
                    return Remind(earlier,"No input sent. An earlier question on this page is not answered yet. Answer the questions from the top down, and scroll up first if needed.");
                answered.Add(at.Ids);
            }else if(a.Op=="key"&&a.Value?.ToLowerInvariant() is "end" or "ctrl+end"){
                if(asks.FirstOrDefault(l=>Open(l.Ids)) is {} open)
                    return Remind(open.Ids,"No input sent. Do not jump to the end. Answer the first unanswered question here, then scroll down a little with the wheel.");
                if(jumps++==0){reminders++;return "No input sent. Do not jump to the end. Scroll down a little with the wheel so that no question is passed over.";}
            }else if(a.Op=="scroll"&&a.Amount<0||a.Op=="key"&&a.Value?.ToLowerInvariant() is "pagedown" or "space"){
                // A question with the next one below it is complete on this view.
                if(asks.SkipLast(1).FirstOrDefault(l=>Open(l.Ids)) is {} left)
                    return Remind(left.Ids,"No input sent. Answer the questions visible here from the top down before scrolling.");
                return null;
            }
        }
        return null;
    }
    internal double Unread=>lines.Sum(l=>l.Fresh);
    // New words in full sentences, each counted for one view only.
    internal int Prose(){
        double words=0;
        foreach(var l in lines)if(l.Words>=5){
            words+=l.Words*l.Ids.Count(id=>!counted.Contains(id))/(double)l.Ids.Length;
            counted.UnionWith(l.Ids);
        }
        return (int)words;
    }

    // Choices can continue below the one that is picked. They belong to the same question,
    // which ends where the next question or the next target starts.
    internal int BlockEnd(int y,int? next){
        var heights=lines.Select(l=>l.Bottom-l.Top).Order().ToArray();
        if(heights.Length==0)return y;
        int text=Math.Max(8,heights[heights.Length/2]),end=y+text;
        foreach(var l in lines){
            if(l.Top<=end&&l.Bottom<=end)continue;
            if(l.Top<=y)continue;
            if(l.Asks||l.Top-end>text*2.4||l.Top-y>text*18||next>y&&l.Bottom>=next)break;
            end=Math.Max(end,l.Bottom);
        }
        return end;
    }
    // Reads everything unread down to this height. Null reads the whole view.
    internal Step To(int? y,int? next=null,bool answer=true,int compose=0){
        int limit=y is {} at?BlockEnd(at,next):int.MaxValue;
        var part=lines.Where(l=>l.Fresh>0&&l.Top<=limit).ToArray();
        double words=part.Sum(l=>l.Fresh);
        // People slow down and speed up between passages.
        double rate=manner switch{Manner.Full=>StudyRate,Manner.Form=>FormRate,_=>ScanRate}*(1+(.5-patience)*.14)*Vary(.1);
        double read=words*60000/rate;
        if(manner!=Manner.Full){
            read=Math.Min(read,Math.Max(0,(manner==Manner.Scan?ScanLimit:FormLimit)-scanned));
            scanned+=(int)read;
        }
        double think=0;
        if(manner==Manner.Full&&y.HasValue&&answer){
            // Each question is decided once, when it is answered, even if its text was
            // read earlier together with another one.
            int asked=Array.FindLastIndex(lines,l=>l.Asks&&l.Top<=y.Value);
            if(asked>=0&&BlockEnd(lines[asked].Top,null)<y.Value-4)asked=-1;
            bool open=asked>=0&&lines[asked].Ids.Count(decided.Contains)<lines[asked].Ids.Length*.9;
            double question=0;
            if(open){
                question=lines[asked].Words;
                for(int i=asked+1;i<lines.Length&&!lines[i].Asks&&lines[i].Top<=limit;i++)question+=lines[i].Words;
                decided.UnionWith(lines[asked].Ids);
            }else if(asked<0)question=words;
            question=Math.Min(60,question);
            // Nothing new above a button such as Next, so nothing to decide either.
            if(open||question>=12){
                think=Math.Clamp((4000+450*question)*(asked<0?.5:1)*Vary(.28),2000,45000);
                // Now and then the question is read again before answering.
                if(random.NextDouble()<.15)read+=question*.6*60000/rate;
                Answers++;
            }
        }
        if(compose>0&&Array.FindLast(lines,l=>l.Asks&&l.Top<=y) is {} written)decided.UnionWith(written.Ids);
        if(compose>0)think=Math.Max(think,Math.Clamp((1500+450*compose)*Vary(.15),1500,30000));
        foreach(var l in part){l.Fresh=0;seen.UnionWith(l.Ids);}
        Words+=(int)Math.Round(words);
        ReadingMs+=read;ThinkingMs+=think;
        return new((int)read,(int)think,(int)Math.Round(words));
    }
    // Another part of the program already gave the long lines their reading time.
    internal void Passage(){
        foreach(var l in lines)if(l.Words>=5&&!l.Asks){l.Fresh=0;seen.UnionWith(l.Ids);}
    }
    // Words the task has to come up with. Text supplied in the request needs no thought.
    int Own(VisualAction? a){
        if(How==Manner.Scan||a is not {Op:"type",Value:{} text}||goal.Contains(text.Trim(),StringComparison.OrdinalIgnoreCase))return 0;
        int words=text.Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries).Length;
        return words>=4&&!text.StartsWith("http",StringComparison.OrdinalIgnoreCase)?words:0;
    }
    // What has to be read and decided before this step of the plan.
    internal Step Before(VisualAction[] plan,int i){
        var a=plan[i];
        var following=i+1<plan.Length?plan[i+1]:null;
        switch(a.Op){
            case "click" or "doubleClick" or "rightClick" or "drag":
                // Text typed right after the click is worded before reaching for the field.
                int own=Own(following is {Op:"key",Value:"ctrl+a" or "end"}&&i+2<plan.Length?plan[i+2]:following);
                int? next=plan.Skip(i+1).FirstOrDefault(n=>n.Pointer)?.Y;
                return To(a.Y!.Value,next,following?.Op!="type",own);
            case "scroll" or "done" or "verified":return To(null);
            case "key" when a.Value?.ToLowerInvariant() is "pagedown" or "space" or "down" or "end":return To(null);
            case "type" when i==0&&Own(a) is >0 and var words:
                return new(0,(int)Math.Clamp((1500+450*words)*Vary(.15),1500,30000),0);
            default:return default;
        }
    }

    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32)]
    [DllImport("DeskCapture.dll",ExactSpelling=true)]
    static extern int ReadScreenLines(nint pixels,int width,int height,ulong salt,[Out]Run[] runs,int capacity);
    static readonly SemaphoreSlim single=new(1);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetWindowText(nint window,System.Text.StringBuilder text,int max);
    internal static bool Results(string title)=>InputRules.Has(title,@"(?:google|bing|yahoo|brave|ecosia) search|pesquisa google|- search|at duckduckgo|search results|resultados da (?:pesquisa|busca)");
    internal static bool Results(nint window){
        var text=new System.Text.StringBuilder(260);
        GetWindowText(window,text,text.Capacity);
        return Results(text.ToString());
    }
    // Leaves out the browser's own bars, whose text is not part of the page.
    static Run[]? Recognize(Frame frame,ulong salt,bool browser){
        using var stream=new MemoryStream(frame.Jpeg);
        using var image=new Bitmap(stream);
        if(image.Width>4096||image.Height>4096)return null;
        int skip=browser?image.Height*12/100:0;
        var data=image.LockBits(new(Point.Empty,image.Size),ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
        try{
            if(data.Stride!=image.Width*4)return null;
            var runs=new Run[4096];
            int n=ReadScreenLines(data.Scan0+skip*data.Stride,image.Width,image.Height-skip,salt,runs,runs.Length);
            if(n<0||n>runs.Length)return null;
            return [..runs[..n].Select(r=>r with{Top=r.Top+skip,Bottom=r.Bottom+skip})];
        }finally{image.UnlockBits(data);}
    }
    internal async Task<Run[]?> Measure(Frame frame,bool browser,CancellationToken stop){
        stop.ThrowIfCancellationRequested();
        if(!single.Wait(0))return null;
        var pending=Task.Run(()=>{
            try{return Recognize(frame,salt,browser);}
            catch(Exception){return null;}
            finally{single.Release();}
        });
        try{return await pending.WaitAsync(TimeSpan.FromSeconds(3),stop);}
        catch(TimeoutException){return null;}
    }
}
