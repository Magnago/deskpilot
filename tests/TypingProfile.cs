using DeskPilot;
using System.Text.Json;

// Generated passages only. The clock advances by the intended key intervals.
// No observer, desktop events, clipboard or actual elapsed time are used.
internal static class TypingProfile
{
    static readonly string[] Exercises=[
        "on friday the planning committee meets in the library",
        "a primeira turma vai conhecer a biblioteca da escola",
        "put the glass bottle on the wooden table by the window",
        "o motorista deixou as ferramentas no carro da equipe",
        "the evening class will discuss the design of the system",
        "a caixa de ferramentas fica na bancada perto da porta",
        "we will need three small batteries for this little motor",
        "aquela professora apresentou duas propostas na primeira oficina",
        "read the instructions carefully before assembling the circuit",
        "depois da chuva a estrada para a serra ficou escorregadia",
        "consider the different positions of the moving camera",
        "vamos revisar os dados coletados durante a visita ao centro",
        "the students are testing a different solution in the afternoon",
        "o professor deixou seu caderno azul em cima do armario",
        "please prepare the final report and share the results on monday"];
    static readonly string[] Extra=[
        "the first balloon disappeared behind the tall buildings",
        "todas as mesas amarelas ficam no fundo da sala de aula",
        "a large flock of birds passed across the evening sky",
        "depois do intervalo podemos visitar o parque municipal",
        "the introductory course covers a variety of applications",
        "a equipe recebeu os documentos do segundo semestre",
        "professional equipment requires regular maintenance",
        "prepare uma pequena surpresa para o nosso encontro",
        "the audience listened carefully to the final announcement",
        "uma pequena parte do aparelho deve permanecer na oficina",
        "my ticket includes an additional stop near the river",
        "o nosso passeio de bicicleta termina na praia do sul",
        "some red apples rolled off the counter into a basket",
        "as fotografias antigas mostram uma cidade diferente",
        "a black and white kitten fell asleep under the blanket"];

    internal static int[][] Plan(HumanInput hand,string text){
        KeyStroke? At(int k)=>text[k]==' '?new(32,57,false,[]):TypingDistribution.Letter(text[k]);
        var samples=new List<int[]>();
        int time=0;
        void Press(int index,int gap,int dwell){
            samples.Add([time,time+dwell,char.ToUpperInvariant(text[index])]);
            time+=gap;
        }
        for(int i=0;i<text.Length;i++){
            var first=At(i)!;
            var next=i+1<text.Length&&text[i]!=' '&&text[i+1]!=' '?At(i+1):null;
            int gap=hand.CharacterGap(text,i+1,false,first,next,true);
            int hold=CheckTiming.Hold(hand,gap,first,next,text);
            if(next!=null&&KeyCoordination.Plan(hand,text,i,first,next,gap,hold,At,true) is {} run){
                for(int j=0;j<run.Count;j++)
                    Press(i+j,run[j].Gap,j+1<run.Count?run[j].Gap+run[j+1].Overlap:run[j].Hold);
                i+=run.Count-1;
            }else Press(i,gap,hold);
        }
        return samples.ToArray();
    }

    internal static void Rules(){
        var a=TypingDistribution.Letter('a')!;
        var l=TypingDistribution.Letter('l')!;
        var deltas=new List<int>();
        var dwell=new List<int>();
        var queryChanges=new List<int>();
        var queryRates=new List<double>();
        bool safeLookup=true;
        bool intact=true,unchanged=true,limited=true;
        int overlap=0;
        for(int seed=7710;seed<7774;seed++){
            HumanInput Start(string mode="Copy"){
                var s=new SessionBehavior(seed,()=>0);
                s.Begin(mode+" the line",false);
                s.Hands.TypeStart();
                return s.Hands;
            }
            foreach(string task in new[]{"Copy","Draft","Edit","Search"}){
                var baseHold=Start(task).KeyHold();
                int Hold(KeyStroke? b,bool exact=true,bool recovered=false)=>
                    Start(task).LetterHold(180,a,b,exact,recovered);
                unchanged&=Hold(null)==baseHold&&Hold(l,false)==baseHold&&Hold(l,true,true)==baseHold&&
                    Hold(l with{Held=[16]})==baseHold&&Hold(l with{Scan=0})==baseHold&&
                    Hold(l with{Extended=true})==baseHold;
                if(task is "Search" or "Edit")unchanged&=Hold(l)==baseHold;
                else limited&=Hold(l) is >=73 and <=128&&Start(task).LetterHold(55,a,l,true,false)==43;
            }
            const string query="green trees near the little school";
            foreach(var other in new[]{"book","room 12","a  b","example.org"," one two","a b!"})
                safeLookup&=Start("Search").EntryHold(other,180,a,l,true,false)==Start("Search").KeyHold();
            safeLookup&=Start("Search exactly").EntryHold(query,180,a,l,true,false)==Start("Search exactly").KeyHold();
            safeLookup&=Start("Search").EntryHold(query,180,a,l,false,false)==Start("Search").KeyHold();
            safeLookup&=Start("Search").EntryHold(query,180,a,l,true,true)==Start("Search").KeyHold();
            safeLookup&=Start("Search").EntryHold(query,180,a,l with{Held=[16]},true,false)==Start("Search").KeyHold();
            var planned=Plan(Start("Search"),query);
            queryRates.Add(12000d*(query.Length-1)/planned[^1][0]);
            for(int k=0;k<planned.Length;k++){
                var key=planned[k];
                safeLookup&=key[2]==char.ToUpperInvariant(query[k])&&key[0]<key[1]&&
                    (k+2>=planned.Length||key[1]<planned[k+2][0]);
                if(k+1==planned.Length)continue;
                if(query[k]==query[k+1]||query[k]==' '||query[k+1]==' ')
                    safeLookup&=key[1]<planned[k+1][0];
                if(k>0&&query[k-1]!=' '&&query[k]!=' '&&query[k+1]!=' ')
                    queryChanges.Add(Math.Abs(planned[k+1][0]-2*key[0]+planned[k-1][0]));
            }
            foreach(string text in Exercises.Take(3)){
                var events=Plan(Start(),text);
                for(int i=0;i<events.Length;i++){
                    var key=events[i];
                    intact&=key[2]==char.ToUpperInvariant(text[i])&&key[1]>key[0]&&
                        (i+2>=events.Length||key[1]<events[i+2][0]);
                    if(i+1>=events.Length||text[i]==' '||text[i+1]==' ')continue;
                    if(key[1]>events[i+1][0]){
                        overlap++;
                        intact&=text[i]!=text[i+1]&&key[1]<events[i+1][1];
                    }
                    dwell.Add(key[1]-key[0]);
                    if(i>0&&text[i-1]!=' ')
                        deltas.Add(Math.Abs(events[i+1][0]-2*key[0]+events[i-1][0]));
                }
            }
        }
        Checks.Check(unchanged,"no prepared contact on lookup intent alone, nonletters, modifiers, edits or recovery");
        Checks.Check(safeLookup,"lookups preserve order, release and exclusions for unverified or complex text");
        Checks.Check(queryRates.Average() is >85 and <130&&queryChanges.Order().ElementAt(queryChanges.Count/2) is >=28 and <=60,
            "short prepared queries keep varied interior intervals without a stalled average");
        Checks.Check(limited,"mapped letter contacts preserve release margin and maximum hold");
        Checks.Check(intact,"no missing or reordered letters, repeated key overlap or third simultaneous contact");
        Checks.Check(overlap>.25*dwell.Count&&overlap<.65*dwell.Count,"prepared sequences include both separate and overlapping contacts");
        Checks.Check(deltas.Order().ElementAt(deltas.Count/2) is >=28 and <=60&&
            deltas.Count(d=>d<2)<.07*deltas.Count,"variation survives inside ordinary words");
    }

    internal static int Run(bool extra){
        foreach(var mode in new[]{"Copy","Draft","Search","Edit","Interrupted"})
        for(int seed=extra?411200:280200;seed<(extra?411328:280328);seed++){
            long now=0;
            var s=new SessionBehavior(seed,()=>now);
            s.Begin((mode=="Interrupted"?"Copy":mode)+" the line",false);
            if(mode=="Interrupted")s.Trouble(RecoveryCause.Interrupted);
            foreach(var text in extra?Extra:Exercises){
                now+=s.Hands.TypeStart();
                int[][] events=Plan(s.Hands,text);
                if(events.Length!=text.Length)throw new Exception("Incomplete profile");
                now+=events[^1][1]+750;
                Console.WriteLine(JsonSerializer.Serialize(new{mode,seed,events}));
            }
        }
        return 0;
    }
}
