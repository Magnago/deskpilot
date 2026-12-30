using DeskPilot;
using System.Text.Json;

// Planned keydown intervals and release timing only. No keyboard, foreground,
// planner, input delivery, task scheduler, or accessibility requests are used.
internal static class TypingDistribution
{
    internal static KeyStroke? Letter(char c){
        const string rows="qwertyuiopasdfghjklzxcvbnm";
        int i=rows.IndexOf(c);
        if(i<0)return null;
        int scan=i<10?16+i:i<19?30+i-10:44+i-19;
        return new((ushort)char.ToUpperInvariant(c),(ushort)scan,false,[]);
    }

    internal static int Run(){
        foreach(var (sample,text) in new[]{
            ("prose","the second group is ready to present the latest results, and the next team will follow. we can start at noon."),
            ("portuguese","a equipe vai abrir a nova pasta e escrever o nome do projeto. depois vamos conferir os dados e salvar o arquivo."),
            ("numbers","740"),
            ("short","elm"),
            ("additional","bright copper ribbons settle around the glass cylinder as the liquid slowly cools. record the temperature."),
            ("additional-pt","as teclas ficam perto da janela, mas o papel continua guardado na gaveta. deixe tudo sobre a mesa.")}){
            foreach(var mode in new[]{"Copy","Draft","Edit","Interrupted"}){
                var all=new List<int>();var inside=new List<int>();
                var end=new List<int>();var start=new List<int>();var speed=new List<double>();
                var launches=new List<int>();var repeats=new List<int>();var alternate=new List<int>();
                var contacts=new List<int>();
                int pairs=0,flat=0,adjacent=0,flatFloor=0;
                bool alternateSet=sample.StartsWith("additional");
                for(int seed=alternateSet?20000:0;seed<(alternateSet?20000:0)+512;seed++){
                    long time=0;
                    var s=new SessionBehavior(seed,()=>time);
                    s.Begin((mode=="Interrupted"?"Copy":mode)+" the line",false);
                    if(mode=="Interrupted")s.Trouble(RecoveryCause.Interrupted);
                    var h=s.Hands;
                    int prior=0;bool consecutive=false;
                    time+=h.TypeStart();
                    int gapAt(int i){
#if PREVIEW15
                        int planned=h.CharacterGap(text,i+1);
                        if(i+1<text.Length&&Letter(text[i]) is {} a&&Letter(text[i+1]) is {} b)
                            return KeyCoordination.Gap(planned,a.Scan,b.Scan,s);
                        return planned;
#else
                        return h.CharacterGap(text,i+1,false,Letter(text[i]),i+1<text.Length?Letter(text[i+1]):null,true);
#endif
                    }
                    long span=0;
                    void Note(int i,int gap,int hold){
                        if(i+1==text.Length){
#if PREVIEW15
                            int release=gap-hold;
#else
                            int release=h.ReleaseDelay(gap-hold,true,true);
#endif
                            end.Add(release);
                            int transition=h.AfterAction(new("type",text),new("click",X:30,Y:80));
                            contacts.Add(hold+release+transition);
                            return;
                        }
                        all.Add(gap);span+=gap;time+=gap;
                        if(Letter(text[i]) is {} a&&Letter(text[i+1]) is {} b){
                            inside.Add(gap);
                            if(i==0||!char.IsLetter(text[i-1]))launches.Add(gap);
                            if(a.Key==b.Key)repeats.Add(gap);
                            if(KeyCoordination.Alternate(a,b))alternate.Add(gap);
                            if(consecutive){adjacent++;if(gap==prior)flat++;if(gap==55&&prior==55)flatFloor++;}
                            consecutive=true;prior=gap;
                        }else{
                            if(text[i]==' '&&i>0&&char.IsLetter(text[i-1]))start.Add(gap);
                            consecutive=false;
                        }
                    }
                    for(int i=0;i<text.Length;i++){
                        int gap=gapAt(i);
#if PREVIEW15
                        int hold=Math.Min(gap-12,h.KeyHold());
                        if(i+1<text.Length&&Letter(text[i]) is {} a&&Letter(text[i+1]) is {} b&&
                           KeyCoordination.CanOverlap(a,b,gap,hold,s)){
                            int next=gapAt(i+1),second=Math.Min(next-12,h.KeyHold());
                            int overlap=Math.Min(second/2,h.Between(12,28));
                            Note(i,gap,gap+overlap);Note(++i,next,second);pairs++;
                        }
#else
                        int hold=CheckTiming.Hold(h,gap,Letter(text[i]),i+1<text.Length?Letter(text[i+1]):null);
                        if(i+1<text.Length&&Letter(text[i]) is {} a&&Letter(text[i+1]) is {} b&&
                            KeyCoordination.Plan(h,text,i,a,b,gap,hold,j=>Letter(text[j]),true) is {} sequence){
                            for(int j=0;j<sequence.Count;j++){
                                var contact=sequence[j];
                                Note(i+j,contact.Gap,j+1==sequence.Count?contact.Hold:contact.Gap+sequence[j+1].Overlap);
                            }
                            i+=sequence.Count-1;pairs+=sequence.Count-1;
                        }
#endif
                        else Note(i,gap,hold);
                    }
                    speed.Add(12000d*(text.Length-1)/span);
                }
                double? Mean(List<int> xs)=>xs.Count==0?null:Math.Round(xs.Average(),2);
                double? Q(List<int> xs,double q)=>xs.Count==0?null:xs.Order().ElementAt((int)((xs.Count-1)*q));
                Console.WriteLine(JsonSerializer.Serialize(new{sample,mode,alternateSet,sessions=512,length=text.Length,
                    intervals=all.Count,internalCount=inside.Count,minimum=inside.Count(x=>x==KeyCoordination.MinimumGap),
                    adjacent,flat,flatFloor,pairs,within=Mean(inside),wordStart=Mean(start),launch=Mean(launches),
                    repeated=Mean(repeats),opposite=Mean(alternate),p10=Q(inside,.1),p50=Q(inside,.5),p90=Q(inside,.9),
                    terminal=Mean(end),lastDownToTransition=Mean(contacts),medianPlannedRate=Math.Round(speed.Order().ElementAt(255),2)}));
            }
        }
        return 0;
    }
}
