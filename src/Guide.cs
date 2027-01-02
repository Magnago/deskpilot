namespace DeskPilot;
internal sealed partial class Workspace {
    Callout? annotation;
    readonly System.Windows.Forms.Timer expiry=new(){Interval=16000};
    AnswerCard? answer;
    const string Ended="Anything already done stays as it is. This session has ended.";
    // Marks and answers leave the screen before the robot uses it again.
    void HideNote(){expiry.Stop();annotation?.Clear();answer?.Vanish();}
    // The bar never opens by itself. Words appear on a card, wherever there is room.
    void Announce(string heading,string text){
        if(heading is "YOU" or "RESUMING")return;
        // A mark on the screen already carries the same words.
        if(annotation?.Snapshot().cue is {} mark&&Markup.Plain(text)==mark.Message)return;
        if(Markup.Plain(text)==""){unread=true;return;}
        // The bar itself shows that a task is paused. The reason is in the history.
        if(heading=="PAUSED"){unread=true;return;}
        // In Background mode it waits until DeskPilot is opened.
        if(quiet||stowed){kept=(heading,text);unread=true;return;}
        bool reply=heading is "HAIKU" or "TERRA";
        try{
            var front=Desktop.Foreground();
            var screen=front!=0&&front!=Handle?Screen.FromHandle(front):Screen.FromControl(this);
            answer??=new AnswerCard();
            // Only the operator's own stop explains itself. A fault stays until it is closed.
            answer.Open(heading=="STOPPED"?"**Stopped.** "+text:text,screen,RestingPlace(),!reply,text==Ended);
        }catch(Exception e)when(e is InvalidOperationException or System.Runtime.InteropServices.ExternalException or ArgumentException){
            // Without an overlay the answer waits in the history, marked by a dot.
            unread=true;
        }
    }
    void ShowNote(Cue cue){
        HideNote();
        if(quiet||stowed)return;
        annotation??=new Callout();
        annotation.Set(cue);expiry.Start();
    }
    void SetupGuide(){
        expiry.Tick+=(_,_)=>{expiry.Stop();annotation?.Clear();};
        FormClosed+=(_,_)=>{expiry.Dispose();annotation?.Dispose();answer?.Dispose();};
    }
}
