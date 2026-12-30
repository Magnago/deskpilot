using System.Diagnostics;
using Range=DeskPilot.Desktop.WordRange;
namespace DeskPilot;

// A single optional extra letter in ordinary document prose. The requested
// literal, receipts, final position and all ordinary entry checks stay exact.
internal sealed record DraftCorrection(int At,KeyStroke Extra,char Letter,KeyStroke[] Tail){
    internal bool Deferred=>Tail.Length>0;
    internal static bool Permitted(string request)=>!InputRules.Sensitive(request)&&
        !InputRules.Has(request,@"pass[\s_-]*(?:words?|phrases?|codes?)|p(?:ass)?wds?|otp|one[\s-]*time (?:codes?|passwords?)|palavras?[\s-]+passe|contraseñas?|pin|keys?|tokens?|secrets?|credentials?|commands?|urls?|login|terminal|shell|script|code|codes|senha[s]?|código[s]?|chaves?|segredo[s]?|comandos?|without (?:any )?(?:errors?|mistakes?|typos?|corrections?)|no (?:errors?|mistakes?|typos?|corrections?)|sem (?:erros?|correç(?:ão|ões))");
    internal static bool Document(AppSpec? app,Desktop.Field field,string focusClass)=>
        app is {LocalEditor:true,IsBrowser:false,Name:"Notepad" or "Word"}&&
        field is {Edit:true,Address:false,Link:false,Sensitive:false,Button:false,RuntimeId.Length:>0}&&
        !field.RuntimeId.StartsWith("window:",StringComparison.Ordinal)&&
        (app.Name=="Word"?field.WritableDocument&&focusClass=="_WwG":
         (field.WritableDocument||field.PlainEdit&&field.Multiline)&&
         focusClass is "RichEditD2DPT" or "RICHEDIT50W" or "Edit");
    internal static DraftCorrection? Choose(HumanInput? hand,string value,Func<char,KeyStroke?> map){
        if(hand?.Behavior is not {Cause:RecoveryCause.None,Rethink:false}||
           value.Length is <24 or >600||!Permitted(value)||
           !value.All(c=>char.IsLetter(c)||c is ' ' or '.' or ',' or '\'' or '!' or '?')||
           value.Split(' ',StringSplitOptions.RemoveEmptyEntries).Length<4||
           value.Contains("  ")||System.Text.RegularExpressions.Regex.IsMatch(value,@"\p{L}\.\p{L}")||
           hand.Between(1,1000)>Math.Min(350,value.Length*3))return null;
        // A short look back from the end is possible only for simple, mapped
        // suffixes. Prefer internal letters rather than word boundaries.
        var choices=Enumerable.Range(4,value.Length-5).Where(i=>
            char.IsAsciiLetterLower(value[i-1])&&char.IsAsciiLetterLower(value[i])&&
            char.IsAsciiLetterLower(value[i+1])).ToArray();
        if(choices.Length==0)return null;
        var late=choices.Where(i=>value.Length-i<=7&&value[i..].All(c=>char.IsAsciiLetterLower(c)||c is ' ' or '.' or ',')&&
            value[i..].All(c=>map(c) is {Held.Length:0,Extended:false})).ToArray();
        bool deferred=late.Length>0&&hand.Between(0,1)==1;
        var pool=deferred?late:choices;
        int at=pool[hand.Between(0,pool.Length-1)];
        if(map(value[at]) is not {Held.Length:0,Extended:false} next||
            KeyCoordination.Place(next.Scan) is not {} place)return null;
        // Use a physical neighbor on the current layout, never a modifier,
        // dead key, control sequence or a guessed US key.
        var nearby="abcdefghijklmnopqrstuvwxyz".Where(c=>c!=value[at]&&
            map(c) is {Held.Length:0,Extended:false} key&&
            Math.Abs(key.Scan-next.Scan)==1&&KeyCoordination.Place(key.Scan)?.Row==place.Row).ToArray();
        if(nearby.Length==0)return null;
        char extra=nearby[hand.Between(0,nearby.Length-1)];
        return new(at,map(extra)!,extra,deferred?value[at..].Select(c=>map(c)!).ToArray():[]);
    }

    internal enum Gesture{Letter,Left,Erase,Right}
    internal readonly record struct Step(Gesture Gesture,KeyStroke? Key,char Character,int Hold);
    // The field must agree at every intermediate caret position, including
    // immediately before Backspace. A changed view never authorizes cleanup.
    internal async Task Run(HumanInput hand,string value,Range initial,Func<Task<Range?>> read,
        Func<Step,Task> press,Func<int,Task> pause,CancellationToken stop){
        if(initial.Selected!=""||!initial.Left.EndsWith(value[..At],StringComparison.Ordinal)||
           Deferred&&At+Tail.Length!=value.Length)throw new Handoff("Draft position changed. Inspect the document.");
        var expected=initial;
        Range? previous=null;
        async Task Check(){
            // A provider can still show the last verified caret after key-up.
            // Only re-read that exact snapshot. Never reissue the key.
            long start=Stopwatch.GetTimestamp();
            for(int retry=0;retry<=3;retry++){
                stop.ThrowIfCancellationRequested();
                if(retry>0&&Stopwatch.GetElapsedTime(start).TotalMilliseconds>=180)break;
                var observed=await read();
                stop.ThrowIfCancellationRequested();
                if(observed==expected)return;
                if(previous==null||observed!=previous||retry==3||
                   Stopwatch.GetElapsedTime(start).TotalMilliseconds>=180)break;
                await Task.Delay(12<<retry,stop);
            }
            throw new Handoff("Draft changed. Inspect the partial text before continuing.");
        }
        int tempo=Deferred?hand.Between(76,104):0;
        async Task Apply(Gesture gesture,Range after,KeyStroke? key=null,char character='\0',int tailIndex=-1){
            await Check();
            int hold,gap;
            if(gesture is Gesture.Left or Gesture.Right){
                // A run of navigation taps uses one tempo with small variations.
                // Keep separate presses to avoid key repeat and crossing either edge.
                bool first=gesture==Gesture.Left?expected.Right==initial.Right:expected.Left==initial.Left;
                gap=tempo+hand.Between(-12,15)+(first?hand.Between(12,32):0);
                hold=hand.CharacterHold(gap);
            }else if(tailIndex>=0&&tailIndex+1<Tail.Length){
                var next=Tail[tailIndex+1];
                gap=hand.CharacterGap(value,At+tailIndex+1,false,key,next,true);
                hold=hand.EntryHold(value,gap,key,next,true,false);
            }else{
                hold=gesture==Gesture.Letter?hand.KeyHold():hand.Between(45,94);
                gap=hold+hand.Between(17,68);
            }
            long down=Stopwatch.GetTimestamp();
            await press(new(gesture,key,character,hold));
            previous=expected;
            expected=after;
            await pause(Math.Max(12,gap-(int)Stopwatch.GetElapsedTime(down).TotalMilliseconds));
        }
        await Apply(Gesture.Letter,initial with{Left=initial.Left+Letter},Extra,Letter);
        for(int i=0;i<Tail.Length;i++)
            await Apply(Gesture.Letter,expected with{Left=expected.Left+value[At+i]},Tail[i],value[At+i],i);
        await pause(Deferred?hand.Between(260,580):hand.Between(85,195));
        for(int i=0;i<Tail.Length;i++)
            await Apply(Gesture.Left,expected with{Left=expected.Left[..^1],Right=expected.Left[^1]+expected.Right});
        if(expected.Left!=initial.Left+Letter||expected.Right!=value.Substring(At,Tail.Length)+initial.Right)
            throw new Handoff("Draft correction no longer matches the intended insertion.");
        await Apply(Gesture.Erase,expected with{Left=initial.Left});
        for(int i=0;i<Tail.Length;i++)
            await Apply(Gesture.Right,expected with{Left=expected.Left+expected.Right[0],Right=expected.Right[1..]});
        await Check();
        if(expected!=(initial with{Left=initial.Left+value.Substring(At,Tail.Length)}))
            throw new Handoff("Draft could not be verified.");
    }
}

internal sealed partial class Desktop{
    internal bool AllowDraftCorrections{get;init;}
    async Task CorrectDraft(DraftCorrection plan,string value,WindowContext owner,Field field,nint focus,
        Point pointer,nint layout,InlineInsertion? inline){
        const string changed="Correction interrupted. Inspect the draft before continuing.";
        void GuardDraft(){
            stop.ThrowIfCancellationRequested();
            Guard(owner.Window);
            RequireStill(pointer,Cursor.Position);
            if(!owner.Valid||!owner.Alive||KeyFocus(owner.Window)!=focus||Hidden.Length!=0||
               KeyLayout.Of(focus)!=layout||KeyLayout.CapsLock||AccessGate.Stuck(owner.Pid))
                throw new Handoff(changed);
        }
        async Task<WordRange?> Read(){
            GuardDraft();
            var current=await Target(owner);
            if(current.RuntimeId!=field.RuntimeId||current.Area!=field.Area||
               !DraftCorrection.Document(owner.App,current,ClassOf(focus)))throw new Handoff(changed);
            GuardDraft();
            var result=await Task.Run(()=>ReadSelection(field.RuntimeId,true),stop)
                .WaitAsync(TimeSpan.FromMilliseconds(500),stop);
            GuardDraft();
            return result;
        }
        async Task PressDraft(DraftCorrection.Step step){
            ushort vk=step.Gesture switch{
                DraftCorrection.Gesture.Left=>37,DraftCorrection.Gesture.Right=>39,
                DraftCorrection.Gesture.Erase=>8,_=>step.Key!.Key};
            bool extended=vk is 37 or 39;
            ushort scan=step.Key?.Scan??KeyLayout.ScanOf(vk,layout);
            if(scan==0||GetAsyncKeyState(vk)<0)throw new Handoff(changed);
            GuardDraft();
            try{
                Send(KeyEvent(vk,scan,extended));
                await Task.Delay(step.Hold,stop);
            }finally{Send(KeyEvent(vk,scan,extended,up:true));}
        }
        try{
            var initial=await Read();
            if(initial==null||initial.Selected.Length!=0||
                (inline==null?initial.Left!=value[..plan.At]||initial.Right!="":
                 inline.Check(field.RuntimeId,initial,value,plan.At)!=EntryStatus.Present))
                throw new Handoff(changed);
            long start=InteractionTiming.Now;
            attempt?.BeginCorrection();
            await plan.Run(human!,value,initial,Read,PressDraft,ms=>Task.Delay(ms,stop),stop);
            GuardDraft();
            attempt?.FinishCorrection(plan.Tail.Length);
            Characters+=plan.Tail.Length;
            Metrics.Record(plan.Deferred?"draft-review":"draft-backspace",start);
        }catch(Exception e)when(e is Reobserve or TimeoutException){
            throw new Handoff(changed);
        }
    }
}
