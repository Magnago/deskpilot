namespace DeskPilot;

internal static class InputPacing
{
    internal static bool Navigation(VisualAction action)=>action.Op=="key"&&
        action.Value?.ToLowerInvariant() is "enter" or "alt+left" or "alt+right";
    internal static bool AddressCommit(VisualAction typed,VisualAction next)=>
        typed.Op=="type"&&next.Op=="key"&&string.Equals(next.Value,"enter",StringComparison.OrdinalIgnoreCase);
    internal static bool PublicAddress(string value)=>InputRules.Literal(value)&&
        value.StartsWith("https://",StringComparison.OrdinalIgnoreCase)&&
        !value.Any(char.IsWhiteSpace)&&!value.Contains('\\')&&
        Uri.TryCreate(value,UriKind.Absolute,out var address)&&address.Scheme=="https"&&
        address.UserInfo.Length==0&&address.IsDefaultPort&&address.HostNameType==UriHostNameType.Dns&&
        address.Host.Contains('.')&&!address.IsLoopback&&!address.Host.EndsWith(".local",StringComparison.OrdinalIgnoreCase);
    internal static bool LaunchAddress(VisualAction[] batch)=>batch is [
        {Op:"open"}, {Op:"key",Value:"ctrl+l"}, {Op:"type",Value:{} value}, {Op:"key",Value:"enter"}]
        &&Uri.TryCreate(value,UriKind.Absolute,out var address)&&address.Scheme=="https"&&
        address.UserInfo.Length==0&&address.HostNameType==UriHostNameType.Dns;
    internal static bool AddressSequence(VisualAction[] actions,int index)=>
        index>=0&&index+2<actions.Length&&actions[index] is {Op:"key",Value:"ctrl+l"}&&
        AddressCommit(actions[index+1],actions[index+2]);
    internal static bool ReadNext(bool requested,bool eligible,bool observeOnly,bool permitScreen,
        bool fresh,bool fragment,int executed)=>requested&&eligible&&!observeOnly&&permitScreen&&fresh&&
        !fragment&&executed<RecoveryBudget.Actions;
    // The title may switch from the URL to the final caption in several stages.
    // Never issue input here. Refresh rejects a different foreground window.
    internal static async Task SettleClick(WindowContext original,Point pointer,long sentAt,bool link,CancellationToken stop,VideoFeed? feed=null){
        var last=original;
        long stable=sentAt;
        while(Environment.TickCount64-sentAt<1950){
            stop.ThrowIfCancellationRequested();
            if(SharedMouse.At!=pointer)throw new OperatorIntervention("Click interrupted.");
            var current=Desktop.Refresh(original);
            long now=Environment.TickCount64;
            if(current!=last){stable=now;last=current;}
            if(now-stable>=(current==original?(link?1100:300):270))return;
            // A link within the same page keeps its title. Go on once the picture has changed and settled.
            if(current==original&&now-sentAt>=350&&feed?.Settled(sentAt,250)==true)return;
            await Task.Delay(40,stop);
        }
    }
    internal static int Delay(VisualAction a,Pace pace,bool consecutive){
        if(pace==Pace.Robot)return 0;
        // The current paste path observes the rendered result directly.
        if(a.Op=="paste")return pace==Pace.Humanized?0:440;
        if(a.Op=="key"&&string.Equals(a.Value,"ctrl+t",StringComparison.OrdinalIgnoreCase))return 290;
        if(pace==Pace.Detailed)return 245;
        if(consecutive)return 42;
        if(a.Op=="type")return pace==Pace.Humanized?0:45;
        if(a.Op=="key"&&!a.Boundary)return 55;
        return pace==Pace.Quick?65:90;
    }
    // A hand can settle while Windows paints the result. Charge only the
    // remainder of the intended pause, never two independent waits.
    internal static int Remaining(int minimum,int humanMs,long elapsed)=>
        (int)Math.Max(0,Math.Max(minimum,humanMs)-Math.Max(0,elapsed));
    // Only the time already spent resting on this verified target belongs
    // to the glance. Never overlap the final identity check or button hold.
    internal static (int Wait,int Overlap) ClickPause(HumanInput? hand,long? arrived,long now){
        if(hand==null)return (0,0);
        int desired=hand.BeforeClick();
        int wait=Remaining(0,desired,arrived.HasValue?now-arrived.Value:0);
        return (wait,desired-wait);
    }
    // A click or editing shortcut and the next literal belong to the same
    // planned gesture. Orientation can start at release, while Windows focuses
    // the field. Never carry timing credit across plans or observation steps.
    internal static long? EntryStart(VisualAction previous,VisualAction? next,long released,VisualAction? following=null){
        if(previous.Boundary||previous.Op is not ("click" or "key"))return null;
        if(next?.Op=="type")return released;
        // A refocus click can precede a conditional End. Keep its release
        // provisionally. Sending the key replaces this with the key release.
        return previous.Op=="click"&&next?.Op=="key"&&
            string.Equals(next.Value,"end",StringComparison.OrdinalIgnoreCase)&&following?.Op=="type"?released:null;
    }
    // A literal supplied by the operator is known while the planner is
    // considering the focused field. Only timing credit, never permission.
    internal static int DirectLead(HumanInput? hand,string goal,VisualAction[] actions,int decisionMs){
        if(hand?.Behavior is not {Careful:false,Rethink:false} state||
            actions is not [{Op:"type",Value:{} literal}])return 0;
        // Only quoted, already formulated lookups. Reject inferred keywords,
        // multi-step plans and navigation. The editor is checked at dispatch.
        if(state.Intent==AttentionTask.Locate)
            return hand.QueryPhrase(literal,true)&&
                (goal.Contains($"'{literal}'",StringComparison.Ordinal)||
                 goal.Contains($"\"{literal}\"",StringComparison.Ordinal)||
                 goal.Contains($"“{literal}”",StringComparison.Ordinal))?Math.Max(0,decisionMs):0;
        if(state.Intent!=AttentionTask.Transcribe||literal.Length is <3 or >256||
            !literal.All(c=>c==' '||char.IsLetterOrDigit(c))||
            !literal.Any(char.IsLetter)||!goal.Contains(literal,StringComparison.Ordinal))return 0;
        return Math.Max(0,decisionMs);
    }
    internal static int DirectRemaining(int desired,int lead,bool plain)=>
        plain?PreparedTransition(desired,lead):desired;
    internal static int EntryRemaining(int desired,long? released,long now)=>
        Remaining(0,desired,released.HasValue?now-released.Value:0);
    // A short, already planned form value can be prepared while approaching
    // the field. Preserve the entire post-click transition and all readbacks.
    internal static bool RoutineForm(HumanInput? human,Desktop.FormEntry? form,string value)=>
        form is {ApproachMs:>0,BeforePress:null}&&form.Literal==value&&value.Length is >0 and <=16&&
        human?.Behavior is {Careful:false,Rethink:false,Priority:not WorkPriority.Precise,
            Intent:AttentionTask.Compare or AttentionTask.Locate or AttentionTask.Calculate or AttentionTask.Transcribe}&&
        value.All(char.IsAsciiLetterOrDigit);
    internal static int FormPreparation(HumanInput? human,Desktop.FormEntry? form,string value,long? released,int remaining)=>
        released.HasValue&&RoutineForm(human,form,value)?Math.Min(remaining,form!.ApproachMs):0;
    internal static int ReleaseAfterEntry(HumanInput human,int remaining,bool last,bool exact,
        Desktop.FormEntry? form,string value)=>
        last&&exact&&(RoutineForm(human,form,value)||human.QueryPhrase(value,exact))?0:human.ReleaseDelay(remaining,last,exact);
    // Preparation for a known suffix can start during a verified return
    // click. Keep a hand transition after release and all application waits.
    internal static int PreparedTransition(int natural,int credit)=>
        credit<=0?natural:Math.Min(natural,Math.Max(150,natural-credit));
    internal static Task Transition(Pace pace,HumanInput? human,VisualAction action,VisualAction? next,
        long sentAt,VideoFeed? feed,CancellationToken stop,int preparation=0)=>
        AfterDispatch(pace,human,action,next,sentAt,feed,stop,preparation,null);
    internal static async Task AfterDispatch(Pace pace,HumanInput? human,VisualAction action,VisualAction? next,
        long sentAt,VideoFeed? feed,CancellationToken stop,int preparation,EntryCheck? passiveEntry){
        stop.ThrowIfCancellationRequested();
        bool wheel=action.Op=="scroll";
        int natural=PreparedTransition(human?.AfterAction(action,next)??0,preparation);
        int minimum=wheel?WheelMinimum(pace):Delay(action,pace,action.Op=="click"&&next?.Op=="click");
        if(human!=null&&action.Boundary&&action.Op=="key")minimum=Math.Max(minimum,170);
        if(passiveEntry!=null&&pace==Pace.Humanized&&human!=null&&action.Op=="type"&&
           next==null&&minimum==0&&preparation==0&&action.Value==passiveEntry.Binding.Literal){
            passiveEntry.BeginTransition(sentAt,natural);
            return;
        }
        if(wheel)await Wheel(pace,sentAt,feed,stop);
        int remaining=Remaining(minimum,natural,Environment.TickCount64-sentAt);
        if(remaining>0)await Task.Delay(remaining,stop);
    }
    internal static int WheelMinimum(Pace pace)=>pace switch{
        Pace.Robot=>0,Pace.Quick=>75,Pace.Balanced=>95,Pace.Humanized=>160,_=>430
    };
    internal static async Task Wheel(Pace pace,long start,VideoFeed? feed,CancellationToken stop){
        await Task.Delay(WheelMinimum(pace),stop);
        if(feed==null)return;
        // Robot can finish dispatch before the compositor publishes even
        // the first wheel frame. Bound the observation, then rely on the
        // ordinary fresh-frame check. A timeout never confirms movement.
        if(pace==Pace.Robot){
            while(Environment.TickCount64-start<300&&!feed.Settled(start,75))
                await Task.Delay(16,stop);
        }else while(Environment.TickCount64-start<300&&feed.RecentMotion(start,55))
            await Task.Delay(16,stop);
    }
    // A newly committed document may briefly show a solid canvas plus
    // browser chrome. Wait once for content, never infer an action from it.
    internal static bool EmptyViewport(Frame frame){
        using var data=new MemoryStream(frame.Jpeg);
        using var bitmap=new Bitmap(data);
        int different=0,samples=0;
        var reference=bitmap.GetPixel(bitmap.Width/2,bitmap.Height/2);
        for(int y=bitmap.Height/4;y<bitmap.Height*9/10;y+=Math.Max(1,bitmap.Height/70))
            for(int x=bitmap.Width/9;x<bitmap.Width*8/9;x+=Math.Max(1,bitmap.Width/90)){
                var p=bitmap.GetPixel(x,y);
                samples++;
                if(Math.Abs(p.R-reference.R)+Math.Abs(p.G-reference.G)+Math.Abs(p.B-reference.B)>75)different++;
            }
        return samples>0&&different<samples*.009;
    }
    // A plain page with a heading and one line, such as a confirmation, is not an empty one.
    // Looks closely below the browser's own bars. A bare canvas has nothing there at all.
    internal static bool Sparse(Frame frame){
        using var data=new MemoryStream(frame.Jpeg);
        using var bitmap=new Bitmap(data);
        var reference=bitmap.GetPixel(bitmap.Width/2,bitmap.Height/2);
        int drawn=0;
        for(int y=bitmap.Height*18/100;y<bitmap.Height*95/100;y+=4)
            for(int x=bitmap.Width*3/100;x<bitmap.Width*95/100;x+=4){
                var p=bitmap.GetPixel(x,y);
                if(Math.Abs(p.R-reference.R)+Math.Abs(p.G-reference.G)+Math.Abs(p.B-reference.B)>90&&++drawn>=60)return true;
            }
        return false;
    }
    internal static bool FragmentBefore(VisualAction[] batch,int index)=>index>0&&index<batch.Length&&
        AddressCommit(batch[index-1],batch[index])&&Uri.TryCreate(batch[index-1].Value,UriKind.Absolute,out var url)&&
        url.Scheme is ("http" or "https")&&url.Fragment.Length>1;
    // A fast browser navigation can leave the old pixels in place. Inspect
    // actual frames until the host responds. This never authorizes a command.
    internal static async Task ObserveResponse(Desktop desktop,WindowContext owner,Frame before,Point pointer,CancellationToken stop){
        long until=Environment.TickCount64+1930;
        do{
            stop.ThrowIfCancellationRequested();
            if(!Desktop.InFront(owner.Window)||SharedMouse.At!=pointer)
                throw new InteractionChangedException("Navigation interrupted.");
            var current=Desktop.Refresh(owner);
            if(current!=owner||!before.SameWindow())return;
            var view=await desktop.Look(current,check:false);
            if(!Frame.Similar(before.Jpeg,view.Jpeg,maxChanged:.025))return;
            await Task.Yield();
        }while(Environment.TickCount64<until);
    }
    internal static async Task NavigationReady(WindowContext original,Point pointer,long sentAt,CancellationToken stop,VideoFeed? feed=null){
        WindowContext? last=null;
        long stable=0;
        while(Environment.TickCount64-sentAt<1930){
            stop.ThrowIfCancellationRequested();
            if(!Desktop.InFront(original.Window)||SharedMouse.At!=pointer)
                throw new InteractionChangedException("Navigation interrupted. Check the active window.");
            var current=Desktop.Refresh(original);
            long now=Environment.TickCount64;
            if(last!=current){last=current;stable=now;}
            // For same-title navigations use a bounded grace period, then take a real observation.
            if(now-stable>=250&&now-sentAt>=(current==original?1200:560))return;
            if(current==original&&now-sentAt>=560&&feed?.Settled(sentAt,300)==true)return;
            await Task.Delay(45,stop);
        }
    }
}
