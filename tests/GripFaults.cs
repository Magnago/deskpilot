using DeskPilot;

// No Desktop instance or Windows dispatch. Exercise the actual ownership,
// readiness and release path against a recording device and synthetic captures.
internal static class GripFaults
{
    sealed class Rig:IInteractionDevice
    {
        internal int downs,ups,aborts,moves,escapes;
        internal Point position=new(180,100);
        internal bool held,ready=true,failMove,failUp;
        public DeviceSample Sense()=>new(position,ready);
        public void MoveTo(Point target,CancellationToken stop){
            stop.ThrowIfCancellationRequested();
            if(failMove)throw new Handoff("Driver failed.");
            moves++;position=target;
        }
        public int Dispatch(ReadOnlySpan<Desktop.Input> commands,CancellationToken stop){
            foreach(var cmd in commands){
                if(cmd.Kind==1&&cmd.Key==27){escapes++;continue;}
                if(cmd.MouseFlags==2&&!held){held=true;downs++;}
                else if(cmd.MouseFlags==4&&held){
                    if(failUp)return 0;
                    held=false;ups++;
                }else throw new Exception("Unbalanced test input");
            }
            return commands.Length;
        }
        public void ReleaseOwned(){aborts++;held=false;}
    }
    internal static async Task<int> Run(){
        var target=new Desktop.Field(false,false,false,false,25,new(100,80,200,90),"5.1",false);
        var blind=target with{Identity=0,RuntimeId=""};
        if(!Desktop.SameDragTarget(target,target)||Desktop.SameDragTarget(target,target with{Identity=42})||
            Desktop.SameDragTarget(target,target with{RuntimeId="5.2"})||
            Desktop.SameDragTarget(target,target with{Area=new(102,80,200,90)})||Desktop.SameDragTarget(blind,blind))
            throw new Exception("Destination comparison");
        Console.WriteLine("PASS destination identity, replacement, displacement and unavailable provider");
        int cases=0;
        foreach(string fault in new[]{"ok","slow","foreign","inactive","missing","child","bounce","menu",
            "dropped","replace","stopped","takeover","operator","stale","cancelRace","feedback","movement","release","resize","lostResize","stuckResize"}){
            int boundaries=fault is "child" or "bounce" or "dropped" or "menu" or "replace" or "stopped" or
                "takeover" or "operator" or "stale" or "cancelRace" or "feedback"?4:1;
            for(int boundary=0;boundary<boundaries;boundary++){
                using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(4));
                var rig=new Rig();
                var link=new DeviceLink(rig,stop.Token);
                var owner=new Desktop.GripState(1,2,1,0);
                bool resize=fault is "resize" or "lostResize" or "stuckResize";
                var state=fault switch{
                    "foreign"=>new Desktop.GripState(1,22,4,0),
                    "inactive"=>owner with{Active=3},
                    "missing"=>new(1,0,0,0),
                    _ when resize=>owner with{Sizing=1},
                    _=>owner
                };
                int reads=0,polls=0;
                Desktop.GripState Read(){
                    reads++;
                    if(fault=="slow"&&reads<3)return new(1,0,0,0);
                    if(fault=="cancelRace"&&reads>boundary+1)throw new InteractionChangedException("User intervened");
                    var now=state;
                    if(fault=="bounce")state=owner;
                    return now;
                }
                var grip=new Desktop.Grip(1,Read,stop.Token);
                void Button(bool down)=>link.Send(rig.position,[new(){MouseFlags=down?2u:4u}]);
                void Cancel()=>link.Send(rig.position,[new(){Kind=1,Key=27},new(){Kind=1,Key=27,KeyFlags=2}]);
                async Task Journey(){
                    if(resize){
                        await grip.AwaitResize(()=>{
                            if(fault=="lostResize")state=state with{Sizing=0};
                            return ++polls>=3&&fault!="stuckResize";
                        });
                        return;
                    }
                    for(int i=0;i<=3;i++){
                        if(i==boundary){
                            switch(fault){
                                case "child":case "bounce":state=owner with{Capture=8};break;
                                case "menu":state=owner with{Active=4};break;
                                case "dropped":state=new(1,0,0,0);break;
                                case "stale":throw new StaleCapture("Lost view");
                                case "cancelRace":case "replace":throw new Reobserve("Different destination");
                                case "stopped":stop.Cancel();break;
                                case "operator":throw new OperatorIntervention("Control taken");
                                case "takeover":throw new InteractionChangedException("Manual input");
                                case "movement":rig.failMove=true;break;
                                case "release":rig.failUp=true;break;
                                case "feedback":rig.ready=false;break;
                            }
                        }
                        if(i==3)break; // final guard runs inside Grip.Run
                        grip.Guard();
                        link.Move(rig.position,new(215+40*i,105));
                    }
                }
                string result="ok";
                try{await grip.Run(Button,Journey,Cancel);}
                catch(Exception ex)when(ex is Reobserve or Handoff or OperationCanceledException or InteractionChangedException){
                    result=ex.GetType().Name;
                }
                bool valid=fault is "ok" or "slow" or "resize";
                int expectedMoves=fault is "ok" or "slow" or "release"?3:boundary;
                bool uncertain=fault is "stale" or "takeover" or "cancelRace" or "missing" or "foreign" or "inactive" or "child" or "bounce" or "menu" or "dropped" or "lostResize";
                if(fault=="operator"&&result!=nameof(OperatorIntervention))throw new Exception("Must return control to the operator");
                if(uncertain&&result!="Handoff")throw new Exception("Uncertain drag must stop the plan");
                if(rig.held||rig.downs!=1||rig.ups+(rig.aborts>0?1:0)!=1||rig.moves!=expectedMoves||
                    (result=="ok")!=valid||rig.escapes!=(fault is "replace" or "stuckResize"?2:0)||
                    fault=="resize"&&polls!=3)
                    throw new Exception($"Unsafe outcome {fault}/{boundary} {result} m={rig.moves} up={rig.ups} abort={rig.aborts} escape={rig.escapes}");
                Console.WriteLine($"PASS {fault} step={boundary} result={result} moves={rig.moves} up={rig.ups} abort={rig.aborts} escape={rig.escapes} held={rig.held}");
                cases++;
            }
        }
        Console.WriteLine($"Grip trials {cases}");
        return 0;
    }
}
