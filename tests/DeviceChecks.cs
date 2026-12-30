using DeskPilot;
internal static class DeviceChecks
{
    sealed class Rig:IInteractionDevice
    {
        internal Point location=new(40,40);
        internal bool ready=true,partial;
        internal int holds,moves,releases,delivered;
        public DeviceSample Sense()=>new(location,ready);
        public void MoveTo(Point destination,CancellationToken stop){
            stop.ThrowIfCancellationRequested();
            moves++;location=destination;
        }
        public int Dispatch(ReadOnlySpan<Desktop.Input> events,CancellationToken stop){
            stop.ThrowIfCancellationRequested();
            int count=partial?events.Length-1:events.Length;
            foreach(var e in events[..count]){
                delivered++;
                if(e.Kind==1)holds+=(e.KeyFlags&2)==0?1:-1;
                else if(e.MouseFlags==2)holds++;
                else if(e.MouseFlags==4)holds--;
            }
            return count;
        }
        public void ReleaseOwned(){holds=0;releases++;}
    }
    internal static void Run(){
        static bool Refused(Action action){
            try{action();return false;}catch(Handoff){return true;}
        }
        var rig=new Rig();
        var link=new DeviceLink(rig,default);
        var p=new Point(43,47);
        link.Move(rig.location,p);
        var key=new Desktop.Input{Kind=1,Key=65,Character=30};
        var up=key;up.KeyFlags=2;
        link.Send(p,[key,up,new(){MouseFlags=2},new(){MouseFlags=4},new(){MouseFlags=0x800,Wheel=-120}]);
        Checks.Check(rig.moves==1&&rig.location==p&&rig.delivered==5&&rig.holds==0,"device adapter sends movement, key, button and wheel signals once");
        link.Send(p,[key]);
        Checks.Check(Refused(()=>link.Move(new(43,50),p))&&rig.holds==0&&rig.moves==1,"sensor discrepancy releases the held key and blocks travel");
        Checks.Check(Refused(()=>link.Send(p,[key]))&&rig.delivered==6,"failed device stays latched off for the request");
        link=new DeviceLink(rig,default);
        rig.partial=true;
        Checks.Check(Refused(()=>link.Send(p,[key,up]))&&rig.holds==0&&rig.delivered==7,"partial dispatch releases the held key without replay");
        rig.ready=false;link=new DeviceLink(rig,default);
        Checks.Check(Refused(()=>link.Send(p,[key]))&&rig.delivered==7,"not-ready sensor prevents delivery");
        using var cancel=new CancellationTokenSource();
        rig.ready=true;rig.partial=false;link=new DeviceLink(rig,cancel.Token);
        link.Send(p,[new(){MouseFlags=2}]);cancel.Cancel();
        bool stopped=false;
        try{link.Move(p,new(99,77));}catch(OperationCanceledException){stopped=true;}
        Checks.Check(stopped&&rig.holds==0&&rig.location==p,"cancellation aborts a physical drag and releases the gripper");
        foreach(bool fast in new[]{true,false}){
            var broken=new Rig{partial=true};
            var bridge=new DeviceLink(broken,default);
            var receipt=ClickReceipt.Create("Click the first item once, then verify it.",false)!;
            void Press()=>Desktop.DeliverPress(receipt,2,4,b=>bridge.Send(broken.location,b),
                fast?null:new HumanInput(42),false,default).GetAwaiter().GetResult();
            Checks.Check(Refused(Press)&&receipt.Pending&&Refused(Press)&&!receipt.Delivered&&
                broken.delivered==(fast?1:0)&&broken.holds==0&&broken.releases>=1,
                $"partial device press prevents replay and releases owned holds, robot={fast}");
        }
        var robot=new Desktop(default,Pace.Robot,device:rig);
        robot.ReleaseDevice();
        Checks.Check(robot.Human==null&&rig.holds==0,"Robot uses the guarded device without human timing");
        bool reject=false;
        try{_ = new Desktop(default,Pace.Balanced,device:rig);}catch(ArgumentException){reject=true;}
        Checks.Check(reject,"device injection cannot change Balanced mode");
    }
}
