using System.Text.RegularExpressions;
namespace DeskPilot;

// Local, per-request evidence for Human mode. Text never grants permission
// to act. Only hashes and counts survive a successful panel observation.
internal sealed class PageReview
{
    internal static AttentionTask? Infer(string goal){
        if(goal.Length is 0 or >4096||InputRules.NoScreen(goal)||InputRules.Sensitive(goal)||
           InputRules.Has(goal,@"only|just|skip|skim|ignore|except|exclude|without|browser tabs?|do not|don't|never|apenas|somente|pule|exceto|sem|não|type exactly|copy exactly|selected tab|current tab|this tab|aba atual|look up|find|locate|encontre|localize"))return null;
        if(Regex.IsMatch(goal,@"^\s*(?:please\s+)?(?:click|press|select|open|launch|type|paste|copy|clique|selecione|abra|digite|cole)\b",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant))return null;
        if(InputRules.Has(goal,@"compare|contrast|compare os|comparar|contraste"))return AttentionTask.Compare;
        if(InputRules.Has(goal,@"reconcile|sum up|add up|reconcil\w*|concilie|somar")||
           InputRules.Has(goal,@"calculate|compute|add|sum|total|calcule|calcular")&&
           InputRules.Has(goal,@"counts|entries|records|logs|values|figures|results|items|sections|panels|across|combined|stations|registros|valores|resultados|itens|seções|painéis"))
            return AttentionTask.Calculate;
        if(InputRules.Has(goal,@"analy[sz]e|evaluate|assess|summari[sz]e|review|synthesi[sz]e|analise|avalie|resuma|revise")||
           InputRules.Has(goal,@"answer|complete|finish|responda")&&
           InputRules.Has(goal,@"questions?|worksheet|report|instructions|guidelines|exercises?|perguntas?|instruções|exercícios?|relatório"))
            return AttentionTask.Study;
        return null;
    }

    // Use an inferred strip only for a multi-source request tied to that group.
    internal static bool Relevant(string request,string label){
        if(!InputRules.Has(request,@"reconcile|combined|across|all|every|both|each|total|sum|add up|concilie|todas?|todos?|ambas|cada|somar"))return false;
        if(InputRules.Has(request,@"(?:all|both|every|each|across|todas|ambas|cada) (?:the |as )?(?:in-page )?(?:tabs?|panels?|abas?|painéis)"))return true;
        if(label.Length is 0 or >160)return false;
        var terms=Regex.Matches(request.ToLowerInvariant(),@"[\p{L}\p{N}]{4,}").Select(m=>m.Value).ToHashSet();
        return Regex.Matches(label.ToLowerInvariant(),@"[\p{L}\p{N}]{4,}").Any(m=>
            m.Value is not ("page" or "menu" or "navigation" or "tabs" or "more" or "this" or "that" or "view" or "main" or "your" or "with" or "from" or "total")&&terms.Contains(m.Value));
    }

    internal sealed class Sample
    {
        internal Dictionary<int,int> Lines{get;}=[];
        internal bool Related;
        internal void Add(string line){
            if(line.Length is 0 or >2048||Lines.Count>=128)return;
            int words=Regex.Count(line,@"[\p{L}\p{N}]+");
            if(words>0)Lines.TryAdd(StringComparer.Ordinal.GetHashCode(line),words);
        }
    }
    readonly HashSet<int> known=[];
    internal int NewWords(Sample sample)=>sample.Lines.Where(p=>!known.Contains(p.Key)).Sum(p=>p.Value);
    internal void Accept(Sample sample)=>known.UnionWith(sample.Lines.Keys);
}
