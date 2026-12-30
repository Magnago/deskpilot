using System.Text.Json;
using DeskPilot;

// Compare two letter pairs from the same simulated state and physical effort.
// Each row is independent. No real keyboard, stopwatch or document involved.
internal static class PairStudy
{
    static int First(string pair,int seed,string mode,bool exact=true,bool recovered=false){
        var state=new SessionBehavior(seed,()=>0);
        state.Begin((mode=="Interrupted"?"Copy":mode)+" the line",false);
        if(mode=="Interrupted")state.Trouble(RecoveryCause.Interrupted);
        var h=state.Hands;
        h.TypeStart();
        return h.CharacterGap(pair,1,recovered,TypingDistribution.Letter(pair[0]),TypingDistribution.Letter(pair[1]),exact);
    }
    internal static void Rules(){
        Checks.Check(LetterPairs.Factor('d','e')<LetterPairs.Factor('d','c')&&
            LetterPairs.Factor('t','h')<LetterPairs.Factor('t','j')&&
            LetterPairs.Factor('e','e')==1&&LetterPairs.Factor('A','b')==1&&
            LetterPairs.Factor('a','ç')==1&&LetterPairs.Factor('1','a')==1,
            "bilingual letter timing leaves repetitions, uppercase, accents and digits alone");
        foreach(string mode in new[]{"Edit","Search","Interrupted","Calculate","Read","Compare"})
            Checks.Check(Enumerable.Range(0,64).All(i=>First("th",i,mode)==First("tj",i,mode)),
                "letter frequencies do not affect "+mode);
        foreach(string mode in new[]{"Copy","Draft"}){
            Checks.Check(Enumerable.Range(0,128).All(i=>
                First("th",i,mode,false)==First("tj",i,mode,false)&&
                First("th",i,mode,true,true)==First("tj",i,mode,true,true)),
                "only exact unrecovered fields use letter frequencies for "+mode);
            Checks.Check(Enumerable.Range(0,128).All(i=>First("th",i,mode)<=First("tj",i,mode))&&
                Enumerable.Range(0,128).Count(i=>First("th",i,mode)<First("tj",i,mode))>110,
                "fast and rare pairs differ at matched motor effort for "+mode);
        }
    }
    internal static int Run(){
        foreach(var (common,uncommon) in new[]{("th","tj"),("an","aj"),("he","hx"),("de","dc"),("qu","qj"),("se","sz")})
        foreach(var mode in new[]{"Copy","Draft","Edit","Interrupted","Search"}){
            var rows=Enumerable.Range(28001,512).Select(seed=>(a:First(common,seed,mode),b:First(uncommon,seed,mode))).ToArray();
            Console.WriteLine(JsonSerializer.Serialize(new{common,uncommon,mode,sessions=rows.Length,
                commonMs=rows.Average(r=>r.a),uncommonMs=rows.Average(r=>r.b),
                faster=rows.Count(r=>r.a<r.b),same=rows.Count(r=>r.a==r.b),slower=rows.Count(r=>r.a>r.b)}));
        }
        return 0;
    }
}
