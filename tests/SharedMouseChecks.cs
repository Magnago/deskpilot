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
        Check(SharedMouse.Live==null,"Human mode keeps the usual pause on movement");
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
        mouse.Dispose();
        Check(SharedMouse.Live==null,"the mouse is released after a run");
    }
}
