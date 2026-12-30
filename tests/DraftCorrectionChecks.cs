using DeskPilot;
using static Checks;
using Range=DeskPilot.Desktop.WordRange;

static class DraftCorrectionChecks{
    const string Text="We checked the sample and matched the label.";
    static KeyStroke? Map(char c){
        if(c==' ')return new(32,57,false,[]);
        if(c=='.')return new(190,52,false,[]);
        int n="qwertyuiopasdfghjklzxcvbnm".IndexOf(c);
        if(n<0)return null;
        return new((ushort)char.ToUpperInvariant(c),(ushort)(n<10?16+n:n<19?30+n-10:44+n-19),false,[]);
    }
    static HumanInput Hand(int seed){
        var state=new SessionBehavior(seed);
        state.Begin("Type this exactly in the document",false);
        return state.Hands;
    }
    public static async Task Run(){
        var notepad=new AppSpec("Notepad",LocalEditor:true);
        var doc=new Desktop.Field(true,false,true,false,8,new(20,20,180,80),"sample",false){WritableDocument=true};
        Check(DraftCorrection.Document(notepad,doc,"RichEditD2DPT")&&
            DraftCorrection.Document(new("Word",LocalEditor:true),doc,"_WwG")&&
            DraftCorrection.Permitted("Type this paragraph exactly."),"real verified native drafts can include exact text");
        foreach(var app in new AppSpec?[]{null,new("Notepad"),new("Chrome",IsBrowser:true),new("Excel",LocalEditor:true),new("Word",LocalEditor:true)})
            Check(!DraftCorrection.Document(app,doc,"RichEditD2DPT"),"unrelated application or class cannot add a letter");
        foreach(var field in new[]{doc with{Sensitive=true},doc with{Edit=false},doc with{Address=true},doc with{Link=true},
            doc with{Button=true},doc with{RuntimeId=""},doc with{WritableDocument=false}})
            Check(!DraftCorrection.Document(notepad,field,"RichEditD2DPT"),"guard rejects unsuitable draft field");
        foreach(var goal in new[]{"Type this password","Minha senha","my pass phrase","pass-word","minha palavra-passe","enter your pwd","OTP","mi contraseña","enter a recovery passphrase","log in","Type without any errors","No mistakes",
            "sem erros","Copy the URL","Type the private key","Enter command","publish the note","write this and save"})
            Check(!DraftCorrection.Permitted(goal),"excluded request "+goal);
        var h=Hand(22);
        foreach(var literal in new[]{"","abcd",Text+" 91","https://example.org/book","this contains a matching domain.org",
            "Use this password to access the account","this text\nleaves the active line","=SUM(12,45)","simple words ending with @characters"}){
            Check(Enumerable.Range(0,90).All(_=>DraftCorrection.Choose(h,literal,Map)==null),"unsuitable text is never changed");
        }
        Check(DraftCorrection.Choose(null,Text,Map)==null&&Enumerable.Range(0,60).All(_=>DraftCorrection.Choose(h,Text,_=>null)==null),
            "no corrections in Robot or an unsupported layout");
        var draws=Enumerable.Range(1,1000).Select(seed=>DraftCorrection.Choose(Hand(seed),Text,Map)).ToArray();
        var chosen=draws.OfType<DraftCorrection>().ToArray();
        Check(chosen.Length is >70 and <210&&chosen.Any(t=>t.Deferred)&&chosen.Any(t=>!t.Deferred),
            "occasional immediate and delayed corrections, with mostly clean entries");
        Check(chosen.All(t=>Math.Abs(t.Extra.Scan-Map(Text[t.At])!.Scan)==1&&t.Extra.Held.Length==0&&
            t.Letter!=Text[t.At]&&t.Tail.Length<=7),"physical neighbors only with bounded non-modifier suffix");
        foreach(bool late in new[]{false,true}){
            var plan=chosen.First(t=>t.Deferred==late);
            int steps=2+3*plan.Tail.Length;
            foreach(string fault in new[]{"none","selection","other","content","focus","cancel","late","missing","late-change","late-cancel"}){
                bool valid=true;
                bool stale=fault is "late" or "missing" or "late-change" or "late-cancel";
                for(int where=stale?1:0;where<=(fault=="none"?0:steps);where++){
                    var initial=new Range("prefix "+Text[..plan.At],""," suffix","\r");
                    var current=initial;
                    var previous=initial;
                    int samples=0;
                    using var stop=new CancellationTokenSource();
                    int sent=0,erased=0;
                    bool stopped=false;
                    Task<Range?> Read(){
                        if(sent==where&&stale){
                            samples++;
                            if(samples==1||fault=="missing"){
                                if(fault=="late-cancel")stop.Cancel();
                                return Task.FromResult<Range?>(previous);
                            }
                            if(fault=="late-change")return Task.FromResult<Range?>(current with{Right="unexpected"});
                        }
                        if(sent==where&&fault=="cancel")stop.Cancel();
                        return Task.FromResult<Range?>(sent!=where?current:fault switch{
                            "selection"=>current with{Selected="changed"},
                            "other"=>current with{ValueTail=""},
                            "content"=>current with{Right=current.Right+"!"},
                            "focus"=>null,_=>current});
                    }
                    Task Send(DraftCorrection.Step action){
                        previous=current;
                        sent++;
                        if(action.Gesture==DraftCorrection.Gesture.Erase){
                            if(!current.Left.EndsWith(plan.Letter))valid=false;
                            erased++;
                        }
                        current=action.Gesture switch{
                            DraftCorrection.Gesture.Letter=>current with{Left=current.Left+action.Character},
                            DraftCorrection.Gesture.Left=>current with{Left=current.Left[..^1],Right=current.Left[^1]+current.Right},
                            DraftCorrection.Gesture.Right=>current with{Left=current.Left+current.Right[0],Right=current.Right[1..]},
                            _=>current with{Left=current.Left[..^1]}};
                        return Task.CompletedTask;
                    }
                    try{await plan.Run(h,Text,initial,Read,Send,_=>Task.CompletedTask,stop.Token);}
                    catch(Handoff){stopped=true;}
                    catch(OperationCanceledException)when(stop.IsCancellationRequested){stopped=true;}
                    if(stale)valid&=fault switch{
                        "missing"=>samples is >=1 and <=4,
                        "late-cancel"=>samples==1,_=>samples==2};
                    valid&=fault is "none" or "late"?!stopped&&erased==1&&sent==steps&&current==(initial with{Left=late?"prefix "+Text:initial.Left}):
                        stopped&&sent==where;
                }
                Check(valid,$"correct and stop at each interruption boundary, late={late}, {fault}");
            }
        }
        var controller=new Desktop(default,Pace.Humanized,h);
        var owner=new WindowContext(1,1,1,1,null);
        Desktop.WriteLimit? interrupted=null;
        using(var write=controller.TrackWrite(owner,new("type",Text),v=>interrupted=v)!){
            write.Arm(doc with{PlainEdit=true},true,Text,0,null);
            write.BeginCorrection();
            write.Sent([new(){Kind=1,Key=65}]);
        }
        Check(interrupted is {Editor:null,Sent:0,Command:null}&&!interrupted.Applies(owner,null),
            "interrupted correction cannot authorize resume or replay");
    }
}
