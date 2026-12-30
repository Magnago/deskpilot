using DeskPilot;
using System.Windows.Automation;
using static Checks;

internal static class DropRoomChecks
{
    internal static void Run(){
        var window=new Rectangle(-900,-120,850,600);
        var from=new Point(-813,155);
        var end=new Point(-250,130);
        var source=new Desktop.Field(false,false,false,false,4,new(-870,120,90,80),"4.1",false){DragItem=true};
        var folder=source with{Identity=7,RuntimeId="4.2",Area=new(-350,50,200,160)};
        Rectangle? Room(Desktop.Field target)=>Desktop.DropRoom(window,source,target,from,end,false);
        Check(new[]{ControlType.TreeItem,ControlType.TabItem,ControlType.ListItem}.All(Desktop.DragItemType)&&
            !new[]{ControlType.Document,ControlType.Text,ControlType.Edit,ControlType.Slider,ControlType.List,
                ControlType.DataItem,ControlType.Pane,ControlType.Window,ControlType.Button,ControlType.Hyperlink}
                .Any(Desktop.DragItemType),"drag tolerance limited to individual tree, list and tab items");
        var broad=Room(folder);
        Check(broad==new Rectangle(-330,50,160,160),"drag margin from shortest edge on negative monitor coordinates");
        Check(Room(folder with{Area=new(-280.7,50,120,160)})?.Width==60,
            "fractional margins round inward");
        Check(Room(folder with{Area=new(-266,50,200,160)})==null&&Room(folder with{Area=new(-350,50,130,30)})==null&&
            Room(folder with{Area=new(-350,50,410,160)})==null,"edge, outside, clipped destinations retain timing");
        Check(Desktop.DropRoom(window,null,folder,from,end,false)==null&&
            Desktop.DropRoom(window,source,folder,from,end,true)==null&&
            Desktop.DropRoom(window,source,folder,new Point(-800,10),end,false)==null,
            "no shortcut for a missing source, resize or displaced item");
        Check(Room(folder with{Area=new(-780,50,630,160)})!=null&&
            Room(folder with{Area=new(-781,50,631,160)})==null,"adjoining items can share a border but not an interior");
        foreach(var invalid in new[]{folder with{RuntimeId=""},folder with{Identity=0},folder with{RuntimeId="window:7"},
            folder with{RuntimeId=source.RuntimeId},folder with{DragItem=false},folder with{Sensitive=true},
            folder with{Edit=true},folder with{Multiline=true},folder with{Link=true},folder with{Button=true},
            folder with{Address=true},folder with{PlainEdit=true},folder with{WritableDocument=true}}){
            Check(Room(invalid)==null,"uncertain or protected destination retains full drag timing");
        }
        Check(Desktop.DropRoom(window,source with{Edit=true},folder,from,end,false)==null&&
            Desktop.DropRoom(window,source with{DragItem=false},folder,from,end,false)==null,
            "editor and unknown sources are excluded");
        HumanInput.Path Plan(int seed,Rectangle? room,Point start,string goal="Move the card",bool recovery=false){
            var s=new SessionBehavior(seed,()=>1000);
            s.Begin(goal,false);
            if(recovery)s.Trouble(RecoveryCause.Interrupted);
            return s.Hands.Pointer(start,end,true,room);
        }
        bool unchanged=true,controlled=true,shorter=true,precise=true,feedback=true;
        for(int i=0;i<128;i++){
            var normal=Plan(i,null,from);
            var quick=Plan(i,broad,from);
            var middle=Plan(i,new Rectangle(end.X-50,end.Y-50,100,100),from);
            shorter&=quick.Milliseconds<middle.Milliseconds&&middle.Milliseconds<normal.Milliseconds;
            precise&=Plan(i,broad,from,"Move carefully").Milliseconds==Plan(i,null,from,"Move carefully").Milliseconds&&
                Plan(i,broad,from,recovery:true).Milliseconds==Plan(i,null,from,recovery:true).Milliseconds;
            controlled&=quick.Kind==StrokeKind.Sweep&&quick.Segments.Length==1&&quick.Start==from&&quick.End==end;
            for(int k=0;k<=32;k++)unchanged&=normal.At(k/32d)==quick.At(k/32d);
            foreach(int d in new[]{81,100,135,159,160,161,330}){
                Point start=new(end.X-d,end.Y);
                var path=Plan(i,broad,start);
                feedback&=path.Milliseconds>=205&&path.End==end&&path.Segments.Length==1;
            }
        }
        Check(shorter,"broad interior speeds up a routine drag progressively");
        Check(controlled&&unchanged,"exact geometry and braking retained without overshoot");
        Check(precise,"precision requests and recovery keep full transit time");
        Check(feedback,"direct and curved drags preserve the live feedback window");
    }
}
