using System.Runtime.InteropServices;
namespace DeskPilot;

// Frosted glass: a click-through sheet that blurs whatever is behind it, live.
// It lies under the bar or a card, which then draw their colour only partly over it.
internal sealed class Frost:Form
{
    [DllImport("DeskCapture.dll",ExactSpelling=true)] static extern int OpenGlass(nint window,out nint glass);
    [DllImport("DeskCapture.dll",ExactSpelling=true)] static extern int ShapeGlass(nint glass,float width,float height,float radius,float strength);
    [DllImport("DeskCapture.dll",ExactSpelling=true)] static extern void CloseGlass(nint glass);
    [DllImport("user32.dll")] static extern bool SetLayeredWindowAttributes(nint window,uint key,byte alpha,uint flags);
    [DllImport("user32.dll")] static extern bool SetWindowPos(nint window,nint after,int x,int y,int w,int h,uint flags);
    const uint Quiet=0x10|0x200,ShowSheet=0x40,HideSheet=0x80;
    nint glass;
    (Size,float,float) shape;
    bool shown;
    protected override bool ShowWithoutActivation=>true;
    protected override CreateParams CreateParams{
        get{var cp=base.CreateParams;cp.ExStyle|=0x08000000|0x80|0x20|0x80000|0x200000;return cp;} // No surface of its own.
    }
    internal Frost(){
        FormBorderStyle=FormBorderStyle.None;ShowInTaskbar=false;StartPosition=FormStartPosition.Manual;
        AutoScaleMode=AutoScaleMode.None;Size=new(1,1);
    }
    internal bool Showing=>shown;
    // Directly under the given window. Without glass the callers paint solid colour instead.
    internal void Follow(nint above,Rectangle face,float radius,float strength=1){
        if(IsDisposed)return;
        if(!Look.Glass||strength<=0){Conceal();return;}
        // The outline above covers the edge of the blur.
        face.Inflate(-1,-1);radius=Math.Max(1,radius-1);
        try{
            if(glass==0){
                if(!IsHandleCreated)CreateHandle();
                SetLayeredWindowAttributes(Handle,0,255,2);
                Marshal.ThrowExceptionForHR(OpenGlass(Handle,out glass));
            }
            if(shape!=(face.Size,radius,strength)){
                Marshal.ThrowExceptionForHR(ShapeGlass(glass,face.Width,face.Height,radius,strength));
                shape=(face.Size,radius,strength);
            }
        }catch(Exception e)when(e is COMException or DllNotFoundException or EntryPointNotFoundException or InvalidOperationException or NotSupportedException or ArgumentException or UnauthorizedAccessException){
            // Before Windows 11, or without a graphics driver. The app is complete without it.
            Conceal();
            if(!Look.GlassFailed)BeginInvokeSafely(Look.LoseGlass);
            return;
        }
        SetWindowPos(Handle,above,face.X,face.Y,face.Width,face.Height,Quiet|(shown?0:ShowSheet));
        shown=true;
    }
    void BeginInvokeSafely(Action action){
        if(IsHandleCreated&&!IsDisposed)BeginInvoke(action);else action();
    }
    internal void Conceal(){
        if(shown&&IsHandleCreated)SetWindowPos(Handle,0,0,0,0,0,Quiet|1|2|4|HideSheet);
        shown=false;
    }
    protected override void OnHandleDestroyed(EventArgs e){
        if(glass!=0){CloseGlass(glass);glass=0;shape=default;shown=false;}
        base.OnHandleDestroyed(e);
    }
}
