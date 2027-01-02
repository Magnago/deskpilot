using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace DeskPilot;

internal enum VideoMode { Hybrid, Sheet, Frames, Snapshots }

internal sealed record VideoSample(long Ms,Frame Full,Frame Small,bool Motion);

// These images are evidence only. The executor still works from the latest
// verified controls and the sharp reference, never a point on a contact sheet.
internal sealed record VisionPacket(string Kind,byte[][] Images,int Count,int SpanMs,bool NumberedOnly,int Held=0){
    public static VisionPacket Single(Frame current,string why)=>new(why,[current.Jpeg],1,0,false);
    public string? Changes{get;init;}
    public string Guide=>Kind switch{
        "sheet"=>"This single contact sheet contains a time series. Each numbered tile is a successive frame, five per row. Track changes WITHIN each tile relative to its left edge. Ignore blank tiles. Only the last occupied tile is current. Use live control IDs only for actions, never tile numbers or pixel positions.",
        "frames"=>"Chronological individual frames. Only the last frame is current. Use numbered live controls only. No pixel positions.",
        "motion"=>"Time series from oldest to newest. Earlier images show motion only. Only the final sharp image is current. Use numbered live controls only. No pixel positions. "+Changes,
        _=>"One current image."};
    // Coarse motion evidence in normalized view space. This is not object
    // identity or a pointer location. Suppress static and full repaints.
    internal static string? ChangeTrail(IEnumerable<Frame> frames){
        var points=new List<Point>();
        byte[]? previous=null;
        foreach(var frame in frames){
            using var data=new MemoryStream(frame.Jpeg);
            using var b=new Bitmap(data);
            if(b.Size!=new Size(240,144))return null;
            var pixels=b.LockBits(new Rectangle(Point.Empty,b.Size),ImageLockMode.ReadOnly,PixelFormat.Format24bppRgb);
            var current=new byte[240*144*3];
            try{
                if(pixels.Stride!=720)return null;
                Marshal.Copy(pixels.Scan0,current,0,current.Length);
            }finally{b.UnlockBits(pixels);}
            if(previous!=null){
                int n=0,xSum=0,ySum=0;
                for(int y=1;y<144;y+=2)for(int x=1;x<240;x+=2){
                    int p=y*720+x*3;
                    if(Math.Abs(current[p]-previous[p])+Math.Abs(current[p+1]-previous[p+1])+Math.Abs(current[p+2]-previous[p+2])<100)continue;
                    n++;xSum+=x;ySum+=y;
                }
                if(n is >45 and <3900)points.Add(new(xSum*100/(n*240),ySum*100/(n*144)));
            }
            previous=current;
        }
        if(points.Count<2)return null;
        int dx=points[^1].X-points[0].X,dy=points[^1].Y-points[0].Y;
        if(Math.Max(Math.Abs(dx),Math.Abs(dy))<5)return null;
        return "Centers of changing pixels (% from left, % from top), oldest first: "+
            string.Join(" -> ",points.Select(p=>$"({p.X},{p.Y})"))+". Approximate motion context only. Never use these numbers as input targets.";
    }
    internal static byte[] Grid(IReadOnlyList<Frame> frames,int columns,int rows){
        if(frames.Count<1||frames.Count>columns*rows||columns is <1 or >5||rows is <1 or >3)throw new ArgumentException("Invalid visual grid.");
        using var canvas=new Bitmap(columns*256,rows*144,PixelFormat.Format24bppRgb);
        using(var g=Graphics.FromImage(canvas)){
            g.Clear(Color.FromArgb(23,25,30));
            g.InterpolationMode=System.Drawing.Drawing2D.InterpolationMode.HighQualityBilinear;
            using var font=new Font("Segoe UI",10,FontStyle.Bold,GraphicsUnit.Pixel);
            for(int i=0;i<frames.Count;i++){
                using var data=new MemoryStream(frames[i].Jpeg);
                using var b=new Bitmap(data);
                var area=frames[i].Bounds;
                double k=Math.Min(254d/area.Width,142d/area.Height);
                int w=Math.Max(1,(int)(k*area.Width)),h=Math.Max(1,(int)(k*area.Height));
                int x=i%columns*256,y=i/columns*144;
                g.DrawImage(b,x+(256-w)/2,y+(144-h)/2,w,h);
                g.FillRectangle(Brushes.Black,x+1,y+1,20,14);
                g.DrawString((i+1).ToString("00"),font,Brushes.White,x+2,y+1);
            }
        }
        using var output=new MemoryStream();
        canvas.Save(output,ImageFormat.Jpeg);
        return output.ToArray();
    }
    public static VisionPacket Pack(VideoMode mode,IReadOnlyList<VideoSample> samples,Frame reference,Frame sharp,long now){
        
        bool Match(Frame f)=>f.Handle==reference.Handle&&f.Pid==reference.Pid&&f.Bounds==reference.Bounds;
        if(samples.Any(f=>!Match(f.Full)||!Match(f.Small))||sharp.Handle!=reference.Handle||sharp.Pid!=reference.Pid||
            !reference.Bounds.Contains(sharp.Bounds))throw new InvalidOperationException("Mixed capture targets.");
        if(samples.Count==0)return Single(sharp,"snapshot");
        var recent=samples.Where(s=>s.Ms<=now&&s.Ms>=now-2000).TakeLast(60).ToArray();
        if(recent.Length==0)return Single(sharp,"stale fallback");
        var latest=recent[^1];
        // A navigation, transient popup or DWM geometry disagreement must
        // never replace fresh evidence with an older view.
        if(!Frame.Similar(latest.Small.Jpeg,VideoFeed.Thumbnail(reference).Jpeg,maxChanged:now-latest.Ms>200?.035:.12))
            return Single(sharp,"layout fallback");
        if(mode==VideoMode.Hybrid){
            // Prefer spaced motion landmarks, including the state before
            // a transition. Adjacent thumbnails often look indistinguishable.
            var history=new List<VideoSample>();
            long limit=now-75;
            for(int i=recent.Length-2;i>=0&&history.Count<3;i--){
                if(!recent[i+1].Motion||recent[i].Ms>limit)continue;
                // Drop only an exact repeated neighbor. Preserve A -> B -> A transitions.
                var next=history.Count==0?latest:history[0];
                if(recent[i].Small.Jpeg.AsSpan().SequenceEqual(next.Small.Jpeg))continue;
                history.Insert(0,recent[i]);limit=recent[i].Ms-155;
            }
            if(history.Count==0)return Single(sharp,"sharp");
            return new("motion",[..history.Select(s=>s.Small.Jpeg),sharp.Jpeg],
                history.Count+1,(int)(now-history[0].Ms),true){
                Changes=ChangeTrail(history.Select(s=>s.Small).Append(latest.Small))};
        }
        // Resample the event-driven compositor on a 30 Hz timeline. In an
        // idle window a presentation stays on screen until superseded.
        // Do not invent history before the first actual frame. Account for
        // holds explicitly and pin the end to the fresh validated reference.
        var sequence=new List<Frame>();
        int selected=-1,held=0,span=0;
        for(int offset=14;offset>=1;offset--){
            int age=(int)Math.Round(offset*1000d/30);
            int index=Array.FindLastIndex(recent,s=>s.Ms<=now-age);
            if(index<0)continue;
            if(sequence.Count==0)span=age;
            if(index==selected)held++;
            sequence.Add(recent[index].Full);
            selected=index;
        }
        sequence.Add(reference);
        if(sequence.Count<2)return Single(sharp,"short fallback");
        return mode==VideoMode.Sheet?new("sheet",[Grid(sequence,5,3)],sequence.Count,span,true,held):
            new("frames",sequence.Select(f=>f.Jpeg).ToArray(),sequence.Count,span,true,held);
    }
}

// Owned by one stream scope. Only timestamps cross this boundary. A wake
// requests another full observation; it never establishes readiness.
internal sealed class MotionSignal
{
    readonly object gate=new();
    TaskCompletionSource? pending;
    long last=long.MinValue;
    bool closed;
    internal void Notify(long stamp){
        lock(gate){
            if(closed||stamp<=last)return;
            last=stamp;
            pending?.TrySetResult();
            pending=null;
        }
    }
    internal void Close(){
        lock(gate){
            closed=true;
            pending?.TrySetResult();
            pending=null;
        }
    }
    internal async Task<bool> Wait(long since,int horizon,CancellationToken stop){
        long until=Environment.TickCount64+horizon;
        while(true){
            stop.ThrowIfCancellationRequested();
            Task change;
            long left=until-Environment.TickCount64;
            lock(gate){
                if(closed)return false;
                if(last>=since||left<=0)return true;
                change=(pending??=new(TaskCreationOptions.RunContinuationsAsynchronously)).Task;
            }
            try{await change.WaitAsync(TimeSpan.FromMilliseconds(left),stop);}
            catch(TimeoutException){
                stop.ThrowIfCancellationRequested();
                lock(gate)return !closed;
            }
            // A thumbnail may have been encoded after a newer full read.
            // Its timestamp, not the time of notification, decides freshness.
        }
    }
}

internal sealed class VideoFeed:IAsyncDisposable
{
    [StructLayout(LayoutKind.Sequential)]
    readonly struct Box(Rectangle r){
        public readonly int L=r.Left,T=r.Top,R=r.Right,B=r.Bottom;
    }
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32)]
    [DllImport("DeskCapture.dll",ExactSpelling=true)]
    static extern int OpenStream(nint hwnd,Box rect,uint pid,out nint stream);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32)]
    [DllImport("DeskCapture.dll",ExactSpelling=true)]
    static extern int PlainCapture(bool on);
    // True when Windows refused to capture without its border in Background mode.
    internal static bool BorderKept{get{try{return PlainCapture(false)==2;}catch(Exception e)when(e is DllNotFoundException or EntryPointNotFoundException){return true;}}}
    static int Open(nint hwnd,Rectangle bounds,uint pid,out nint stream){
        PlainCapture(Background.Active);
        return OpenStream(hwnd,new(bounds),pid,out stream);
    }
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32)]
    [DllImport("DeskCapture.dll",ExactSpelling=true)]
    static extern int ReadStream(nint stream,Box rect,nint pixels,int stride,int w,int h,out long timestamp);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32)]
    [DllImport("DeskCapture.dll",ExactSpelling=true)]
    static extern void CloseStream(nint stream);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(nint hwnd,out uint pid);

    readonly nint hwnd;
    readonly uint pid;
    Rectangle window;
    readonly VideoMode mode;
    readonly CancellationTokenSource life;
    readonly Action<string> log;
    readonly object gate=new();
    readonly Queue<VideoSample> buffer=[];
    sealed record Scope(Rectangle Window,Rectangle Area,string Page,Func<bool> Valid,long Start);
    Scope? active;
    MotionSignal? motion;
    internal MotionSignal? NavigationSignal(Frame initial){
        lock(gate)return active?.Area==initial.Bounds&&initial.Host==null&&
            initial.Handle==hwnd&&initial.Pid==pid&&failure==null&&buffer.Count!=0?motion:null;
    }
    void StopMotion(){
        motion?.Close();
        motion=null;
    }
    Task? worker;
    string? failure;
    int captured,changed,requests,images,adjustments;
    long duration;
    static long Now=>Environment.TickCount64;
    public VideoFeed(nint handle,VideoMode mode,Action<string> log,CancellationToken stop){
        hwnd=handle;window=Frame.Rect(hwnd);this.mode=mode;this.log=log;
        GetWindowThreadProcessId(hwnd,out pid);
        life=CancellationTokenSource.CreateLinkedTokenSource(stop);
    }
    // A short-lived window-only pool has no stale frame backlog. Align the
    // visible area to the same native canvas and encoder as PrintWindow.
    // Look performs its protected-field check before opening this stream.
    internal static Frame? FreshFrame(WindowContext ctx,Rectangle bounds,CancellationToken ct){
        bool Current()=>ctx.Alive&&Desktop.InFront(ctx.Window)&&Frame.Rect(ctx.Window)==bounds;
        if(bounds.Width is <80 or >3840||bounds.Height is <80 or >2160||!Current()||Desktop.Popups(ctx.Window).Count>0)return null;
        nint stream=0;
        try{
            long start=Now;
            if(Open(ctx.Window,bounds,ctx.Pid,out stream)<0||stream==0)return null;
            // Align the compositor's visible rectangle to the full PrintWindow
            // canvas. Scaling the omitted resize border shifts text and targets.
            var visible=Frame.VisibleDocument(ctx.Window,bounds);
            if(visible.Width<80||visible.Height<80)return null;
            using var bitmap=new Bitmap(bounds.Width,bounds.Height,PixelFormat.Format32bppRgb);
            var crop=visible;
            crop.Offset(-bounds.Left,-bounds.Top);
            while(Now-start<=230){
                ct.ThrowIfCancellationRequested();
                var pixels=bitmap.LockBits(crop,ImageLockMode.WriteOnly,bitmap.PixelFormat);
                int result;
                try{result=ReadStream(stream,new(visible),pixels.Scan0,pixels.Stride,crop.Width,crop.Height,out _);}
                finally{bitmap.UnlockBits(pixels);}
                if(result<0)return null;
                if(result==0){
                    if(!Current())return null;
                    var fresh=Frame.Encode(bitmap,ctx.Window,ctx.Pid,bounds);
                    return Current()&&fresh.SameWindow()?fresh:null;
                }
                ct.WaitHandle.WaitOne(5);
            }
        }catch(Exception e)when(e is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException or ExternalException){
            return null;
        }finally{if(stream!=0)CloseStream(stream);}
        return null;
    }
    // A verified navigation click may expand a native view. A running
    // capture owns its original bounds until its stream is closed.
    internal void Reframe(Frame current){
        // Geometry only. The caller verifies foreground before this update,
        // and Run checks it again before starting a new capture.
        if(current.Handle!=hwnd||current.Pid!=pid||GetWindowThreadProcessId(hwnd,out var actual)==0||
           actual!=pid||Frame.Rect(hwnd)!=current.Bounds)
            throw new InvalidOperationException("Window changed before resizing the capture.");
        lock(gate){
            Reset();
            window=current.Bounds;
            sampled=-1;
        }
    }
    public void Begin(Rectangle area,string page,Func<bool> valid){
        lock(gate){
            if(window!=area||area.Width<8||area.Height<8)throw new StaleCapture("Window resized before live capture.");
            if(active?.Area==area&&active.Page==page)return;
            Reset();
            active=new(window,area,page,valid,Now);
            if(mode!=VideoMode.Snapshots&&failure==null)worker??=Task.Factory.StartNew(Run,life.Token,TaskCreationOptions.LongRunning,TaskScheduler.Default);
        }
    }
    void Reset(){
        if(active!=null)duration+=Now-active.Start;
        StopMotion();
        active=null;buffer.Clear();
    }
    public void Pause(){lock(gate)Reset();}
    static Frame Jpeg(Bitmap pixels,nint hwnd,uint pid,Rectangle area){
        using var data=new MemoryStream();
        pixels.Save(data,ImageFormat.Jpeg);
        return new(hwnd,pid,area,pixels.Size,data.ToArray());
    }
    static Frame Small(Bitmap original,nint hwnd,uint pid,Rectangle area){
        using var thumb=new Bitmap(240,144,PixelFormat.Format24bppRgb);
        using(var g=Graphics.FromImage(thumb))g.DrawImage(original,0,0,240,144);
        return Jpeg(thumb,hwnd,pid,area);
    }
    internal static Frame Thumbnail(Frame f){
        using var data=new MemoryStream(f.Jpeg);
        using var full=new Bitmap(data);
        return Small(full,f.Handle,f.Pid,f.Bounds);
    }
    void Run(){
        nint stream=0;
        Bitmap? pixels=null;
        try{
            var ct=life.Token;
            Scope? prior=null;
            long stamp=0,next=0;
            while(!ct.IsCancellationRequested){
                Scope? scope;
                lock(gate)scope=active;
                if(!ReferenceEquals(prior,scope)){
                    if(stream!=0){CloseStream(stream);stream=0;}
                    pixels?.Dispose();pixels=null;
                    prior=scope;stamp=next=0;
                }
                if(scope==null){ct.WaitHandle.WaitOne(12);continue;}
                if(!Desktop.InFront(hwnd)||Frame.Rect(hwnd)!=scope.Window){
                    lock(gate)if(ReferenceEquals(scope,active))Reset();
                    continue;
                }
                if(stream==0){
                    int status=Open(hwnd,scope.Window,pid,out stream);
                    if(status<0)Marshal.ThrowExceptionForHR(status);
                    var size=scope.Area.Size;
                    double k=Math.Min(1,Math.Min(1280d/size.Width,920d/size.Height));
                    pixels=new Bitmap((int)Math.Round(size.Width*k),(int)Math.Round(size.Height*k),PixelFormat.Format32bppRgb);
                }
                if(next>Now){ct.WaitHandle.WaitOne((int)Math.Clamp(next-Now,1,34));continue;}
                var b=pixels!;
                var data=b.LockBits(new Rectangle(Point.Empty,b.Size),ImageLockMode.WriteOnly,b.PixelFormat);
                int result;long time;
                try{result=ReadStream(stream,new(scope.Area),data.Scan0,data.Stride,b.Width,b.Height,out time);}
                finally{b.UnlockBits(data);}
                if(result<0)Marshal.ThrowExceptionForHR(result);
                if(result!=0||stamp>=time){
                    lock(gate)while(buffer.Count>0&&Now-buffer.Peek().Ms>2000)buffer.Dequeue();
                    ct.WaitHandle.WaitOne(5);continue;
                }
                stamp=time;
                var now=Now;
                next=Math.Max(now,next+33);
                if(next<=now)next=now+33;
                bool valid;
                try{valid=scope.Valid();}
                catch(InvalidOperationException)when(!ReferenceEquals(scope,Volatile.Read(ref active))){continue;}
                if(!valid){
                    lock(gate)if(ReferenceEquals(scope,active)){StopMotion();buffer.Clear();}
                    continue;
                }
                var thumb=Small(b,hwnd,pid,scope.Area);
                Frame full=mode==VideoMode.Frames?Jpeg(b,hwnd,pid,scope.Area):thumb;
                lock(gate){
                    if(!ReferenceEquals(scope,active)||ct.IsCancellationRequested)continue;
                    bool delta=buffer.Count>0&&!Frame.Similar(buffer.Last().Small.Jpeg,thumb.Jpeg,maxChanged:.018);
                    motion??=new MotionSignal();
                    if(delta){changed++;motion.Notify(now);}
                    buffer.Enqueue(new(now,full,thumb,delta));
                    while(buffer.Count>60||buffer.Peek().Ms<now-2000)buffer.Dequeue();
                    captured++;
                }
            }
        }catch(Exception e){
            lock(gate){failure=$"{e.GetType().Name} 0x{e.HResult:X8}";StopMotion();buffer.Clear();}
        }finally{
            pixels?.Dispose();
            if(stream!=0)CloseStream(stream);
        }
    }
    long sampled=-1;
    // WGC is event driven: a quiet page may stop producing frames entirely.
    // Only use post-dispatch motion to extend the minimum wait. A fresh sharp
    // capture and target checks are still required before any subsequent input.
    internal bool RecentMotion(long since,int quietMs){
        lock(gate)return buffer.Any(f=>f.Motion&&f.Ms>=since&&Now-f.Ms<quietMs);
    }
    // The page visibly changed after the input and has been still since. Silence alone
    // proves nothing: the page may not have reacted yet.
    internal bool Settled(long since,int quietMs){
        lock(gate)return Still(buffer.Where(f=>f.Motion).Select(f=>f.Ms),since,Now,quietMs);
    }
    internal static bool Still(IEnumerable<long> motion,long since,long now,int quietMs)=>
        motion.Where(ms=>ms>=since).DefaultIfEmpty(long.MaxValue).Max() is var last&&last!=long.MaxValue&&now-last>=quietMs;
    public Frame? LatestCheck(Rectangle area){
        lock(gate){
            if(active?.Area!=area||buffer.Count==0)return null;
            var last=buffer.Last();
            if(Now-last.Ms>125||last.Ms<=sampled)return null;
            sampled=last.Ms;
            return last.Small;
        }
    }
    public async Task Prime(CancellationToken stop){
        // Bound pre-roll and retain the timestamps of genuine frame arrivals.
        long start=Now;
        while(true){
            lock(gate){
                if(active==null||failure!=null)return;
                if(mode==VideoMode.Hybrid?(buffer.Count>=2||
                    buffer.Count==1&&Now-active.Start>=85||Now-start>=160):
                    (buffer.Count>0&&Now-buffer.Peek().Ms>=467||Now-start>=950))return;
            }
            await Task.Delay(16,stop);
        }
    }
    public VisionPacket Packet(Frame full,Frame sharp,bool forceSharp=false){
        VideoSample[] frames;
        lock(gate)frames=buffer.ToArray();
        var packet=forceSharp?VisionPacket.Single(sharp,"detail"):VisionPacket.Pack(mode,frames,full,sharp,Now);
        requests++;images+=packet.Images.Length;
        if(packet.Kind.Contains("fallback")||packet.Kind=="snapshot")adjustments++;
        log($"Vision   ·   {packet.Kind}   ·   {packet.Count} views   ·   {packet.Images.Length} images   ·   {packet.SpanMs} ms   ·   {packet.Held} held");
        return packet;
    }
    // Windows sometimes never returns from a capture call once the captured window
    // has closed. With a limit, leave that background thread behind and go on.
    internal TimeSpan? CloseLimit{get;init;}
    internal static async Task<bool> Finished(Task worker,TimeSpan? limit){
        try{
            if(limit is {} most)await worker.WaitAsync(most);else await worker;
        }catch(OperationCanceledException){}
        catch(TimeoutException)when(!worker.IsCompleted){return false;}
        return true;
    }
    public async ValueTask DisposeAsync(){
        Pause();life.Cancel();
        // An abandoned worker still holds the token, so its source stays alive.
        if(worker==null||await Finished(worker,CloseLimit))life.Dispose();
        else log("Vision   ·   capture of a closed window did not end, continuing without it");
        double fps=duration>0?captured*1000d/duration:0;
        log($"Vision   ·   {mode}   ·   {captured} WGC frames   ·   {duration} ms active   ·   {fps:F1} fps overall   ·   {changed} changes   ·   {requests} packets   ·   {images} images   ·   {adjustments} fallbacks"+
            (failure==null?"":"   ·   Capture unavailable "+failure));
    }
}
