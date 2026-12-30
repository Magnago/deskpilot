using System.Runtime.InteropServices;
using System.Drawing.Imaging;

namespace DeskPilot;

// Metadata only. Never retrieve any pre-existing clipboard contents.
internal readonly record struct ClipboardStamp(uint Sequence,uint Owner);
internal interface ITransferPort
{
    ClipboardStamp ReadStamp();
    ClipboardStamp PutImage(Bitmap image,ClipboardStamp expected,bool temporary);
    bool ClearTemporary(ClipboardStamp expected);
}

internal sealed class WindowsTransfer:ITransferPort
{
    [DllImport("user32.dll")] static extern uint GetClipboardSequenceNumber();
    [DllImport("user32.dll")] static extern nint GetClipboardOwner();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(nint hwnd,out uint pid);
    [DllImport("user32.dll")] static extern bool OpenClipboard(nint owner);
    [DllImport("user32.dll")] static extern bool CloseClipboard();
    [DllImport("user32.dll")] static extern bool EmptyClipboard();
    [DllImport("user32.dll",SetLastError=true)] static extern int CountClipboardFormats();
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern uint RegisterClipboardFormat(string name);
    [DllImport("kernel32.dll")] static extern nint GlobalAlloc(uint flags,nuint size);
    [DllImport("kernel32.dll")] static extern nint GlobalFree(nint handle);
    internal const string ExcludeHistory="ExcludeClipboardContentFromMonitorProcessing";
    [DllImport("user32.dll")] static extern nint SetClipboardData(uint format,nint data);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(nint obj);

    public ClipboardStamp ReadStamp(){
        var sequence=GetClipboardSequenceNumber();
        GetWindowThreadProcessId(GetClipboardOwner(),out var pid);
        if(sequence==0||sequence!=GetClipboardSequenceNumber())return default;
        return new(sequence,pid);
    }

    // Compare every RGB pixel in the actual GDI handle before opening the
    // clipboard. CF_BITMAP does not carry a reliable alpha channel. Never
    // retrieve an existing clipboard image, even to compare it.
    internal static bool SamePixels(Bitmap source,Bitmap copy){
        if(source.Size!=copy.Size)return false;
        var entire=new Rectangle(Point.Empty,source.Size);
        var left=source.LockBits(entire,ImageLockMode.ReadOnly,PixelFormat.Format24bppRgb);
        try{
            var right=copy.LockBits(entire,ImageLockMode.ReadOnly,PixelFormat.Format24bppRgb);
            try{
                int width=checked(source.Width*3);
                var a=new byte[width];var b=new byte[width];
                for(int y=0;y<source.Height;y++){
                    Marshal.Copy(left.Scan0+y*left.Stride,a,0,width);
                    Marshal.Copy(right.Scan0+y*right.Stride,b,0,width);
                    if(!a.AsSpan().SequenceEqual(b))return false;
                }
                return true;
            }finally{copy.UnlockBits(right);}
        }finally{source.UnlockBits(left);}
    }
    internal static nint PrepareImage(Bitmap image){
        nint bitmap=image.GetHbitmap();
        try{
            using var native=Image.FromHbitmap(bitmap);
            if(!SamePixels(image,native))throw new Handoff("The prepared image differs from the screenshot.");
            return bitmap;
        }catch{DeleteObject(bitmap);throw;}
    }

    // EmptyClipboard transfers ownership immediately. For a transient paste,
    // publish the Windows history/sync exclusion first and keep the clipboard
    // locked until the bitmap is installed. No fallback to an unmarked bitmap.
    internal static void PublishLocked(bool temporary,int formats,int countError,
        uint exclusion,ref nint bitmap,Func<bool> empty,Func<uint,nint,nint> set){
        if(bitmap==0)throw new Handoff("No image was prepared.");
        if(temporary&&(formats!=0||countError!=0))
            throw new Handoff("A temporary screenshot needs a verified empty clipboard.");
        nint marker=0;
        try{
            if(temporary){
                if(exclusion<0xc000||exclusion>0xffff)
                    throw new Handoff("Cannot register the Windows clipboard privacy format.");
                marker=GlobalAlloc(0x42,4); // GMEM_MOVEABLE | GMEM_ZEROINIT
                if(marker==0)throw new Handoff("Cannot allocate the clipboard privacy marker.");
            }
            if(!empty())throw new Handoff("Could not acquire clipboard ownership.");
            if(temporary){
                if(set(exclusion,marker)==0)throw new Handoff("Cannot exclude the screenshot from Windows history.");
                marker=0; // owned by Windows
            }
            if(set(2,bitmap)==0){
                if(temporary&&!empty())throw new Handoff("Paste cancelled. The privacy marker could not be cleared.");
                throw new Handoff("Image transfer failed.");
            }
            bitmap=0; // Windows owns the CF_BITMAP handle.
        }finally{if(marker!=0)GlobalFree(marker);}
    }

    public ClipboardStamp PutImage(Bitmap image,ClipboardStamp expected,bool temporary){
        var owner=Application.OpenForms.Cast<Form>().FirstOrDefault(f=>f.IsHandleCreated&&!f.IsDisposed&&!f.InvokeRequired);
        if(owner==null||expected.Sequence==0)throw new Handoff("Clipboard ownership unavailable.");
        uint exclusion=temporary?RegisterClipboardFormat(ExcludeHistory):0;
        var bitmap=PrepareImage(image);
        try{
            if(!OpenClipboard(owner.Handle))throw new Handoff("Clipboard busy.");
            try{
                if(ReadStamp()!=expected)throw new Handoff("Clipboard changed during selection.");
                int formats=temporary?CountClipboardFormats():0;
                int error=temporary?Marshal.GetLastPInvokeError():0;
                PublishLocked(temporary,formats,error,exclusion,ref bitmap,EmptyClipboard,SetClipboardData);
            }finally{CloseClipboard();}
            // Windows may finalize synthesized image formats on close.
            var written=ReadStamp();
            if(GetClipboardOwner()!=owner.Handle)throw new Handoff("Clipboard changed after selection.");
            return written;
        }finally{if(bitmap!=0)DeleteObject(bitmap);}
    }

    public bool ClearTemporary(ClipboardStamp expected){
        if(!OpenClipboard(0))return false;
        try{
            var actual=ReadStamp();
            return actual.Sequence!=0&&(actual!=expected||EmptyClipboard());
        }
        finally{CloseClipboard();}
    }
}

internal sealed partial class Transfer(ITransferPort port)
{
    ClipboardStamp copied,temporary,source;
    internal void BeginSelection(){ForgetCopy();source=port.ReadStamp();}
    internal void Publish(Bitmap image,bool transient){
        var before=source;
        source=default;
        if(before.Sequence==0||port.ReadStamp()!=before)throw new Handoff("Clipboard changed during selection.");
        var written=port.PutImage(image,before,transient);
        if(written.Sequence==0||written.Sequence==before.Sequence||written.Owner!=Environment.ProcessId)
            throw new Handoff("Could not verify image ownership.");
        if(transient)temporary=written;
        Require(written);
    }
    internal bool Finish(){
        ForgetCopy();
        if(temporary.Sequence==0)return true;
        if(!port.ClearTemporary(temporary))return false;
        temporary=default;
        return true;
    }
    internal ClipboardStamp BeginCopy(){
        ForgetCopy();
        var prior=port.ReadStamp();
        if(prior.Sequence==0)throw new Handoff("Clipboard state unavailable. No copy or cut sent.");
        return prior;
    }
    internal void BeforeCopy(ClipboardStamp prior){
        if(prior.Sequence==0||port.ReadStamp()!=prior)
            throw new Handoff("Clipboard changed before the shortcut. No copy or cut sent.");
    }
    enum CopyState { Pending, Foreign, Confirmed }
    CopyState Observe(ClipboardStamp prior,uint from){
        ForgetCopy();
        var current=port.ReadStamp();
        if(prior.Sequence==0||from==0)return CopyState.Foreign;
        // A busy read or an unchanged version says nothing about delivery.
        if(current.Sequence==0||current==prior)return CopyState.Pending;
        if(current.Sequence==prior.Sequence||current.Owner!=from)return CopyState.Foreign;
        copied=current;
        return CopyState.Confirmed;
    }
    internal bool ConfirmCopy(ClipboardStamp prior,uint from)=>Observe(prior,from)==CopyState.Confirmed;

    // Observe a single delivered shortcut. Never poll past a competing writer
    // in the hope that this app will later own an unrelated clipboard item.
    internal async Task AwaitCopy(ClipboardStamp prior,uint from,Action ready,CancellationToken stop){
        bool confirmed=false;
        long deadline=Environment.TickCount64+200;
        int delay=5;
        void Check(){
            stop.ThrowIfCancellationRequested();
            ready();
            stop.ThrowIfCancellationRequested();
            if(Environment.TickCount64>=deadline)
                throw new Handoff("Copy or cut unconfirmed. Check the source and clipboard. No retry sent.");
        }
        try{
            while(true){
                Check();
                var state=Observe(prior,from);
                if(state==CopyState.Foreign)throw new Handoff("Clipboard ownership changed. Check the source and clipboard before continuing.");
                if(state==CopyState.Confirmed){
                    Check();
                    CheckCopy();
                    Check();
                    confirmed=true;
                    return;
                }
                long remaining=deadline-Environment.TickCount64;
                if(remaining<=0)throw new Handoff("Copy or cut unconfirmed. Check the source and clipboard. No retry sent.");
                await Task.Delay((int)Math.Min(remaining,delay),stop);
                delay=Math.Min(25,delay*2);
            }
        }catch(Exception ex)when(ex is Reobserve||ex is InteractionChangedException and not OperatorIntervention){
            throw new Handoff("Focus changed after the shortcut. Check the source and clipboard. No retry sent.");
        }finally{
            if(!confirmed)ForgetCopy();
        }
    }
    void Require(ClipboardStamp expected){
        if(expected.Sequence==0||port.ReadStamp()!=expected)throw new Handoff("No verified clipboard transfer from this request.");
    }
    internal void CheckCopy(){
        try{Require(copied);}
        catch{ForgetCopy();throw;}
    }
    internal void CheckImage()=>Require(temporary);
}

internal sealed partial class Desktop
{
    internal Transfer Transfers{get;init;}=new(new WindowsTransfer());
}
