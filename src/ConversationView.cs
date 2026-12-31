using System.Runtime.InteropServices;
using System.Drawing.Drawing2D;
namespace DeskPilot;

internal sealed class ConversationView:Panel
{
    [DllImport("uxtheme.dll",CharSet=CharSet.Unicode)]
    internal static extern int SetWindowTheme(nint hwnd,string name,string? classes);
    readonly List<(RichTextBox body,bool user,string title)> rows=[];
    readonly Font tag=Flight.Face(9.6f,true);
    readonly Font copy=Flight.Face(11);
    public ConversationView(){
        BackColor=Flight.Base;DoubleBuffered=true;AutoScroll=true;AccessibleName="Conversation";
        HandleCreated+=(_,_)=>SetWindowTheme(Handle,Look.Scrollbars,null);
    }
    public void ClearMessages(){
        foreach(var row in rows)row.body.Dispose();
        rows.Clear();AutoScrollMinSize=Size.Empty;Invalidate();
    }
    public void Append(string type,string text){
        bool user=type is "YOU" or "RESUMING";
        var t=new RichTextBox{Font=copy,ReadOnly=true,DetectUrls=false,TabStop=true,ScrollBars=RichTextBoxScrollBars.None,
            BorderStyle=BorderStyle.None,BackColor=user?Flight.Active:Flight.Base,ForeColor=Flight.Ink,Text=user?text.Trim():Markup.Plain(text),
            AccessibleName=user?"You":type is "HAIKU" or "TERRA"?"DeskPilot":type,ShortcutsEnabled=true,WordWrap=true};
        t.MouseWheel+=(_,e)=>{
            if(e is HandledMouseEventArgs mouse)mouse.Handled=true;
            AutoScrollPosition=new(0,Math.Max(0,-AutoScrollPosition.Y-e.Delta));
        };
        rows.Add((t,user,type));
        Controls.Add(t);
        Arrange();
    }
    int D(float n)=>(int)Math.Round(n*DeviceDpi/96f);
    protected override void OnSizeChanged(EventArgs e){base.OnSizeChanged(e);if(rows!=null&&rows.Count>0)Arrange();}
    bool arranging;
    internal int MeasureHeight(int width){
        int height=D(8);
        foreach(var (t,user,_) in rows){
            int max=Math.Max(30,width-SystemInformation.VerticalScrollBarWidth-D(user?109:62));
            var m=TextRenderer.MeasureText(t.Text,copy,new Size(max,0),TextFormatFlags.TextBoxControl|TextFormatFlags.WordBreak|TextFormatFlags.NoPrefix);
            height+=m.Height+D(user?35:49);
            if(height>D(310))break;
        }
        return height+D(12);
    }
    internal void Arrange(){
        if(arranging||Width<100||Height<1)return;
        arranging=true;
        try{
            SuspendLayout();
            AutoScrollPosition=Point.Empty;
            int y=D(8),w=Width-SystemInformation.VerticalScrollBarWidth;
            foreach(var (t,user,_) in rows){
                int max=w-D(user?109:62);
                var m=TextRenderer.MeasureText(t.Text,copy,new Size(max,0),TextFormatFlags.TextBoxControl|TextFormatFlags.WordBreak|TextFormatFlags.NoPrefix);
                int width=user?Math.Min(max,m.Width+D(10)):max;
                t.SetBounds(user?w-width-D(18):D(39),y+D(user?10:28),Math.Max(1,width),D(28));
                int last=t.GetPositionFromCharIndex(t.TextLength).Y;
                t.Height=Math.Max(m.Height,last+t.Font.Height)+D(3);
                y=t.Bottom+D(user?22:18);
            }
            AutoScrollMinSize=new(0,y);
        }finally{ResumeLayout();arranging=false;}
        AutoScrollPosition=new(0,AutoScrollMinSize.Height);
        Invalidate();
    }
    protected override void OnPaint(PaintEventArgs e){
        base.OnPaint(e);var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;
        foreach(var (t,user,type) in rows){
            if(user){
                Flight.Fill(g,Rectangle.Inflate(t.Bounds,D(13),D(9)),D(15),Flight.Active);
            }else{
                int y=t.Top-D(26);
                Flight.Plane(g,new(D(8),y,D(21),D(21)));
                var label=type switch{"HAIKU"=>"DeskPilot","TERRA"=>"DeskPilot   ·   Terra","STOPPED"=>"Stopped","PAUSED"=>"Paused","CONNECT TAB"=>"Connect browser","TAB CONNECTED"=>"Connected","ACTIVITY"=>"Next step",_=>type};
                TextRenderer.DrawText(g,label,tag,new Point(t.Left-D(2),y+D(1)),type=="STOPPED"?Flight.Rose:Flight.Violet,TextFormatFlags.NoPrefix);
            }
        }
    }
    protected override void Dispose(bool disposing){
        if(disposing){tag.Dispose();copy.Dispose();}base.Dispose(disposing);
    }
}
