using DeskPilot;
using System.Drawing;
using static Checks;

// Decisions only. Nothing here moves the real mouse or installs a hook.
internal static class SharedMouseChecks
{
    const int Move=0x200,Down=0x201,Up=0x202,Right=0x204,Wheel=0x20a;
    internal static async Task Run(){
        long now=10_000;var real=new Point(40,50);int pressed=0;
        using var mouse=new SharedMouse(()=>pressed++,()=>now,()=>real,p=>real=p,()=>false);
        Check(SharedMouse.Live==null,"the mouse is shared only during a run");
        mouse.Share();
        Check(SharedMouse.At==real,"sharing starts where the pointer is");
        Check(!mouse.Withhold(Move,new(90,90)),"the operator can move between steps");
        real=new(90,90);
        Check(SharedMouse.At==new Point(40,50),"operator movement does not change the planned position");
        using(var hold=new SharedMouse.Hold()){
            await hold.Take(default);
            Check(mouse.Holding&&mouse.Withhold(Move,new(5,5))&&mouse.Withhold(Down,new(5,5))&&mouse.Withhold(Wheel,new(5,5)),"operator input waits during a click");
            real=new(400,300);
            Check(SharedMouse.At==real,"the real position is checked during a click");
        }
        Check(real==new Point(90,90)&&SharedMouse.At==new Point(400,300),"the pointer returns to whoever is using it");
        Check(mouse.Withhold(Up,new(5,5))&&!mouse.Withhold(Up,new(5,5)),"a withheld press has no stray release");
        now+=5000;
        using(var hold=new SharedMouse.Hold()){await hold.Take(default);real=new(10,20);}
        Check(real==new Point(10,20),"the pointer stays when nobody is using the mouse");
        Check(!mouse.Withhold(Down,new(7,7))&&mouse.Clicks==1,"an ordinary click goes through");
        Check(!mouse.Settled(0),"a click is not over while the button is down");
        var waiting=new SharedMouse.Hold();
        var take=waiting.Take(default);
        await Task.Delay(40);
        Check(!take.IsCompleted&&!mouse.Holding,"a step waits while the operator is dragging");
        Check(!mouse.Withhold(Up,new(7,7)),"the release of that drag goes through");
        await take.WaitAsync(TimeSpan.FromSeconds(3));
        Check(mouse.Holding,"the step continues after the release");
        now+=SharedMouse.Longest+1;
        Check(!mouse.Withhold(Move,new(8,8))&&!mouse.Withhold(Right,new(8,8))&&!mouse.Withhold(0x205,new(8,8)),"a hold always ends by itself");
        waiting.Dispose();
        using(var keys=new SharedMouse.Hold()){
            await keys.Take(default,move:false);
            Check(!mouse.Withhold(Move,new(9,9))&&mouse.Withhold(Down,new(9,9))&&mouse.Withhold(Up,new(9,9)),"typing only holds back clicks");
        }
        using(var entry=new SharedMouse.Hold()){
            await entry.Take(default,move:false);
            using(var click=new SharedMouse.Hold()){await click.Take(default);real=new(222,111);}
            Check(SharedMouse.At==new Point(222,111)&&!mouse.Withhold(Move,new(1,1))&&mouse.Withhold(Down,new(1,1))&&mouse.Withhold(Up,new(1,1)),"clicks wait from a click until its text is typed, movement does not");
        }
        Check(!mouse.Holding,"nothing is held after the text");
        var badge=new Rectangle(106,105,236,42);
        mouse.Button(badge);
        Check(mouse.Withhold(Down,new(150,120))&&pressed==1&&mouse.Withhold(Up,new(150,120)),"a click on the badge pauses and does not reach the page");
        real=new(150,120);
        using(var borrowed=new SharedMouse.Hold()){
            await borrowed.Take(default);real=new(500,400);
            Check(mouse.Withhold(Down,real)&&pressed==2&&mouse.Withhold(Up,real),"a click on the badge counts while a step borrows the pointer");
        }
        pressed=1;
        Check(!mouse.Withhold(Down,new(150,190))&&pressed==1&&!mouse.Withhold(Up,new(150,190)),"clicks beside the badge are ordinary");
        using var cancel=new CancellationTokenSource(60);bool ended=false;
        try{await mouse.Quiet(400,cancel.Token);}catch(OperationCanceledException){ended=true;}
        Check(!mouse.Settled(400),"a click that may still change the front window is remembered");
        now+=500;await mouse.Quiet(400,default).WaitAsync(TimeSpan.FromSeconds(3));
        Check(mouse.Settled(400),"a finished click is settled");
        Check(ended,"returning to the task waits until the operator has finished clicking");
        // A human pace.
        using(var slow=new SharedMouse.Hold()){
            await slow.Take(default);
            for(int i=0;i<4;i++){now+=SharedMouse.Longest-500;mouse.Renew();}
            Check(mouse.Withhold(Move,new(3,3)),"a slow step keeps the mouse while it makes progress");
            now+=SharedMouse.Longest;mouse.Renew();
            Check(!mouse.Withhold(Move,new(3,3)),"a hold that ended stays ended");
        }
        now+=5000;
        var rest=SharedMouse.At;real=rest;
        Check(mouse.Drift(new(rest.X+4,rest.Y+2))&&real==new Point(rest.X+4,rest.Y+2)&&SharedMouse.At==real,"a resting hand drifts when nobody uses the mouse");
        mouse.Withhold(Move,new(60,60));real=new(60,60);
        Check(!mouse.Drift(new(61,61))&&real==new Point(60,60),"the drift never fights the operator");
        now+=5000;
        Check(!mouse.Drift(new(61,61))&&real==new Point(60,60),"the drift stays off where the operator left the pointer");
        // Background mode: the hidden icons must stay reachable while text is typed.
        mouse.Passes=p=>p.Y>1000;
        using(var typing=new SharedMouse.Hold()){
            await typing.Take(default,move:false);
            int before=mouse.Clicks;
            Check(mouse.Withhold(Down,new(5,5))&&mouse.Withhold(Up,new(5,5))&&mouse.Clicks==before,"other clicks still wait for the text");
            Check(!mouse.Withhold(Down,new(5,1020))&&!mouse.Holding&&mouse.Clicks==before+1,"a click on the hidden icons gets through");
            Check(!mouse.Withhold(Up,new(5,1020))&&mouse.Holding,"the text keeps its protection afterwards");
        }
        Check(Background.TrayClass("Shell_TrayWnd")&&Background.TrayClass("TopLevelWindowForOverflowXamlIsland")&&!Background.TrayClass("Chrome_WidgetWin_1"),"only the taskbar and the hidden icons count as the tray");
        // The keyboard.
        const int Q=0x51,Shift=0xa0,Esc=0x1b,F8=0x77;
        now+=5000;nint frontWindow=7;bool deskpilot=false;int stops=0,lifted=0;var held=new HashSet<int>{Shift};
        using var board=new SharedKeyboard(()=>Interlocked.Increment(ref stops),()=>now,w=>w==frontWindow,()=>deskpilot,held.Contains,k=>{lifted++;held.Remove(k);});
        Check(!board.Withhold(true,Q)&&!board.Withhold(false,Q),"keys work until the task has a window");
        board.Follow(7);
        Check(board.Withhold(true,Q)&&board.Withhold(true,Q)&&board.Withhold(false,Q)&&!board.Withhold(false,Q),"keys never reach the task's window");
        Check(!board.Withhold(false,Shift),"a key held since before the run gets its release");
        Check(!board.Withhold(true,F8)&&stops==0&&!board.Withhold(true,Esc),"Esc and F8 always get through");
        for(int i=0;i<100&&Volatile.Read(ref stops)==0;i++)await Task.Delay(10);
        Check(Volatile.Read(ref stops)==1,"Esc stops the run");
        frontWindow=8;
        Check(board.Withhold(true,Q)&&board.Withhold(false,Q),"a window opened by the task is protected too");
        mouse.Withhold(Down,new(7,7));mouse.Withhold(Up,new(7,7));
        Check(!board.Withhold(true,Q),"typing works in another window the operator clicked on");
        frontWindow=7;
        Check(board.Withhold(true,Q)&&!board.Withhold(false,Q),"a key held while the task returns repeats no further and is released");
        deskpilot=true;
        Check(!board.Withhold(true,Q)&&!board.Withhold(false,Q),"typing in DeskPilot itself works");
        deskpilot=false;
        var pause=board.Quiet(900,default);await Task.Delay(50);
        Check(!pause.IsCompleted,"the task waits while somebody types elsewhere");
        now+=901;await pause.WaitAsync(TimeSpan.FromSeconds(3));
        frontWindow=8;board.Withhold(true,Shift);held.Add(Shift);frontWindow=7;
        var let=board.Released(default);await Task.Delay(50);
        Check(!let.IsCompleted&&lifted==0,"a held Shift is waited for");
        now+=2001;await let.WaitAsync(TimeSpan.FromSeconds(3));
        Check(lifted==1,"a Shift that stays down cannot change what is typed");
        mouse.Dispose();
        Check(SharedMouse.Live==null,"the mouse is released after a run");
    }
}
