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
    internal static async Task SettleClick(WindowContext original,Point pointer,long sentAt,bool link,CancellationToken stop){
        var last=original;
        long stable=sentAt;
        while(Environment.TickCount64-sentAt<1950){
            stop.ThrowIfCancellationRequested();
            if(Cursor.Position!=pointer)throw new InteractionChangedException("Click interrupted.");
            var current=Desktop.Refresh(original);
            long now=Environment.TickCount64;
            if(current!=last){stable=now;last=current;}
            if(now-stable>=(current==original?(link?1100:300):270))return;
            await Task.Delay(40,stop);
        }
    }
    internal static int Delay(VisualAction a,Pace pace,bool consecutive){
        if(a.Op=="paste")return 440;
        if(a.Op=="key"&&string.Equals(a.Value,"ctrl+t",StringComparison.OrdinalIgnoreCase))return 290;
        if(pace==Pace.Detailed)return 245;
        if(consecutive)return 42;
        if(a.Op=="type")return pace==Pace.Humanized?0:45;
        if(a.Op=="key"&&!a.Boundary)return 55;
        return pace==Pace.Quick?65:90;
    }
    internal static int WheelMinimum(Pace pace)=>pace switch{
        Pace.Quick=>75,Pace.Balanced=>95,Pace.Humanized=>160,_=>430
    };
    internal static async Task Wheel(Pace pace,long start,VideoFeed? feed,CancellationToken stop){
        await Task.Delay(WheelMinimum(pace),stop);
        while(Environment.TickCount64-start<300&&feed?.RecentMotion(start,55)==true)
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
    internal static bool FragmentBefore(VisualAction[] batch,int index)=>index>0&&index<batch.Length&&
        AddressCommit(batch[index-1],batch[index])&&Uri.TryCreate(batch[index-1].Value,UriKind.Absolute,out var url)&&
        url.Scheme is ("http" or "https")&&url.Fragment.Length>1;
    internal static async Task NavigationReady(WindowContext original,Point pointer,long sentAt,CancellationToken stop){
        WindowContext? last=null;
        long stable=0;
        while(Environment.TickCount64-sentAt<1930){
            stop.ThrowIfCancellationRequested();
            if(!Desktop.InFront(original.Window)||Cursor.Position!=pointer)
                throw new InteractionChangedException("Navigation interrupted. Check the active window.");
            var current=Desktop.Refresh(original);
            long now=Environment.TickCount64;
            if(last!=current){last=current;stable=now;}
            // For same-title navigations use a bounded grace period, then take a real observation.
            if(now-stable>=250&&now-sentAt>=(current==original?1200:560))return;
            await Task.Delay(45,stop);
        }
    }
}
