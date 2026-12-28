namespace DeskPilot;
internal sealed partial class Workspace {
    Callout? annotation;
    readonly System.Windows.Forms.Timer expiry=new(){Interval=16000};
    void HideNote(){expiry.Stop();annotation?.Clear();}
    void ShowNote(Cue cue){
        HideNote();
        annotation??=new Callout();
        annotation.Set(cue);expiry.Start();
    }
    void SetupGuide(){
        expiry.Tick+=(_,_)=>HideNote();
        FormClosed+=(_,_)=>{expiry.Dispose();annotation?.Dispose();};
    }
}
