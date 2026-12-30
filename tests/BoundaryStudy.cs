using System.Text.Json;
using DeskPilot;

// Compare a mapped space with the same transition without a known scan code.
// Sampling before the space is identical. No actual input or text collection.
internal static class BoundaryStudy
{
    static readonly KeyStroke Space=new(32,57,false,[]);
    static int[] Plan(string line,int seed,string intent,KeyStroke? space,bool exact=true,bool resumed=false){
        var session=new SessionBehavior(seed,()=>0);
        session.Begin((intent=="Interrupted"?"Copy":intent)+" the line",false);
        if(intent=="Interrupted")session.Trouble(RecoveryCause.Interrupted);
        var h=session.Hands;
        h.TypeStart();
        var row=new int[line.Length-1];
        for(int i=0;i<row.Length;i++){
            var from=line[i]==' '?space:TypingDistribution.Letter(line[i]);
            var to=char.IsAsciiLetterLower(line[i])?TypingDistribution.Letter(line[i+1]):null;
            row[i]=h.CharacterGap(line,i+1,resumed,from,to,exact);
        }
        return row;
    }
    static (int changed,int total,double mean,double control) Compare(string line,string mode,
        int count,bool exact=true,bool resumed=false,KeyStroke? mapped=null){
        int changed=0,total=0;
        double gap=0,control=0;
        for(int seed=41000;seed<41000+count;seed++){
            var x=Plan(line,seed,mode,mapped??Space,exact,resumed);
            var y=Plan(line,seed,mode,null,exact,resumed);
            for(int i=0;i<x.Length;i++){
                if(x[i]!=y[i]){
                    if(line[i]!=' '||x[i]>y[i]||x[i]<60)throw new Exception("Unexpected interval change");
                    changed++;
                }
                if(line[i]!=' ')continue;
                total++;
                gap+=x[i];control+=y[i];
            }
        }
        return (changed,total,gap/total,control/total);
    }
    internal static void Rules(){
        foreach(string mode in new[]{"Copy","Draft"}){
            foreach(string line in new[]{"the sky","de casa","tea in","por uma","a rua do sol"}){
                var r=Compare(line,mode,96);
                Checks.Check(r.changed>r.total/2&&r.mean<r.control,"prepared plain link / "+mode+" / "+line);
            }
            foreach(string line in new[]{"red sky","mar azul","then back","to API","na ação","room 32","de  casa",
                "x.the book","sand box","a user_id","by you!","at abcdefghijkl","go. the","the\t blue","a. the"}){
                Checks.Check(Compare(line,mode,48).changed==0,"whole plain tokens only / "+mode+" / "+line);
            }
            Checks.Check(Compare("the red",mode,48,false).changed==0&&Compare("the red",mode,48,true,true).changed==0,
                "untouched without verified entry or on return / "+mode);
            foreach(var key in new KeyStroke[]{new(32,57,true,[]),new(32,57,false,[16]),new(32,50,false,[]),new(66,57,false,[])})
                Checks.Check(Compare("the red",mode,48,mapped:key).changed==0,"space mapping required / "+mode);
            Checks.Check(Compare("abcdefghijklmnopqrstuvwxy the",mode,48).changed==0,
                "renewal wins over a familiar word / "+mode);
        }
        foreach(string mode in new[]{"Edit","Search","Interrupted","Read","Compare","Calculate"})
            Checks.Check(Compare("a casa no alto",mode,48).changed==0,"unchanged / "+mode);
    }
    internal static int Run(){
        foreach(string mode in new[]{"Copy","Draft","Copy exactly","Search","Edit","Interrupted"})
        foreach(string line in new[]{"the sky","red sky","de casa","mar azul","in the","a map of the world","a visita ao jardim",
            "abcdefghijklmnopqrstuvwxy the","in  the","the red!"}){
            var r=Compare(line,mode,384);
            Console.WriteLine(JsonSerializer.Serialize(new{mode,line,r.total,r.changed,r.mean,r.control}));
        }
        return 0;
    }
}
