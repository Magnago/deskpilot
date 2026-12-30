namespace DeskPilot;

// Physical letter rows, taken from the active layout's scan codes.
// Thumbs, modifiers, composed text and non-letter rows keep the ordinary entry path.
internal static class KeyCoordination
{
    internal static (int Hand,int Finger,int Row)? Place(ushort scan){
        int row=scan switch{>=16 and <=25=>0,>=30 and <=38=>1,>=44 and <=50=>2,_=>-1};
        if(row<0)return null;
        int col=scan-(row==0?16:row==1?30:44);
        return col<5?(0,Math.Min(3,col),row):(1,Math.Min(3,9-col),row);
    }
    internal const int MinimumGap=55;
    internal static int Gap(double planned,ushort from,ushort to,SessionBehavior state)=>
        Gap(planned,from,to,state,false);
    internal static int Gap(double planned,ushort from,ushort to,SessionBehavior state,bool lookup)=>
        Gap(planned,from,to,state,lookup,false);
    internal static int Gap(double planned,ushort from,ushort to,SessionBehavior state,bool lookup,bool insertion){
        if(Place(from) is not {} a||Place(to) is not {} b)return (int)planned;
        double effort=a.Hand!=b.Hand?.90:a.Finger==b.Finger?1.19+.09*Math.Abs(a.Row-b.Row):1.04;
        if(state.Intent==AttentionTask.Compose)effort+=.09;
        bool fluent=insertion||!state.Careful&&(lookup||state.Intent is AttentionTask.Transcribe or AttentionTask.Compose);
        if(fluent&&a.Hand==b.Hand&&a.Finger!=b.Finger)
            effort+=.06*Math.Abs(a.Row-b.Row);
        double interval=planned*(effort+.025*state.Load);
        // Preserve relative timing of fast transitions. A hard clamp put whole
        // sequences on the same 55 ms boundary. The curve meets the ordinary
        // schedule with unit slope and approaches the same safe lower bound.
        const double width=16;
        if(fluent&&interval<MinimumGap+width)
            interval=MinimumGap+width*Math.Exp((interval-MinimumGap-width)/width);
        return Math.Clamp((int)Math.Round(interval),MinimumGap,500);
    }
    internal static bool CanOverlap(KeyStroke first,KeyStroke second,int gap,int hold,SessionBehavior state,bool recovered=false)=>
        (!state.Careful||recovered&&state.CanResumeRhythm)&&gap is >=MinimumGap and <=130&&hold+30>=gap&&Alternate(first,second);
    internal static bool Alternate(KeyStroke a,KeyStroke b)=>a.Held.Length==0&&b.Held.Length==0&&
        !a.Extended&&!b.Extended&&a.Key!=b.Key&&Place(a.Scan) is {} x&&Place(b.Scan) is {} y&&x.Hand!=y.Hand;

    internal readonly record struct Contact(KeyStroke Key,int Gap,int Hold,int Overlap);
    internal const int MaxRun=6;
    // Plan one short sequence. Overlap is the time that the previous key
    // remains held after this one arrives. No input has been sent here.
    internal static List<Contact>? Plan(HumanInput hand,string text,int start,KeyStroke first,KeyStroke second,
        int gap,int hold,Func<int,KeyStroke?> letterAt,bool exactField,bool recovered=false)=>
        PlanForField(hand,text,start,first,second,gap,hold,letterAt,exactField,recovered,null);

    internal static List<Contact>? PlanForField(HumanInput hand,string text,int start,KeyStroke first,KeyStroke second,
        int gap,int hold,Func<int,KeyStroke?> letterAt,bool exactField,bool recovered,Desktop.InlineInsertion? insertion){
        if(hand.Behavior is not {} state)return null;
        bool anchored=!exactField&&!recovered&&insertion?.Coordinated(text,start,state)==true;
        if(insertion!=null&&!anchored)return null;
        bool fluent=exactField&&!recovered&&!state.Careful&&
            (state.Intent is AttentionTask.Transcribe or AttentionTask.Compose||hand.QueryPhrase(text,exactField));
        bool Eligible(KeyStroke a,KeyStroke b){
            if(CanOverlap(a,b,gap,hold,state,recovered))return true;
            // At a confirmed insertion point, permit only one alternating pair.
            // Keep the session's original gaps, holds and cautious planning.
            if(anchored&&gap is >=MinimumGap and <=130&&hold+30>=gap&&Alternate(a,b))return true;
            // Short same-hand transitions require different fingers and a
            // small reach. Never extend this to a modifier or repeated key.
            return fluent&&gap is >=MinimumGap and <=105&&hold+22>=gap&&
                a.Key!=b.Key&&!a.Extended&&!b.Extended&&a.Held.Length==0&&b.Held.Length==0&&
                Place(a.Scan) is {} x&&Place(b.Scan) is {} y&&x.Hand==y.Hand&&
                x.Finger!=y.Finger&&Math.Abs(x.Row-y.Row)<=1;
        }
        if(!Eligible(first,second))return null;
        var sequence=new List<Contact>(MaxRun){new(first,gap,hold,0)};
        while(true){
            int at=start+sequence.Count;
            var next=at+1<text.Length&&char.IsAsciiLetterLower(text[at+1])&&
                letterAt(at+1) is {Held.Length:0,Extended:false} key?key:null;
            if(anchored&&hand.InsertionTiming(insertion,text,start,second,next,second:true) is {} timing){
                gap=timing.Gap;hold=timing.Hold;
            }else{
                gap=hand.CharacterGap(text,at+1,recovered,second,next,exactField);
                hold=hand.EntryHold(text,gap,second,next,exactField,recovered);
            }
            int overlap=Math.Min(hold/2,hand.Between(12,28));
            sequence.Add(new(second,gap,hold,overlap));
            if(!fluent||sequence.Count>=MaxRun||next==null||!Eligible(second,next))return sequence;
            second=next;
        }
    }
}

internal sealed partial class Desktop
{
    // Never hold three keys. Release the older contact before evaluating
    // the next prefix, even if focus, device feedback or timing changes.
    async Task Roll(List<KeyCoordination.Contact> sequence,Action ready,Func<int,Task> confirm){
        KeyStroke? previous=null,current=null;
        void Release(KeyStroke k)=>Send(KeyEvent(k.Key,k.Scan,false,true));
        try{
            for(int i=0;i<sequence.Count;i++){
                var contact=sequence[i];
                if(i>0)await confirm(i);
                ready();
                stop.ThrowIfCancellationRequested();
                current=contact.Key;
                Send(KeyEvent(current.Key,current.Scan,false));
                Characters++;
                if(previous!=null){
                    await Task.Delay(contact.Overlap,stop);
                    Release(previous);
                    previous=null;
                }
                // Only interior presses precede a held-key check. The final
                // contact keeps its full dwell and is released by finally.
                int wait=contact.Hold-contact.Overlap;
                if(i+1<sequence.Count){
                    wait=contact.Gap-contact.Overlap;
                    wait=entryTiming?.BeforeCheck(contact.Gap,wait)??wait;
                }
                await Task.Delay(wait,stop);
                previous=current;
                current=null;
            }
        }finally{
            try{if(previous!=null)Release(previous);}finally{if(current!=null)Release(current);}
        }
    }
}
