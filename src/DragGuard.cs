using System.Runtime.InteropServices;

namespace DeskPilot;
internal sealed partial class Desktop
{
    // Moving only the other axis is not enough for a corner resize. A point
    // on a side may drift along it, but the opposite edge must stay fixed.
    internal static bool TracksGrip(Rectangle original,Rectangle current,Point down,Point now,int edge){
        if(!original.Contains(down)||edge<1||current.Width<80||current.Height<80)return false;
        bool near=false;
        bool Axis(int from,int to,long delta,int grip){
            if(Math.Abs((long)grip-from)>edge)return from==to;
            near=true;
            return Math.Abs((long)to-from-delta)<=3;
        }
        return Axis(original.Left,current.Left,(long)now.X-down.X,down.X)&&
            Axis(original.Right,current.Right,(long)now.X-down.X,down.X)&&
            Axis(original.Top,current.Top,(long)now.Y-down.Y,down.Y)&&
            Axis(original.Bottom,current.Bottom,(long)now.Y-down.Y,down.Y)&&near;
    }

    internal readonly record struct GripState(nint Active,nint Capture,nint Root,nint Sizing);
    static bool DragHelper(nint window,GripState state)=>
        state.Root==state.Capture&&ClassOf(state.Capture)=="CLIPBRDWNDCLASS"&&
        GetWindowThreadProcessId(state.Capture,out uint helper)==GetWindowThreadProcessId(window,out uint owner)&&helper==owner;
    static GripState DragInfo(){
        var info=new GuiInfo{Size=Marshal.SizeOf<GuiInfo>()};
        if(!GetGUIThreadInfo(0,ref info))throw new Reobserve("Cannot verify drag owner.");
        return new(info.Active,info.Capture,info.Capture==0?0:GetAncestor(info.Capture,2),
            (info.Flags&2)!=0?info.Move:0);
    }

    // A window can have several child controls. A different child taking
    // capture does not inherit the right to receive our movement or Escape.
    internal sealed class Grip(nint window,Func<GripState> read,CancellationToken token,Func<GripState,bool>? carries=null)
    {
        GripState? held;
        internal bool Resizing=>held?.Sizing==window;
        internal bool Carried{get;private set;}
        // A browser hands an ordinary page drag to the Windows drag helper on
        // the same thread. Accept that one step, once, and nothing after it.
        GripState Observe(){
            var state=read();
            if(carries==null||Carried||held is not {Capture:not 0,Sizing:0} before||state==before)return state;
            for(int i=0;i<40&&state.Active==window&&state.Capture==0&&state.Sizing==0;i++){
                Thread.Sleep(1);
                token.ThrowIfCancellationRequested();
                state=read();
            }
            if(state.Active==window&&state.Capture!=0&&state.Sizing==0&&state!=before&&carries(state)){
                held=state;Carried=true;
            }
            return state;
        }
        internal void Guard(){
            token.ThrowIfCancellationRequested();
            if(held==null||Observe()!=held){
                // Never send Escape after a transfer, even if capture bounces back.
                held=null;
                throw new Handoff("Drag capture changed. Check the source and destination before continuing.");
            }
        }
        async Task Acquire(){
            long until=Environment.TickCount64+400;
            while(true){
                token.ThrowIfCancellationRequested();
                var state=read();
                if(state.Active!=window||state.Capture!=0&&state.Root!=window||state.Sizing!=0&&state.Sizing!=window)
                    throw new Handoff("Another control owns the drag. Inspect the source before continuing.");
                if(state.Sizing==window||state.Capture!=0){held=state;return;}
                if(Environment.TickCount64>=until)throw new Handoff("No drag capture. Inspect the source before continuing.");
                await Task.Delay(1,token);
            }
        }
        internal async Task AwaitResize(Func<bool> matches){
            long until=Environment.TickCount64+450;
            while(true){
                Guard();
                if(!Resizing)throw new Reobserve("Resize grip lost.");
                if(matches()){Guard();return;}
                if(Environment.TickCount64>=until)throw new Reobserve("Resize did not track the grip.");
                await Task.Delay(1,token);
            }
        }
        internal async Task Run(Action<bool> button,Func<Task> journey,Action cancel){
            token.ThrowIfCancellationRequested();
            button(true);
            try{
                await Acquire();
                await journey();
                Guard();
            }catch(Reobserve){
                // No keys after takeover, missing capture or a changed owner.
                token.ThrowIfCancellationRequested();
                try{
                    if(held is not {Capture:not 0}||read()!=held)
                        throw new Handoff("Cannot confirm drag ownership. Inspect the result before continuing.");
                    cancel();
                }catch(OperatorIntervention){throw;}
                catch(Exception e)when(e is Reobserve or StaleCapture or InteractionChangedException){
                    throw new Handoff("Could not confirm drag cancellation. Inspect the source and destination.");
                }
                throw;
            }catch(OperatorIntervention){throw;}
            catch(Exception e)when(e is StaleCapture or InteractionChangedException){
                throw new Handoff("Interrupted while dragging. Inspect the result before continuing.");
            }finally{
                held=null;
                button(false);
            }
        }
    }

    internal static bool SameDragTarget(Field before,Field current)=>
        (before.RuntimeId.Length>0||before.Identity!=0)&&before.Identity==current.Identity&&
        before.Area==current.Area&&MatchesTarget(before,current);

    // Only an interior margin for timing. It never authorizes a drop or
    // changes the point. UI Automation and the pointer use screen coordinates.
    internal static Rectangle? DropRoom(Rectangle window,Field? source,Field target,Point from,Point end,bool resizing){
        static bool Item(Field? f)=>f is {DragItem:true,Edit:false,Address:false,Link:false,
            Sensitive:false,Multiline:false,PlainEdit:false,WritableDocument:false,Button:false,Identity:not 0}
            &&f.RuntimeId.Length>0&&!f.RuntimeId.StartsWith("window:",StringComparison.Ordinal);
        if(resizing||!Item(source)||!Item(target)||source!.RuntimeId==target.RuntimeId||
           !window.Contains(from)||!window.Contains(end))return null;
        var a=source.Area;
        var b=target.Area;
        var shared=System.Windows.Rect.Intersect(a,b);
        if(a.IsEmpty||b.IsEmpty||shared is {Width:>0,Height:>0}||
           !(a.Left<=from.X&&from.X<a.Right&&a.Top<=from.Y&&from.Y<a.Bottom&&
             b.Left>=window.Left&&b.Right<=window.Right&&b.Top>=window.Top&&b.Bottom<=window.Bottom))
            return null;
        double radius=Math.Min(Math.Min(end.X-b.Left,b.Right-end.X),Math.Min(end.Y-b.Top,b.Bottom-end.Y));
        if(!(radius>=25))return null;
        int r=(int)Math.Min(80,Math.Floor(radius));
        return new Rectangle(end.X-r,end.Y-r,2*r,2*r);
    }

    // Robot uses a real intermediate drag event. Human retains its continuous
    // trajectory and in-flight sample. Both must verify the final destination.
    internal static async Task GuideDrag(Point from,Point end,HumanInput? hand,CancellationToken token,
        Func<Point,Func<Task>?,Task> travel,Func<Task> verify){
        if(hand!=null)await Task.Delay(hand.Grip(),token);
        else{
            await travel(new Point(from.X+(end.X-from.X)/2,from.Y+(end.Y-from.Y)/2),null);
            await Task.Yield();
            await verify();
        }
        await travel(end,hand!=null?verify:null);
        if(hand!=null)await Task.Delay(hand.Grip(),token);
        else await Task.Yield();
        await verify();
    }

    async Task Drag(WindowContext ctx,Frame reference,Point from,Point end,Field? source,Field? planned,Func<Task> confirm){
        var h=ctx.Window;
        if(!Hits(h,end))throw new Reobserve("Drag end outside window.");
        var destination=await SettledTarget(ctx,end);
        if(human==null&&pace!=Pace.Robot){
            Guard(h);CheckPointer(from);
            Send(new Input{MouseFlags=2});
            try{await Move(h,end,true);}
            finally{Send(new Input{MouseFlags=4});}
            return;
        }
        if(planned==null||!SameDragTarget(planned,destination))
            throw new Reobserve("Drag destination changed during approach.");
        if(human!=null)await Task.Delay(human.BeforeClick(),stop);
        await ConfirmTarget(ctx,end,destination,true);
        await confirm();Check(ctx,from);
        var bounds=reference.Host??reference.Bounds;
        if(Frame.Rect(h)!=bounds||!ctx.Valid||!Hits(h,end))throw new Reobserve("Drag layout changed before press.");
        var last=from;
        GripState Read(){
            Guard(h,true);CheckPointer(last);
            return DragInfo();
        }
        bool web=pace==Pace.Robot&&Web(ctx);
        var grip=new Grip(h,Read,stop,web?state=>DragHelper(h,state):null);
        void Cancel(){
            stop.ThrowIfCancellationRequested();
            if(!ctx.Valid||Cursor.Position!=last)
                throw new Handoff("Drag interrupted. Inspect the current destination.");
            grip.Guard();
            var escape=new Input{Kind=1,Key=27};
            try{Send(escape);}
            finally{escape.KeyFlags=2;Send(escape);}
        }
        async Task Verify(){
            if(web){
                // The page needs a moment to start the drag and see it arrive.
                long until=Environment.TickCount64+(last==end?110:180);
                do{grip.Guard();await Task.Delay(5,stop);}while(Environment.TickCount64<until&&(last==end||!grip.Carried));
                if(last==end&&grip.Carried){
                    var near=new Point(end.X+(end.X>from.X?-2:2),end.Y);
                    await Travel(near);await Travel(end);
                    await Task.Delay(40,stop);
                }
            }
            grip.Guard();
            if(!ctx.Alive||!Hits(h,end))throw new Reobserve("Drag destination covered.");
            if(grip.Resizing){
                var edge=(int)(20*GetDpiForWindow(h)/96);
                await grip.AwaitResize(()=>{
                    if(!ctx.Alive||!Hits(h,end))throw new Reobserve("Resize target covered.");
                    return TracksGrip(bounds,Frame.Rect(h),from,last,edge);
                });
                return;
            }
            if(Frame.Rect(h)!=bounds)throw new Reobserve("Window moved during drag.");
            // Once Windows carries the drag, the browser stops answering questions
            // about its page. The destination was read twice just before the press.
            // Keep the owner, window and position checks. The next picture shows
            // the result, and the drag is never repeated without one.
            if(grip.Carried){
                if(!ctx.Alive||!Hits(h,end)||Frame.Rect(h)!=bounds)throw new Reobserve("Drag destination covered.");
                return;
            }
            Field actual;
            try{actual=await Target(ctx,end,dragging:true);}
            catch(Reobserve)when(web){
                grip.Guard();
                if(!grip.Carried||!ctx.Alive||!Hits(h,end)||Frame.Rect(h)!=bounds)throw;
                return;
            }
            grip.Guard();
            if(!SameDragTarget(destination,actual)||!ctx.Valid||!Hits(h,end)||Frame.Rect(h)!=bounds)
                throw new Reobserve("Drag destination changed. Inspect the actual result.");
        }
        Task Travel(Point target,Func<Task>? inspect=null){
            var room=human!=null&&target==end&&planned.DragItem?
                DropRoom(bounds,source,destination,from,end,grip.Resizing):null;
            return Move(h,target,true,room:room,feedback:inspect,
                progress:point=>last=point,beforeStep:grip.Guard);
        }
        var initial=DragInfo();
        if(initial.Active!=h||initial.Capture!=0||initial.Sizing!=0)
            throw new Handoff("Another interaction is in progress.");
        Guard(h);CheckPointer(from);
        await grip.Run(down=>Send(new Input{MouseFlags=down?2u:4u}),
            ()=>GuideDrag(from,end,human,stop,Travel,Verify),Cancel);
    }
}
