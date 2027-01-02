using System.Diagnostics;
namespace DeskPilot;

internal sealed partial class Workspace:Form
{
    readonly PromptBox input=new(){Multiline=true,MaxLength=2200,ScrollBars=ScrollBars.Vertical,BorderStyle=BorderStyle.None,
        BackColor=Style.Surface,ForeColor=Style.Ink,AccessibleName="Your request",Font=new Font("Segoe UI",13)};
    readonly RichTextBox log=new(){ReadOnly=true,BackColor=Style.Bg,ForeColor=Style.Ink,BorderStyle=BorderStyle.None,
        DetectUrls=false,TabStop=false,AccessibleName="Conversation",Font=new Font("Segoe UI",11)};
    readonly Label status=new(){ForeColor=Style.Green,UseMnemonic=false,TextAlign=ContentAlignment.MiddleLeft,AutoEllipsis=true};
    readonly Label meter=new(){ForeColor=Style.Muted,UseMnemonic=false,AutoEllipsis=true};
    static readonly int[] Minutes=[6,15,30,60,120];
    bool pausing,paused,redirect,externalActive,stopping;
    protected override void OnActivated(EventArgs e){
        base.OnActivated(e);
        if(externalActive&&running!=null&&!running.IsCancellationRequested)PauseWork();
    }
    void PauseWork(bool replace=false){
        if(running==null)return;
        // A message sent while the task is still stopping is kept for when it has.
        if(running.IsCancellationRequested){redirect|=replace&&!stopping;return;}
        pausing=true;redirect=replace;
        pause.Enabled=false;send.Enabled=false;
        Status("Pausing…");running.Cancel();
    }
    void StopWork(){stopping=true;pausing=redirect=false;running?.Cancel();}
    readonly Font tag=new("Segoe UI",9,FontStyle.Bold);
    VisionSession? chat,warming;
    readonly System.Windows.Forms.Timer idleWarm=new(){Interval=90000};
    void DropWarm(){
        idleWarm.Stop();
        warming?.Dispose();warming=null;
    }
    void PrepareDraft(){
        if(chat!=null||running!=null)return;
        if(!Mode.IsTerra()||input.TextLength==0){DropWarm();return;}
        if(warming!=null)return;
        try{
            warming=new VisionSession(Mode);
            warming.Warm();
            idleWarm.Start();
        }catch(Exception){DropWarm();} // A real submit will report startup failures.
    }
    nint leaveVisible;
    CancellationTokenSource? running;
    TaskForecast? forecast,pausedForecast;
    internal const string PickerShortcut="Ctrl+Shift+F9";
    internal const uint PickerModifiers=0x4006; // MOD_NOREPEAT | MOD_CONTROL | MOD_SHIFT
    internal const uint PickerKey=(uint)Keys.F9;
    bool selecting;
    TaskCompletionSource<nint>? manual;
    WindowContext? selected;
    bool quit;
    internal bool IsRunning=>running!=null||quit;
    internal Provider Mode=>provider.SelectedIndex switch{0=>inference.SelectedIndex==1?Provider.TerraFast:Provider.Terra,1=>Provider.Subscription,2=>Provider.Api,_=>throw new InvalidOperationException("Choose a model.")};
    public Workspace(){
        InitializeView();
        provider.SelectedIndexChanged+=(_,_)=>{inference.Enabled=provider.Enabled&&provider.SelectedIndex==0;DropWarm();PrepareDraft();};
        inference.SelectionChanged+=()=>{DropWarm();PrepareDraft();};
        input.TextChanged+=(_,_)=>PrepareDraft();
        idleWarm.Tick+=(_,_)=>DropWarm();
        Disposed+=(_,_)=>{DropWarm();idleWarm.Dispose();};
        chrome.Click+=async(_,_)=>await SelectTarget();
        send.Click+=async(_,_)=>await Submit();
        pause.Click+=async(_,_)=>{if(paused)await Submit(true);else PauseWork();};
        close.Click+=(_,_)=>{if(running!=null)StopWork();else Reset();};
        input.KeyDown+=async(_,e)=>{if(e.KeyCode==Keys.Enter&&!e.Shift){e.SuppressKeyPress=true;await Submit();}};
        FormClosing+=(_,e)=>{
            if(running!=null){e.Cancel=true;quit=true;StopWork();return;}
            chat?.Dispose();chat=null;
        };
        // Register before the initial activation, including a launch from another application.
        HandleCreated+=(_,_)=>TrackFocus(autoContext.Checked);
        if(IsHandleCreated)TrackFocus(autoContext.Checked);
        Disposed+=(_,_)=>TrackFocus(false);
        FormClosed+=(_,_)=>tag.Dispose();
        Reset();
    }
    internal static string PauseReason(bool operatorInput,Exception cause,bool shared=false)=>
        operatorInput?shared?"Paused because the keyboard was used.":"Paused because the mouse or keyboard was used.":
        cause is OperatorIntervention?cause.Message:"Control returned to you.";
    void Entry(string heading,string text){
        if(heading is not ("ACTIVITY" or "WINDOW" or "TASK" or "USAGE")){
            feed.Append(heading,text);
            Announce(heading,text);
        }
        log.SelectionStart=log.TextLength;log.SelectionLength=0;
        log.SelectionFont=tag;
        log.SelectionColor=heading=="YOU"?Flight.Dim:Flight.Violet;
        log.AppendText(heading+"\n");
        log.SelectionFont=log.Font;log.SelectionColor=Flight.Ink;
        log.AppendText(text.Trim()+"\n\n");
        log.ScrollToCaret();
    }
    void Reset(){
        HideNote();selected=null;
        previousWindow=0;chrome.Enabled=!autoContext.Checked;
        pause.Enabled=paused=pausing=redirect=false;pause.Text="Pause   F8";
        var previous=chat?.Usage;
        chat?.Dispose();chat=null;
        provider.Enabled=true;inference.Enabled=provider.SelectedIndex==0;close.Enabled=false;status.Text="Ready";input.Clear();ClearTranscript();
        meter.Text=previous==null?"Routine navigation is automatic   ·   Esc stops the session":"Previous session   ·   "+previous;
        feed.Append("HAIKU","What would you like me to do?\n\nDescribe a task above. Click the bar from any app to ask about its window. Auto context can share that window with the selected model when needed. Change this in Settings.");
        Raise(pin.Checked);
        input.Hint=Hint;
        modePicker.Enabled=true;
        draftCorrections.Enabled=AutoEstimate;
        forecast=pausedForecast=null;
        ShowDrawer(Drawer.None);
    }
    protected override bool ProcessCmdKey(ref Message m,Keys key){
        if(key==Keys.F8&&paused){pause.PerformClick();return true;}
        if(key==Keys.Escape){
            if(running!=null)StopWork();
            else if(answer?.Showing==true)answer.Dismiss();
            else ShowDrawer(Drawer.None);
            return true;
        }
        return base.ProcessCmdKey(ref m,key);
    }
    protected override void WndProc(ref Message m){
        ObserveActivation(m);
        if(m.Msg==0x312){
            if(m.WParam==55)manual?.TrySetResult(Desktop.Foreground());
            if(m.WParam==52)StopWork();
            if(m.WParam==54){if(quiet||stowed)Reveal();else PauseWork();}

        }
        base.WndProc(ref m);
        if(m.Msg==0x47)SyncPlate();
    }
    void Front(){
        if(WindowState==FormWindowState.Minimized)WindowState=FormWindowState.Normal;
        Activate();Desktop.SetForegroundWindow(Handle);
    }
    void Status(string text){
        status.Text=text;
        if(chat!=null)meter.Text="Session   ·   "+chat.Usage;
    }
    async Task SelectTarget(){
        if(autoContext.Checked||running!=null||manual!=null)return;
        if(!Desktop.RegisterHotKey(Handle,55,PickerModifiers,PickerKey)){
            Entry("STOPPED",PickerShortcut+" is unavailable. Release the shortcut in the other app or enable Auto context.");
            return;
        }
        selected=null;
        autoContext.Enabled=chrome.Enabled=false;
        selecting=true;manual=new(TaskCreationOptions.RunContinuationsAsynchronously);
        using var cancel=new CancellationTokenSource(TimeSpan.FromSeconds(45));
        running=cancel;StartRun();Status("Focus a window and press "+PickerShortcut);
        try{
            selected=Desktop.IdentifyContext(await manual.Task.WaitAsync(cancel.Token));
            Entry("WINDOW",selected==null?"No eligible window.":selected.Hint+" selected for next request.");
        }catch(OperationCanceledException){selected=null;}
        finally{
            Desktop.UnregisterHotKey(Handle,55);manual=null;selecting=false;running=null;
            autoContext.Enabled=true;chrome.Enabled=!autoContext.Checked;
            EndRun();Front();input.Focus();if(quit)Close();
        }
    }
    async Task Submit(bool resume=false){
        if(selecting)return;
        var request=resume?chat?.PausedRequest:input.Text.Trim();
        if(string.IsNullOrEmpty(request))return;
        if(Trust.Secret(request)){Entry("STOPPED","Remove sensitive values from the request before sending it to the selected model.");return;}
        if(running!=null){PauseWork(true);return;}
        if(!Desktop.RegisterHotKey(Handle,52,0x4000,27)){Entry("STOPPED","Esc is already in use. End the other run before starting.");return;}
        int minutes=Minutes[duration.SelectedIndex];
        using var cancel=new CancellationTokenSource(TimeSpan.FromMinutes(minutes));
        var (focus,reuseCurrent)=RequestContext(resume,autoContext.Checked,selected,Origin(),Desktop.IdentifyContext);
        selected=null;previousWindow=0;
        running=cancel;
        bool hotkey=Desktop.RegisterHotKey(Handle,54,0x4000,119);
        pause.Text=hotkey?"Pause   F8":"Pause";
        pause.Enabled=true;
        // Typing during a task or a pause steers it. Resume continues it unchanged.
        bool steer=!resume&&paused&&chat?.PausedRequest!=null;
        var typed=request;
        if(steer)request=VisionSession.Steer(chat!.PausedRequest!,typed);
        stopping=paused=pausing=redirect=false;
        leaveVisible=0;
        forecast=AutoEstimate?(resume?pausedForecast:null)??new TaskForecast(request,provider:Mode):null;
        pausedForecast=null;
        forecast?.Resume();
        StartRun();
        var clock=Stopwatch.StartNew();
        bool reset=false;
        if(chat==null)ClearTranscript();
        HideNote();
        if(chat==null&&warming?.ReadyFor(Mode)==true){
            chat=warming;warming=null;
        }
        DropWarm();
        chat??=new VisionSession(Mode);
        var before=chat.Total;
        var beforeWait=chat.ModelTime;
        if(!resume)input.Clear();
        Entry(resume?"RESUMING":"YOU",resume?request:typed);
        if(steer)Entry("ACTIVITY","New direction added. Continuing the same task.");
        Entry("TASK",$"{Mode.Label()}   ·   effort {Mode.Effort()}   ·   {(AutoEstimate?"Human":"Robot")}   ·   {(VideoMode)video.SelectedIndex}   ·   limit {minutes} min");
        if(forecast!=null)Entry("ACTIVITY",$"Auto estimate / {(resume?"resuming":"starting")} · {forecast.Caption} · natural pace");
        send.AccessibleName="Redirect";hints.SetToolTip(send,"Redirect");
        input.Hint="Type a new direction…";
        video.Enabled=duration.Enabled=chrome.Enabled=inference.Enabled=provider.Enabled=modePicker.Enabled=draftCorrections.Enabled=cues.Enabled=autoMode.Enabled=autoContext.Enabled=background.Enabled=false;
        close.Enabled=true;close.Text="Stop   Esc";
        var takeover=autoMode.Checked?new TakeoverWatch(cancel):null;
        bool yielded=false,began=false,reported=false;
        try{
            string reply;
            await using(takeover){
                if(takeover!=null){
                    // The release of the key that submitted this request belongs to
                    // the operator. Arm before any application or pointer control.
                    while(Desktop.SubmitHeld())await Task.Delay(10,cancel.Token);
                    await takeover.Start(true,()=>{
                        try{BeginInvoke(()=>PauseWork());}catch(InvalidOperationException){/* Closing. */}
                    });
                    cancel.Token.ThrowIfCancellationRequested();
                }
                if(quiet){
                    // The bar keeps the keyboard until the key that sent the request is up.
                    while(Desktop.SubmitHeld())await Task.Delay(10,cancel.Token);
                    Stow();
                    Background.Active=stowed;
                }
                began=externalActive=true;
                void Progress(string msg){Entry("ACTIVITY",msg);Status(msg);}
                reply=await chat.Run(request,focus,resume,autoMode.Checked,reuseCurrent,cues.Checked&&!quiet,
                    SelectedPace,(VideoMode)video.SelectedIndex,Handle,Progress,ShowNote,cancel.Token,draftCorrections:DraftCorrections,forecast:forecast,steer:steer);
            }
            leaveVisible=chat.ShowTarget;
            cancel.Token.ThrowIfCancellationRequested();
            Entry(Mode.IsTerra()?"TERRA":"HAIKU",reply);
            reported=true;

        }catch(Desktop.ReleaseFailure error){
            yielded=reset=true;
            Entry("STOPPED",error.Message);
        }catch(Exception ex)when(!stopping&&takeover?.Escape!=true&&
            (takeover?.Taken==true||ex is OperatorIntervention)){
            yielded=true;redirect&=Desktop.InFront(Handle);leaveVisible=0;
            chat.Interrupt();
            paused=began&&chat.PausedRequest!=null;
            Entry(paused?"PAUSED":"STOPPED",PauseReason(takeover?.Taken==true,ex,takeover?.SharesMouse==true)+" Check partial work before continuing.");
        }catch(Exception)when(takeover?.Failure!=null){
            reset=true;
            Entry("STOPPED","Device monitoring unavailable. Check partial work before restarting.");
        }catch(Exception)when(pausing&&cancel.IsCancellationRequested&&chat.PausedRequest!=null){
            chat.Interrupt();paused=true;leaveVisible=0;
            Entry("PAUSED","Completed steps are retained. Check any partial input. Resume, or type a change to continue with it.");
        }catch(OperationCanceledException){reset=true;Entry("STOPPED",Ended);}
        catch(Exception e){chat.Interrupt();Entry("STOPPED",e.Message+"\nConversation retained. Check partial edits.");}
        finally{
            Desktop.UnregisterHotKey(Handle,52);
            if(hotkey)Desktop.UnregisterHotKey(Handle,54);
            if(Background.Active&&VideoFeed.BorderKept)Entry("ACTIVITY","Windows kept the border around the captured window.");
            running=null;externalActive=Background.Active=false;
            if(forecast!=null){
                forecast.Pause();
                Entry("ACTIVITY",forecast.Summary);
                pausedForecast=paused?forecast:null;
                forecast=null;
            }
            var delta=chat.Total-before;
            meter.Text=$"{clock.Elapsed.TotalSeconds:F1} s   ·   {delta.Total:N0} this turn   ·   Session   {chat.Usage}";
            Entry("USAGE",$"{clock.Elapsed.TotalSeconds:F2} s   ·   {delta.Summary()}   ·   {delta.Calls} {(delta.Calls==1?"call":"calls")}   ·   {(chat.ModelTime-beforeWait).TotalSeconds:F2} s model time"+(paused?"   ·   in-flight usage may be missing":""));
            if(!began&&!resume&&input.TextLength==0)input.Text=typed;
            if(began&&chat.CutNotice is {} warning){
                paused=redirect=false;
                if(!reported)Entry("TRANSFER",warning);
            }
            if(reset){chat.Dispose();chat=null;}
            pause.Text=paused?"Resume":"Pause   F8";pause.Enabled=paused;
            send.AccessibleName="Send";hints.SetToolTip(send,"Send");input.Hint=paused?"Type a change…":Hint;
            status.Text=paused?"Paused":reset?"Session ended":"Ready for a follow-up";
            close.Text="End session";close.Enabled=true;
            provider.Enabled=chat==null;
            inference.Enabled=provider.Enabled&&provider.SelectedIndex==0;
            video.Enabled=duration.Enabled=input.Enabled=send.Enabled=modePicker.Enabled=cues.Enabled=autoMode.Enabled=autoContext.Enabled=background.Enabled=true;
            chrome.Enabled=!autoContext.Checked;
            draftCorrections.Enabled=AutoEstimate;
            // Never activate the desk or replay a queued redirect over a
            // person who has taken control of another application.
            yielded|=takeover?.Taken==true;
            if(yielded)redirect&=Desktop.InFront(Handle);
            bool keepTarget=yielded||(!reset&&leaveVisible!=0&&Desktop.InFront(leaveVisible));
            EndRun();
            if(quit)BeginInvoke(Close);
            else if(stowed)ActiveControl=input; // Nothing appears until it is opened.
            else if(!keepTarget){Front();input.Focus();}
            else if(!yielded)ActiveControl=input;
            if(paused&&redirect&&!quit)BeginInvoke(async()=>{if(paused&&redirect)await Submit();});
        }
    }
}
