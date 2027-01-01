using System.Diagnostics;
using System.Text.RegularExpressions;
using System.Windows.Automation;
namespace DeskPilot;

// A neighboring key pressed by mistake in an ordinary web field, noticed at once or
// a few letters later, erased and typed again. Human only. The field must be one that
// started empty and can be read back exactly. Every press and every Backspace waits
// until the field holds exactly the expected text, so nothing else can be erased.
internal sealed record BrowserSlip(int At,KeyStroke Wrong,char Letter,KeyStroke[] Run){
    internal static bool Permitted(string request)=>
        DraftCorrection.Permitted(Regex.Replace(request,@"(?i)\b(?:postal|post|zip|area)[\s-]*codes?\b","address"));
    // Names, notes and short phrases. A word that mixes letters and digits is a code.
    internal static bool Ordinary(string value)=>value.Length is >=4 and <=600&&
        value.All(c=>char.IsLetterOrDigit(c)||c is ' ' or '.' or ',' or '\'' or '!' or '?')&&
        !value.Contains("  ")&&!Regex.IsMatch(value,@"\p{L}\d|\d\p{L}|\p{L}\.\p{L}|^\d+$");
    // The next slip from a position in the text, or null. The distance to it is drawn
    // at random and carries over from field to field, so there is no rhythm to notice.
    internal static BrowserSlip? Choose(HumanInput? hand,string value,Func<char,KeyStroke?> map,int from=0){
        if(hand?.Behavior is not {Cause:RecoveryCause.None,Rethink:false,Careful:false}||
           !DraftCorrection.Permitted(value)||!Ordinary(value))return null;
        bool Simple(char c)=>(char.IsAsciiLetterLower(c)||c==' ')&&map(c) is {Held.Length:0,Extended:false};
        for(int at=from;at<value.Length;at++){
            if(!char.IsLetter(value[at])||!hand.SlipDue())continue;
            // Never longer than the requested text: a field may limit its length.
            if(at==0||at>value.Length-2||!char.IsLetter(value[at-1])||!char.IsAsciiLetterLower(value[at])||!Simple(value[at]))continue;
            var next=map(value[at])!;
            if(KeyCoordination.Place(next.Scan) is not {} place)continue;
            var nearby="abcdefghijklmnopqrstuvwxyz".Where(c=>c!=value[at]&&map(c) is {Held.Length:0,Extended:false} key&&
                Math.Abs(key.Scan-next.Scan)==1&&KeyCoordination.Place(key.Scan)?.Row==place.Row).ToArray();
            if(nearby.Length==0)continue;
            char wrong=nearby[hand.Between(0,nearby.Length-1)];
            int roll=hand.Between(1,100),wanted=roll<=35?0:roll<=70?1:roll<=90?2:3,run=0;
            while(run<wanted&&at+2+run<=value.Length-1&&Simple(value[at+1+run]))run++;
            hand.Slipped();
            return new(at,map(wrong)!,wrong,[..Enumerable.Range(at+1,run).Select(i=>map(value[i])!)]);
        }
        return null;
    }
    internal async Task Play(HumanInput hand,string value,Func<Task<string?>> read,
        Func<KeyStroke?,int,Task> press,Func<int,Task> pause){
        string expected=value[..At];
        async Task Expect(){
            long start=Stopwatch.GetTimestamp();
            while(true){
                if(await read()==expected)return;
                if(Stopwatch.GetElapsedTime(start).TotalMilliseconds>700)
                    throw new Handoff("The field changed while a typing slip was corrected. Inspect the text before continuing.");
                await pause(15);
            }
        }
        async Task Type(KeyStroke key,char c,int gap){
            int hold=hand.CharacterHold(gap);
            await press(key,hold);expected+=c;
            await pause(Math.Max(12,gap-hold));
            await Expect();
        }
        await Expect();
        await Type(Wrong,Letter,hand.Between(95,190));
        for(int i=0;i<Run.Length;i++)await Type(Run[i],value[At+1+i],hand.CharacterGap(value,At+1+i));
        // The eyes catch it, then the little finger goes for Backspace.
        await pause(hand.Between(190,Run.Length>1?620:430));
        for(int i=Run.Length;i>=0;i--){
            int hold=hand.Between(45,85);
            await press(null,hold);expected=expected[..^1];
            await pause(hand.Between(55,120));
            await Expect();
        }
        await pause(hand.Between(70,230));
    }
}

internal sealed partial class Desktop{
    internal bool AllowBrowserSlips{get;init;}
    // Exact value of the focused plain text field. Null for lists that complete words.
    static string? PlainValue(string id){
        try{
            var node=FocusedEditor(false);
            return node!=null&&string.Join(".",node.GetRuntimeId()??[])==id&&node.Current.IsEnabled&&!node.Current.IsPassword&&
                node.Current.ControlType==ControlType.Edit&&node.TryGetCurrentPattern(ValuePattern.Pattern,out var raw)&&
                raw is ValuePattern value?value.Current.Value:null;
        }catch(Exception e)when(e is InvalidOperationException or ElementNotAvailableException or System.Runtime.InteropServices.COMException){return null;}
    }
    async Task<bool> PlaySlip(BrowserSlip slip,string value,string id,nint layout,Action ready){
        void Check(){
            stop.ThrowIfCancellationRequested();
            ready();
            if(Hidden.Length!=0||KeyLayout.CapsLock)throw new Handoff("Typing was interrupted. Inspect the text before continuing.");
        }
        async Task<string?> Read(){
            Check();
            var text=await Task.Run(()=>PlainValue(id),stop).WaitAsync(TimeSpan.FromMilliseconds(600),stop);
            Check();
            return text;
        }
        async Task Press(KeyStroke? key,int hold){
            ushort vk=key?.Key??8,scan=key?.Scan??KeyLayout.ScanOf(8,layout);
            if(scan==0||GetAsyncKeyState(vk)<0)throw new Handoff("A key is held. Inspect the text before continuing.");
            Check();
            try{Send(KeyEvent(vk,scan,false));await Task.Delay(hold,stop);}
            finally{Send(KeyEvent(vk,scan,false,up:true));}
        }
        try{
            // A search list or a page that rewrites its own field gets clean typing.
            if(await Read()!=value[..slip.At])return false;
            long start=InteractionTiming.Now;
            attempt?.BeginCorrection();
            await slip.Play(human!,value,Read,Press,ms=>Task.Delay(ms,stop));
            attempt?.FinishCorrection(0);
            Metrics.Record("slip",start);
            return true;
        }catch(TimeoutException){
            throw new Handoff("The field stopped responding while a typing slip was corrected. Inspect the text.");
        }
    }
}
