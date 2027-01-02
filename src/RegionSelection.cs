using System.Runtime.InteropServices;
using System.Windows.Automation;

namespace DeskPilot;

// The source never receives a mouse-down. This is a selection on a
// click-through robot layer. Advancing the rectangle follows actual input.
internal sealed class RegionSelection:GlassLayer
{
    [DllImport("user32.dll")] static extern bool ShowWindow(nint hwnd,int command);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(nint hwnd);
    // WinForms applies TopMost with an activating SetWindowPos at handle
    // creation. Use the native extended style from the start instead.
    internal RegionSelection(){TopMost=false;}
    protected override CreateParams CreateParams{
        get{var cp=base.CreateParams;cp.ExStyle|=8;return cp;}
    }
    long nextDraw;
    internal static Rectangle Extent(Rectangle limit,Point current)=>Rectangle.FromLTRB(
        limit.Left,limit.Top,Math.Clamp(current.X+1,limit.Left+1,limit.Right),
        Math.Clamp(current.Y+1,limit.Top+1,limit.Bottom));

    internal void Track(Rectangle limit,Point current){
        var r=Extent(limit,current);
        long now=Environment.TickCount64;
        if(r!=limit&&now<nextDraw)return;
        nextDraw=now+33;
        int label=r.Width>=192&&r.Height>=32?24:0;
        Present(r,g=>{
            using var accent=new SolidBrush(Color.FromArgb(18,82,154));
            using var outline=new Pen(accent,2);
            using var wash=new SolidBrush(Color.FromArgb(28,58,164,241));
            g.FillRectangle(wash,0,0,r.Width,r.Height);
            if(r.Width>=4&&r.Height>=4){
                g.DrawRectangle(Pens.White,0,0,r.Width-1,r.Height-1);
                g.DrawRectangle(outline,2,2,r.Width-4,r.Height-4);
            }
            if(label>0){
                g.FillRectangle(accent,2,1,187,label);
                g.DrawString($"DeskPilot   ·   {r.Width} × {r.Height}",SystemFonts.MessageBoxFont!,Brushes.White,7,5);
            }
        });
        // Form.Show can temporarily activate another form on the same UI thread.
        if(!IsWindowVisible(Handle))ShowWindow(Handle,8); // SW_SHOWNA
        if(!IsWindowVisible(Handle))throw new Handoff("Cannot display the capture guide.");
    }
}

internal sealed partial class Desktop
{
    internal static void CheckSelection(Rectangle source,Rectangle region,Rectangle[] screens,Rectangle[] hidden){
        if(region.Width<5||region.Height<5||!source.Contains(region)||!screens.Any(s=>s.Contains(region)))
            throw new Handoff("Choose a fully visible region on one display.");
        if(hidden.Any(region.IntersectsWith))
            throw new Handoff("Cannot capture a protected region.");
    }

    internal async Task<Bitmap> SelectRegion(WindowContext ctx,Frame reference,VisualAction action,string request,
        Action<Rectangle>? observe=null){
        if(action.Op!="capture"||!InputRules.Capture(request)||Geometry.Zone(reference,action.Box) is not {} region)
            throw new Handoff("No capture authorized.");
        if(reference.Host!=null||reference.Handle!=ctx.Window||reference.Pid!=ctx.Pid)
            throw new Reobserve("Select the original window without an open menu.");
        var proposed=region;
        var refine=human!=null||pace==Pace.Robot;
        void Ready(Point expected){
            Guard(ctx.Window);CheckPointer(expected);Refresh(ctx);
            if(!reference.SameWindow()||!Hits(ctx.Window,region.Location)||!Hits(ctx.Window,new Point(region.Right-1,region.Bottom-1)))
                throw new Reobserve("The selected area moved or is covered.");
        }
        async Task<(byte[] Pixels,Rectangle Choice)> Inspect(Point pointer){
            Ready(pointer);
            if(AccessGate.Stuck(ctx.Pid))throw new Handoff("Protection check unavailable.");
            try{
                // Explicit export always requires a fresh protection scan.
                var hidden=await Task.Run(()=>ShareCheck(ctx.Window),stop).WaitAsync(TimeSpan.FromSeconds(5),stop);
                CheckSelection(reference.Bounds,proposed,Screen.AllScreens.Select(s=>s.Bounds).ToArray(),hidden);
                Ready(pointer);
                var (current,pixels,choice)=await Task.Run(()=>Frame.Snapshot(ctx,null,hidden,proposed,refine?request:null,stop),stop)
                    .WaitAsync(TimeSpan.FromSeconds(5),stop);
                Ready(pointer);
                if(pixels==null||!Stable(reference,current,action))throw new Reobserve("Screenshot source changed.");
                if(!proposed.Contains(choice))throw new Handoff("Invalid screenshot boundary.");
                return (pixels,choice);
            }catch(Exception e)when(e is TimeoutException or COMException or ElementNotAvailableException){
                throw new Handoff("Cannot verify the screenshot region.");
            }
        }

        var start=SharedMouse.At;
        var (before,choice)=await Inspect(start);
        region=choice;
        var end=new Point(region.Right-1,region.Bottom-1);
        Ready(start);
        if(human!=null){
            using var mouse=new SharedMouse.Hold();
            await mouse.Take(stop);
            await Move(ctx.Window,region.Location);
            Ready(region.Location);
            using var guide=new RegionSelection();
            void Track(Point p){
                if(!Background.Active)guide.Track(region,p);
                observe?.Invoke(RegionSelection.Extent(region,p));
            }
            Track(region.Location);
            await Move(ctx.Window,end,progress:Track);
            Ready(end);
        }else if(pace==Pace.Robot)observe?.Invoke(region);
        if(human!=null||pace==Pace.Robot){
            var (after,latest)=await Inspect(human!=null?end:start);
            CaptureEdges.Confirm(region,before,latest,after);
        }
        using var stream=new MemoryStream(before,false);
        using var image=new Bitmap(stream);
        Ready(human!=null?end:start);
        return CaptureEdges.Extract(image,proposed,region);
    }
}
