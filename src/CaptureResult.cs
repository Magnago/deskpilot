using System.Drawing.Imaging;
using System.Text.RegularExpressions;

namespace DeskPilot;

internal enum CaptureTarget { None, Preview, Clipboard, Paste }

internal static partial class InputRules
{
    // Authorize a new selection, an export and an insertion separately.
    // The planner can choose the rectangle but cannot select the destination policy.
    internal static CaptureTarget Screenshot(string request){
        var text=NormalRequest(request).Replace('\u2018','\'');
        if(Observe(text)||NoScreen(text))return CaptureTarget.None;
        // A literal to transcribe or search for cannot request a screenshot.
        var unquoted=Regex.Replace(text,"\"[^\"\\r\\n]*\"|“[^”]*”|(?<!\\w)'[^']*'(?!\\w)|\u0060[^\u0060]*\u0060"," ");
        if(!NewCapture(unquoted))return CaptureTarget.None;
        if(Has(unquoted,@"(?:existing|previous|saved|last|old|attached|downloaded) (?:screenshot|screen shot|snip)|(?:screenshot|screen shot|snip) (?:file|from (?:my |the )?(?:downloads|pictures|desktop|folder|clipboard))|(?:print|captura de tela) (?:salv[oa]|anterior|existent\w*|antig[oa])"))
            return CaptureTarget.None;
        // Bind output verbs to the picture, not a label on the screen or a
        // separate request about copying text. A vague destination stays local.
        const string link=@"(?:\b(?:and|then|e|depois|em seguida)\s+|[.,;]\s*)(?:please |por favor )?";
        const string board=@"(?:clipboard|[aá]rea de transfer[eê]ncia)";
        const string destination=@"(?:to|onto|on|into|para|na|pra) (?:the |my |a |minha )?"+board;
        const string picture=@"(?:screenshot|screen shot|screen capture|snip|print|captura de tela)";
        const string insert=@"(?:paste|insert|cole|colar|insira|inclua|coloque)";
        if(!Has(text,Denial+@"(?:past\w*|col\w*|insert\w*|insir\w*|inclu\w*)")&&
           Regex.IsMatch(unquoted,@"(?i)"+link+insert+@"\b(?: (?:it|the (?:image|screenshot|picture|capture)|a (?:imagem|captura)|o print|aqui|here|there|into|to|on|in|no|na|em|nesse|neste|nessa|nesta)\b|(?=\s*(?:[.!?;,]|$)))"))
            return CaptureTarget.Paste;
        if(!Has(text,Denial+@"(?:copy|copi\w*|"+board+@")|(?:preserve|keep|maintain|preserv\w*|mantenha) (?:\w+ ){0,3}"+board)&&
           (Has(unquoted,picture+" "+destination)||
            Regex.IsMatch(unquoted,@"(?i)(?:^(?:(?:can|would|could) you )?(?:please |por favor,? )?|"+link+
                @")(?:(?:copy|copie) (?:a |the |this |um |uma |o )?"+picture+
                @"|(?:copy|copie) (?:it|the image|a imagem|o print)|(?:put|send|place|coloque|envie) (?:it |a imagem )?"+destination+@")\b")))
            return CaptureTarget.Clipboard;
        return CaptureTarget.Preview;
    }
    internal static bool Capture(string s)=>Screenshot(s)!=CaptureTarget.None;
    internal static bool Paste(string s)=>Screenshot(s)==CaptureTarget.Paste;
}

// The UI owns no duplicate pixels. Neither planner observations nor clipboard
// contents enter this collection. Keep earlier results until the user discards them.
internal sealed class CaptureResults:IDisposable
{
    readonly List<Bitmap> images=[];
    long pixels;
    bool disposed;
    internal int Count=>images.Count;
    internal Bitmap this[int i]=>images[i];
    internal void Add(Bitmap image){
        ObjectDisposedException.ThrowIf(disposed,this);
        long size=(long)image.Width*image.Height;
        if(Count>=8||pixels+size>36_000_000)
            throw new Handoff("Screenshots full. Save or discard an earlier preview and try again.");
        images.Add((Bitmap)image.Clone());
        pixels+=size;
    }
    internal void Remove(int index){
        var image=images[index];
        pixels-=(long)image.Width*image.Height;
        images.RemoveAt(index);
        image.Dispose();
    }
    internal void SaveNew(int index,string target){
        if(!Path.GetExtension(target).Equals(".png",StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Choose a PNG file.");
        // Encode before creating anything. Never truncate an existing file,
        // including one created while the operator was choosing the name.
        using var data=new MemoryStream();
        images[index].Save(data,ImageFormat.Png);
        data.Position=0;
        using var file=new FileStream(target,FileMode.CreateNew,FileAccess.Write,FileShare.None);
        data.CopyTo(file);
    }
    internal void Copy(int index,Transfer transfer){
        transfer.BeginSelection();
        transfer.Publish(images[index],false);
    }
    public void Dispose(){
        disposed=true;
        while(Count>0)Remove(Count-1);
    }
}

// A proposed response can accompany a selection, never authorize it. Keep it
// outside ResultReview until the following observation so it cannot count as
// a completed review, suppress a fresh image or make a correction final.
internal sealed record CaptureReview(WindowContext Owner,Frame Source,string Proposal)
{
    internal static bool Eligible(CaptureTarget target,Frame? frame,byte[][] images,bool restricted)=>
        !restricted&&target is CaptureTarget.Preview or CaptureTarget.Clipboard&&
        frame is {Host:null}&&images.Length==1&&ReferenceEquals(images[0],frame.Jpeg);
    internal string? Check(WindowContext? active,Frame? fresh,byte[][] images,bool restricted)=>
        !restricted&&active==Owner&&fresh!=null&&!ReferenceEquals(fresh.Jpeg,Source.Jpeg)&&
        images.Length==1&&ReferenceEquals(images[0],fresh.Jpeg)&&ResultReview.SameFrame(Source,fresh)?Proposal:null;
    internal static bool Passive(VisualAction[] plan)=>plan is [{Op:"verified" or "done" or "see"}];
}

internal sealed class CaptureDelivery(string request,Transfer transfer,CaptureResults results)
{
    internal CaptureTarget Target{get;}=InputRules.Screenshot(request);
    bool begun,completed,reminded;
    internal const string Missing="Screenshot delivery unconfirmed. Check the requested destination. No further action sent.";
    internal string? BeforeAnswer(bool confirmed,bool pending){
        if(confirmed||Target==CaptureTarget.None)return null;
        if(reminded)throw new Handoff(Missing);
        reminded=true;
        return pending
            ?"The screenshot is ready but insertion was never attempted. If the requested destination is safe and available, use paste once. Do not repeat the selection or any other action."
            :$"Execution check for {Target}: zero captures executed. Do not rely on a proposed command or the answer text. If the requested region is visible and authorized, your next action should be capture with its box. Otherwise report the obstacle. Do not repeat unrelated steps or bypass restrictions.";
    }
    internal void Begin(){
        if(completed||Target==CaptureTarget.None)throw new Handoff("No capture authorized.");
        if(begun)return; // A failed selection may be redrawn. Keep the original clipboard stamp.
        begun=true;
        if(Target!=CaptureTarget.Preview)transfer.BeginSelection();
    }
    internal string Deliver(Bitmap image,CancellationToken stop){
        stop.ThrowIfCancellationRequested();
        if(!begun||completed)throw new Handoff("No new selection to deliver.");
        completed=true;
        if(Target==CaptureTarget.Paste)return "Image ready for the requested insertion. Not pasted yet.";
        if(Target==CaptureTarget.Clipboard){
            transfer.Publish(image,false);
            return "Copied capture to clipboard.";
        }
        results.Add(image);
        return "Screenshot available in DeskPilot under Chat > Screenshots for this session. No file saved or clipboard changed by capture. The user can choose Save PNG. Never claim a file was saved.";
    }
}
