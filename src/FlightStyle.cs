using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
namespace DeskPilot;

// All distances in the glyphs below are in a 24-unit view box.
static class Flight
{
    public static Color Hex(int rgb)=>Color.FromArgb(255,Color.FromArgb(rgb));
    public static Color Shell=>Look.Role(0);
    public static Color Base=>Shell;
    public static Color Tile=>Look.Role(1);
    public static Color Edge=>Look.Role(2);
    public static Color Ink=>Look.Role(3);
    public static Color Soft=>Look.Role(4);
    public static Color Dim=>Look.Role(5);
    public static Color Violet=>Look.Role(6);
    public static Color Sky=>Look.Role(7);
    public static Color Active=>Look.Role(8);
    public static Color Rose=>Look.Role(9);
    public static Color Mint=>Look.Role(10);
    public static Font Face(float size,bool heavy=false)=>new(heavy?"Segoe UI Semibold":"Segoe UI",size,FontStyle.Regular,GraphicsUnit.Point);
    public static GraphicsPath Round(RectangleF box,float radius){
        var p=new GraphicsPath();
        float d=Math.Max(.5f,Math.Min(radius*2,Math.Min(box.Width,box.Height)));
        p.AddArc(box.Left,box.Top,d,d,180,90);
        p.AddArc(box.Right-d,box.Top,d,d,270,90);
        p.AddArc(box.Right-d,box.Bottom-d,d,d,0,90);
        p.AddArc(box.Left,box.Bottom-d,d,d,90,90);p.CloseFigure();
        return p;
    }
    public static void Fill(Graphics g,RectangleF rect,float radius,Color color){
        using var shape=Round(rect,radius);using var b=new SolidBrush(color);g.FillPath(b,shape);
    }
    public static void Plane(Graphics g,RectangleF box){
        var save=g.Save();g.TranslateTransform(box.X,box.Y);g.ScaleTransform(box.Width/32,box.Height/32);
        g.SmoothingMode=SmoothingMode.AntiAlias;
        using var upper=new LinearGradientBrush(new PointF(3,10),new PointF(26,1),Hex(0x5cd8fa),Hex(0xeae6ff));
        using var lower=new LinearGradientBrush(new PointF(16,12),new PointF(22,30),Hex(0xb8a4ff),Hex(0x7760ff));
        using var fold=new SolidBrush(Hex(0x6565d2));
        using var tail=new SolidBrush(Hex(0x96a2ff));
        g.FillPolygon(fold,new PointF[]{new(9,18),new(29,3),new(17,21),new(9,28)});
        g.FillPolygon(tail,new PointF[]{new(9,28),new(12,19),new(18,21)});
        using var a=new GraphicsPath();
        a.AddLine(2,13,28,2);a.AddBezier(28,2,29,1.6f,30,2,29.6f,3);
        a.AddLine(29.6f,3,9.3f,18);a.AddLine(9.3f,18,2,15.5f);a.AddBezier(2,15.5f,.5f,15,.5f,13.6f,2,13);
        g.FillPath(upper,a);
        using var b=new GraphicsPath();
        b.AddLine(12,19.5f,29.6f,3);b.AddLine(29.6f,3,23.9f,28);
        b.AddBezier(23.9f,28,23.6f,29.7f,22.6f,30,21.4f,28.8f);b.AddLine(21.4f,28.8f,12,19.5f);
        g.FillPath(lower,b);g.Restore(save);
    }
    [DllImport("user32.dll")] static extern bool DestroyIcon(nint h);
    public static Icon AppIcon(){
        using var b=new Bitmap(64,64);
        using(var g=Graphics.FromImage(b)){g.SmoothingMode=SmoothingMode.AntiAlias;Fill(g,new(0,0,64,64),16,Hex(0x1c1c28));Plane(g,new(7,8,50,50));}
        var h=b.GetHicon();
        try{using var i=Icon.FromHandle(h);return (Icon)i.Clone();}finally{DestroyIcon(h);}
    }
    public static void Glyph(Graphics g,string kind,RectangleF r,Color color){
        var save=g.Save();
        g.SmoothingMode=SmoothingMode.AntiAlias;g.TranslateTransform(r.X,r.Y);g.ScaleTransform(r.Width/24f,r.Height/24f);
        using var p=new Pen(color,1.8f){LineJoin=LineJoin.Round,StartCap=LineCap.Round,EndCap=LineCap.Round};
        using var b=new SolidBrush(color);
        switch(kind){
            case "send":
                p.Width=2.25f;g.DrawLine(p,12,20,12,4);g.DrawLines(p,new PointF[]{new(5,11),new(12,4),new(19,11)});break;
            case "chat":
                using(var path=new GraphicsPath()){
                    path.AddLine(4,20,4,16);path.AddBezier(4,16,-1,9,5,3,12,3);
                    path.AddBezier(12,3,24,3,25,19,12,19);path.AddLine(12,19,8,18.4f);path.CloseFigure();g.DrawPath(p,path);
                }
                for(int j=0;j<3;j++)g.FillEllipse(b,7+j*4,10,2,2);break;
            case "tune":
                g.DrawLine(p,3,7,6,7);g.DrawLine(p,12,7,21,7);g.DrawEllipse(p,6,4,6,6);
                g.DrawLine(p,3,17,12,17);g.DrawLine(p,18,17,21,17);g.DrawEllipse(p,12,14,6,6);break;
            case "min":g.DrawLine(p,5,12,19,12);break;
            case "quit":g.DrawLine(p,6,6,18,18);g.DrawLine(p,6,18,18,6);break;
            case "up":g.DrawLines(p,new PointF[]{new(5,15),new(12,8),new(19,15)});break;
            case "check":p.Width=2.2f;g.DrawLines(p,new PointF[]{new(4,13),new(9.5f,18.5f),new(20,6.5f)});break;
            case "copy":
                using(var box=Round(new(8,8,12,13),2))g.DrawPath(p,box);
                g.DrawLines(p,new PointF[]{new(4,15),new(4,4),new(15,4)});break;
        }
        g.Restore(save);
    }
}

internal sealed class FlightButton:Button
{
    readonly string glyph;
    readonly bool soft;
    bool hot,down,selected,accent;
    [System.ComponentModel.DefaultValue(false)]
    internal bool Selected{get=>selected;set{selected=value;Invalidate();}}
    [System.ComponentModel.DefaultValue(false)]
    internal bool Accent{get=>accent;set{accent=value;Invalidate();}}
    public FlightButton(string text,string glyph="",bool soft=false){
        Text=text;this.glyph=glyph;this.soft=soft;
        FlatStyle=FlatStyle.Flat;FlatAppearance.BorderSize=0;
        BackColor=Flight.Shell;ForeColor=Flight.Soft;Cursor=Cursors.Hand;Font=Flight.Face(10,true);
        DoubleBuffered=true;UseVisualStyleBackColor=false;
        if(glyph!="")AccessibleName=text;
    }
    protected override void OnMouseEnter(EventArgs e){hot=true;Invalidate();base.OnMouseEnter(e);}
    protected override void OnMouseLeave(EventArgs e){hot=down=false;Invalidate();base.OnMouseLeave(e);}
    protected override void OnMouseDown(MouseEventArgs e){down=true;Invalidate();base.OnMouseDown(e);}
    protected override void OnMouseUp(MouseEventArgs e){down=false;Invalidate();base.OnMouseUp(e);}
    protected override void OnPaint(PaintEventArgs e){
        var g=e.Graphics;g.Clear(BackColor);g.SmoothingMode=SmoothingMode.AntiAlias;
        float d=DeviceDpi/96f;
        var r=new RectangleF(1,1,Width-2,Height-2);
        var tone=Enabled?(Selected?Flight.Violet:hot?Flight.Ink:ForeColor):Look.Pick(0x71738a,0x9b99ae);
        if(glyph=="send"||Accent){
            using var grad=new LinearGradientBrush(r,Enabled?(hot?Look.Pick(0xf5f5ff,0xab9bff):Look.Pick(0xd8ceff,0x907cf6)):Flight.Edge,
                Enabled?(down?Look.Pick(0x8370ef,0x4f38c4):Look.Pick(0xa294ff,0x6249dc)):Flight.Tile,55);
            using var s=Flight.Round(r,glyph=="send"?r.Height:9*d);g.FillPath(grad,s);
            tone=Enabled?Flight.Base:Flight.Dim;
        }else if(Selected||soft||hot&&Enabled){
            Flight.Fill(g,r,glyph!=""?r.Height/2:10*d,Selected?Flight.Active:down?Flight.Edge:hot&&Enabled?Look.Pick(0x303143,0xe9e6f5):Flight.Tile);
        }
        if(glyph!=""){
            float side=Math.Min(21*d,Height*(glyph=="send"?.56f:.62f));
            Flight.Glyph(g,glyph,new((Width-side)/2,(Height-side)/2+(down?1:0),side,side),tone);
        }else TextRenderer.DrawText(g,Text,Font,ClientRectangle,tone,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPrefix|TextFormatFlags.EndEllipsis);
        if(Focused&&ShowFocusCues){
            using var border=new Pen(Flight.Sky,1.5f*d);
            using var path=Flight.Round(new RectangleF(2,2,Width-4,Height-4),glyph=="send"?Height:9*d);
            g.DrawPath(border,path);
        }
    }
}

// Keep the native popup, keyboard navigation and accessibility tree.
internal sealed class FlightPicker:ComboBox
{
    public FlightPicker(){
        DropDownStyle=ComboBoxStyle.DropDownList;
        if(SystemInformation.HighContrast)return;
        DrawMode=DrawMode.OwnerDrawFixed;
        FlatStyle=FlatStyle.Flat;
        Font=Flight.Face(10,true);
        BackColor=Flight.Base;ForeColor=Flight.Ink;
        SetStyle(ControlStyles.UserPaint|ControlStyles.OptimizedDoubleBuffer,true);
        ItemHeight=Font.Height+8;
        SelectedIndexChanged+=(_,_)=>Invalidate();
        DropDown+=(_,_)=>Invalidate();
        DropDownClosed+=(_,_)=>Invalidate();
        GotFocus+=(_,_)=>Invalidate();
        LostFocus+=(_,_)=>Invalidate();
    }
    protected override void OnDpiChangedAfterParent(EventArgs e){
        base.OnDpiChangedAfterParent(e);ItemHeight=Font.Height+8*DeviceDpi/96;
    }
    protected override void OnDrawItem(DrawItemEventArgs e){
        if(e.Index<0)return;
        bool selected=e.State.HasFlag(DrawItemState.Selected);
        using var fill=new SolidBrush(selected?Flight.Active:Flight.Tile);
        e.Graphics.FillRectangle(fill,e.Bounds);
        var area=e.Bounds;
        area.X+=8;
        TextRenderer.DrawText(e.Graphics,GetItemText(Items[e.Index]),Font,area,
            selected?Flight.Violet:ForeColor,TextFormatFlags.Left|TextFormatFlags.VerticalCenter);
    }
    protected override void OnPaint(PaintEventArgs e){
        var g=e.Graphics;
        g.Clear(BackColor);
        g.SmoothingMode=SmoothingMode.AntiAlias;
        float d=DeviceDpi/96f;
        var box=new RectangleF(1,1,Width-2,Height-2);
        var color=Enabled?Flight.Violet:Flight.Dim;
        Flight.Fill(g,box,10*d,Enabled?Flight.Active:Flight.Tile);
        using var stroke=new Pen(color,1.6f*d);
        if(Focused&&ShowFocusCues){
            using var path=Flight.Round(box,10*d);
            g.DrawPath(stroke,path);
        }
        var textArea=Rectangle.Round(new RectangleF(10*d,0,Width-32*d,Height));
        TextRenderer.DrawText(g,Text,Font,textArea,color,TextFormatFlags.VerticalCenter|TextFormatFlags.Left);
        float x=Width-16*d,y=Height/2f,sign=DroppedDown?-1:1;
        g.DrawLines(stroke,new PointF[]{new(x-4*d,y-2*d*sign),new(x,y+2*d*sign),new(x+4*d,y-2*d*sign)});
    }
}

internal sealed class ChoiceStrip:Panel
{
    readonly FlightButton[] buttons;
    int index;
    [System.ComponentModel.DefaultValue(0)]
    internal int SelectedIndex{get=>index;set{
        bool changed=index!=value;
        index=value;
        for(int i=0;i<buttons.Length;i++){
            buttons[i].Selected=i==index;
            buttons[i].AccessibleDescription=i==index?"Selected":"Not selected";
        }
        if(changed)SelectionChanged?.Invoke();
    }}
    internal event Action? SelectionChanged;
    public ChoiceStrip(string label,int initial,params string[] options){
        AccessibleName=label;BackColor=Flight.Base;DoubleBuffered=true;
        buttons=options.Select((text,i)=>{
            var b=new FlightButton(text){BackColor=Flight.Base,Font=Flight.Face(9.5f,true)};
            b.Click+=(_,_)=>SelectedIndex=i;return b;
        }).ToArray();
        Controls.AddRange(buttons);SelectedIndex=initial;
    }
    protected override void OnSizeChanged(EventArgs e){
        base.OnSizeChanged(e);
        if(buttons==null)return;
        for(int i=0;i<buttons.Length;i++){
            int l=Width*i/buttons.Length,r=Width*(i+1)/buttons.Length;
            buttons[i].SetBounds(l,0,r-l,Height);
        }
    }
}

// The native multiline edit hides its cue banner on focus. Retain the
// edit's normal caret, selection, IME handling and accessibility semantics.
internal sealed class PromptBox:TextBox
{
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal string Hint{
        set{AccessibleDescription=value;Invalidate();}
    }
    [System.Runtime.InteropServices.DllImport("user32.dll",CharSet=System.Runtime.InteropServices.CharSet.Unicode)]
    static extern nint SendMessage(nint window,int message,nint w,nint l);
    internal event Action? Scrolled;
    internal int FirstLine=>IsHandleCreated?(int)SendMessage(Handle,0xCE,0,0):0;
    internal int LineTotal=>IsHandleCreated?(int)SendMessage(Handle,0xBA,0,0):1;
    internal int LineHeight=>LineTotal>1?Math.Max(1,GetPositionFromCharIndex(GetFirstCharIndexFromLine(1)).Y-GetPositionFromCharIndex(0).Y):Font.Height;
    internal void ScrollLines(int lines){if(IsHandleCreated&&lines!=0){SendMessage(Handle,0xB6,0,lines);Scrolled?.Invoke();}}
    protected override void OnHandleCreated(EventArgs e){
        base.OnHandleCreated(e);
        SendMessage(Handle,0xD3,3,0); // The bar supplies its own margins.
    }
    protected override void WndProc(ref Message m){
        // Without a scroll bar the native control ignores the wheel.
        if(m.Msg==0x20A){ScrollLines((short)((long)m.WParam>>16)/-40);return;}
        base.WndProc(ref m);
        if(m.Msg is 0x100 or 0x102||m.Msg==0x200&&((long)m.WParam&1)!=0)Scrolled?.Invoke();
        if(m.Msg is not (0x000f or 0x0318) || TextLength!=0 || IsDisposed || !IsHandleCreated)return;
        using var g=m.Msg==0x318&&m.WParam!=0?Graphics.FromHdc(m.WParam):CreateGraphics();
        TextRenderer.DrawText(g,AccessibleDescription,Font,new Rectangle(1+3*DeviceDpi/96,0,Width-1-3*DeviceDpi/96,Height),Flight.Dim,
            TextFormatFlags.NoPrefix|TextFormatFlags.NoPadding|TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis);
    }
}

internal sealed class FlightSwitch:CheckBox
{
    public FlightSwitch(string label){
        Text=label;AccessibleName=label;Font=Flight.Face(10,true);
        Checked=true;AutoSize=false;BackColor=Flight.Base;
        DoubleBuffered=true;Cursor=Cursors.Hand;
    }
    protected override void OnPaint(PaintEventArgs e){
        var g=e.Graphics;g.Clear(BackColor);g.SmoothingMode=SmoothingMode.AntiAlias;
        int D(int n)=>(int)Math.Round(n*DeviceDpi/96f);
        int top=(Height-D(20))/2;
        var track=new Rectangle(1,top,D(34),D(20));
        Flight.Fill(g,track,D(10),Checked&&Enabled?Flight.Violet:Flight.Edge);
        using var fill=new SolidBrush(Checked?Flight.Shell:Flight.Soft);
        g.FillEllipse(fill,track.Left+D(Checked?17:3),top+D(3),D(14),D(14));
        TextRenderer.DrawText(g,Text,Font,new Rectangle(D(41),0,Width-D(41),Height),Enabled?Flight.Ink:Flight.Dim,
            TextFormatFlags.VerticalCenter|TextFormatFlags.NoPrefix|TextFormatFlags.EndEllipsis);
        if(ShowFocusCues&&Focused)ControlPaint.DrawFocusRectangle(g,ClientRectangle,Flight.Sky,Flight.Base);
    }
}
