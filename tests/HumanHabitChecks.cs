using System.Text.Json;
using DeskPilot;
using static Checks;

// Small human habits that must never change the result: a resting hand and a corrected slip.
static class HumanHabitChecks{
    static KeyStroke? Map(char c){
        if(c==' ')return new(32,57,false,[]);
        int n="qwertyuiopasdfghjklzxcvbnm".IndexOf(c);
        return n<0?null:new((ushort)char.ToUpperInvariant(c),(ushort)(n<10?16+n:n<19?30+n-10:44+n-19),false,[]);
    }
    static HumanInput Hand(int seed){
        var state=new SessionBehavior(seed);state.Begin("Fill in this form",false);
        return state.Hands;
    }
    internal static async Task Run(){
        foreach(var goal in new[]{"Fill in this registration: first name Maya, postal code B3H 1A1, notes: Ground floor seats please.","Search for the museum hours"})
            Check(BrowserSlip.Permitted(goal),"ordinary web request may contain a slip / "+goal);
        foreach(var goal in new[]{"Enter the code","Type my password","Use this verification code","Log in with this login","Type it without mistakes","Enter the postal code and my password"})
            Check(!BrowserSlip.Permitted(goal),"no slip in a sensitive request / "+goal);
        foreach(var text in new[]{"KM-7294-TR","B3H 1A1","2026","a@b.ca","https://x.ca","x.y","abc","pin_one","two  gaps","line\nline"})
            Check(Enumerable.Range(0,200).All(i=>BrowserSlip.Choose(Hand(i),text,Map)==null),"codes and addresses stay clean / "+text.Replace('\n','/'));
        Check(BrowserSlip.Choose(null,"Ground floor seats please",Map)==null&&
            Enumerable.Range(0,200).All(i=>BrowserSlip.Choose(Hand(i),"Ground floor seats please",_=>null)==null),"no slip in Robot or on an unknown layout");
        string[] form=["Maya","Tran","Birch Lab","Cedar Lane","Halifax","Ground floor seats please.","Sample note","Lake Superior"];
        var gaps=new List<double>();
        int twice=0,clean=0;
        bool valid=true;
        for(int i=0;i<250;i++){
            var hand=Hand(i*7919);
            int letters=0,last=0,total=0;
            for(int round=0;round<4;round++)foreach(var text in form){
                int from=0,here=0;
                while(BrowserSlip.Choose(hand,text,Map,from) is {} s){
                    valid&=s.At>=from&&s.At>0&&s.Letter!=text[s.At]&&s.At+1+s.Run.Length<text.Length&&Math.Abs(s.Wrong.Scan-Map(text[s.At])!.Scan)==1;
                    int at=letters+text[..s.At].Count(char.IsLetter);
                    if(total++>0)gaps.Add(at-last);
                    last=at;from=s.At+1;here++;
                }
                if(here>1)twice++;
                letters+=text.Count(char.IsLetter);
                if(round==0&&text==form[^1]&&total==0)clean++;
            }
        }
        double mean=gaps.Average(),spread=Math.Sqrt(gaps.Average(g=>(g-mean)*(g-mean)));
        Check(valid,"a neighboring key, never longer than the requested text");
        Check(spread>mean*.8&&gaps.Count(g=>g<=10)>gaps.Count/12&&gaps.Count(g=>g>=90)>gaps.Count/16,
            $"no rhythm between slips (distance {mean:F0} letters on average, {spread:F0} spread, from {gaps.Min():F0} to {gaps.Max():F0})");
        Check(twice>10&&clean>20,$"some fields get two slips, some whole forms none ({twice} and {clean})");
        const string line="Ground floor seats please";
        var plans=Enumerable.Range(0,800).Select(i=>BrowserSlip.Choose(Hand(i*7919),line,Map)).OfType<BrowserSlip>().ToArray();
        Check(plans.Select(p=>p.Run.Length).Distinct().Count()>=3,"some slips are noticed at once, others a few letters later");
        bool exact=true,stops=true,untouched=true;
        foreach(var plan in plans.Take(40)){
            int presses=2*(plan.Run.Length+1);
            for(int fault=-1;fault<=presses;fault++){
                string field=line[..plan.At];
                int sent=0;
                Task Press(KeyStroke? key,int hold){
                    sent++;
                    if(key==null){if(field.Length==0)exact=false;else field=field[..^1];}
                    else field+=key==plan.Wrong&&sent==1?plan.Letter:key.Key==32?' ':char.ToLowerInvariant((char)key.Key);
                    return Task.CompletedTask;
                }
                bool stopped=false;
                long until=Environment.TickCount64;
                Task<string?> Read()=>Task.FromResult(sent==fault?"changed by the page":field);
                try{await plan.Play(Hand(3),line,Read,Press,ms=>fault>=0&&sent==fault?Task.Delay(fault==0||plan!=plans[0]?0:1):Task.CompletedTask).WaitAsync(TimeSpan.FromMilliseconds(fault<0?5000:40));}
                catch(Handoff){stopped=true;}
                catch(TimeoutException){stopped=true;}
                if(fault<0)exact&=!stopped&&field==line[..plan.At]&&sent==presses;
                else{stops&=stopped;untouched&=sent==fault;}
                if(fault>=0&&plan!=plans[0])break;
            }
        }
        Check(exact,"a slip always leaves exactly the text that was there before it");
        Check(stops&&untouched,"an unexpected field value stops the correction without another key");

        int keys=0;bool refused=false;
        try{await plans[0].Play(Hand(3),line,()=>Task.FromResult<string?>(keys==1?"changed by the page":line[..plans[0].At]),
            (_,_)=>{keys++;return Task.CompletedTask;},Task.Delay).WaitAsync(TimeSpan.FromSeconds(4));}
        catch(Handoff){refused=true;}
        Check(refused&&keys==1,"a field that stays different hands the task back with nothing erased");

        var home=new Point(500,400);
        var area=new Rectangle(100,100,1000,700);
        bool inside=true,small=true,honest=true;
        int moved=0;
        for(int seed=0;seed<60;seed++){
            var cursor=home;int waits=0;
            IdleHand? idle=null;
            var links=new Rectangle(540,300,200,300);
            idle=new(home,area,()=>cursor,p=>{
                if(Math.Abs(p.X-cursor.X)>25||Math.Abs(p.Y-cursor.Y)>25)small=false;
                cursor=p;return true;
            },p=>Task.FromResult(!links.Contains(p)),seed,(_,_)=>{if(++waits>400)idle!.Stop();return Task.CompletedTask;});
            await idle.Run();
            inside&=area.Contains(cursor)&&!links.Contains(idle.Position)||waits>400;
            honest&=idle.Position==cursor;
            moved+=idle.Moves;
        }
        Check(moved>120&&small&&inside,$"a resting hand drifts in small steps on the page ({moved} drifts)");
        Check(honest,"its last position is always known");
        var spot=home;int sets=0;
        var held=new IdleHand(home,area,()=>spot,p=>{spot=p;sets++;return true;},_=>Task.FromResult(false),4,(_,_)=>Task.CompletedTask);
        await held.Run();
        Check(sets==0&&held.Position==home,"no drift while resting on a link or button");
        IdleHand? taken=null;sets=0;spot=home;
        taken=new(home,area,()=>spot,p=>{spot=p;if(++sets==5)spot=new(900,700);return true;},_=>Task.FromResult(true),4,(_,_)=>Task.CompletedTask);
        await taken.Run();
        Check(sets==5&&taken.Position!=spot,"a touched mouse is never pulled back, and the task still notices it");
        var late=new IdleHand(home,area,()=>home,_=>throw new Exception("moved after stop"),_=>Task.FromResult(true),4,(_,_)=>Task.CompletedTask);
        Check(late.Stop()==home,"stop reports the resting point");
        await late.Run();
    }
}
