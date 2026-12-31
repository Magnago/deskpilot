using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
namespace DeskPilot;

// How an answer looks, without a window. One line of text makes a small caption.
// Longer answers get a header, smaller type and a scrolling body.
internal sealed class Card:IDisposable
{
    internal static Color Ink=>Look.Pick(0xe6e6f5,0x26253a);
    internal static Color Strong=>Look.Pick(0xffffff,0x12111f);
    internal static Color Accent=>Look.Pick(0xb5a6ff,0x6a52e5);
    internal static Color Code=>Look.Pick(0xcfc4ff,0x4a37ad);
    internal static Color Chip=>Color.FromArgb(Look.Light?26:40,Look.Pick(0xa593ff,0x6a52e5));
    internal static Color Quiet=>Look.Pick(0xbcbed2,0x5a5873);
    internal static Color Alert=>Look.Pick(0xffabbd,0xc2385a);
    // Guide marks sit on the page itself, so they keep one colour and a white casing.
    internal static readonly Color Mark=Flight.Hex(0x6a52e5);
    internal enum Spot { None, Copy, Close }
    readonly RichText text;
    readonly Bitmap page;
    readonly float scale;
    readonly bool caption;
    internal Size Size{get;}
    internal Rectangle CopyButton{get;}
    internal Rectangle CloseButton{get;}
    internal Rectangle Body{get;}
    internal int Overflow=>Math.Max(0,page.Height-Body.Height);
    internal bool Caption=>caption;
    internal float Radius=>caption?Math.Min(Size.Height/2f,22*scale):20*scale;

    internal Card(string answer,float scale,Size room,bool notice=false){
        this.scale=scale;
        Color? tone=notice?Alert:null;
        int D(float n)=>(int)Math.Round(n*scale);
        int widest=Math.Max(D(200),room.Width-D(32));
        // A lone sentence reads like a subtitle. Try that first.
        RichText? line=null;
        if(answer.Length<=170&&!answer.Trim().Contains('\n')){
            line=new RichText(answer,19*scale,Math.Min(D(430),widest-D(134)),tone);
            if(line.Lines>3){line.Dispose();line=null;}
            else line=Balance(line,answer,19*scale,tone);
        }
        caption=line!=null;
        text=line??new RichText(answer,15.5f*scale,Math.Min(D(456),widest-D(48)),tone);
        int pad=D(4);
        page=new Bitmap((int)Math.Ceiling(text.Width)+2*pad,(int)Math.Ceiling(text.Height)+D(2),System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
        using(var g=Graphics.FromImage(page))text.Paint(g,new(pad,0));
        if(caption){
            int high=page.Height+D(25);
            Size=new(D(54)-pad+page.Width+D(notice?52:83),high);
            Body=new(D(54)-pad,D(14),page.Width,page.Height);
        }else{
            int high=Math.Min(page.Height,Math.Min(D(440),room.Height*6/10));
            Size=new(Math.Max(D(300),page.Width+D(48)-2*pad),D(52)+high+D(20));
            // A cut answer runs on towards the edge of the card and dissolves there.
            Body=new(D(24)-pad,D(52),page.Width,page.Height>high?high+D(12):high);
        }
        int top=caption?Math.Min(D(12),(Size.Height-D(30))/2):D(11);
        CloseButton=new(Size.Width-D(42),top,D(30),D(30));
        CopyButton=notice?Rectangle.Empty:new(CloseButton.X-D(31),top,D(30),D(30));
    }
    // The narrowest width with the same number of lines, so no word is left alone on the last.
    static RichText Balance(RichText line,string answer,float size,Color? tone){
        if(line.Lines==1)return line;
        int lines=line.Lines;float low=line.Width/2,high=line.Width;
        for(int i=0;i<7;i++){
            float mid=(low+high)/2;
            var next=new RichText(answer,size,mid,tone);
            if(next.Lines==lines&&next.Width<=mid+1){line.Dispose();line=next;high=mid;}
            else{next.Dispose();low=mid;}
        }
        return line;
    }
    internal Spot At(Point p)=>CloseButton.Contains(p)?Spot.Close:CopyButton.Contains(p)?Spot.Copy:Spot.None;

    internal static void Paper(Graphics g,RectangleF box,float radius,float scale,Color? tint=null,double body=1){
        g.SmoothingMode=SmoothingMode.AntiAlias;
        Color top=tint??Color.FromArgb((int)(252*body),Look.Pick(0x262636,0xffffff)),bottom=tint??Color.FromArgb((int)(250*body),Look.Pick(0x1b1b27,0xf1efff));
        using(var shape=Flight.Round(box,radius))
        using(var fill=new LinearGradientBrush(RectangleF.Inflate(box,1,1),top,bottom,68f))g.FillPath(fill,shape);
        var rim=RectangleF.Inflate(box,-.5f*scale,-.5f*scale);
        using var line=new Pen(Look.Light?Color.FromArgb(64,72,58,150):Color.FromArgb(120,132,122,196),scale);
        using var outline=Flight.Round(rim,radius-.5f*scale);
        g.DrawPath(line,outline);
    }
    internal static void Shadow(Graphics g,RectangleF box,float radius,float scale){
        g.SmoothingMode=SmoothingMode.AntiAlias;
        // A wide soft shadow below, and a fine one that draws the edge.
        for(int i=15;i>=0;i--){
            float grow=(i*1.55f-7)*scale;
            var soft=RectangleF.Inflate(box,grow,grow);soft.Offset(0,10*scale);
            Flight.Fill(g,soft,Math.Max(1,radius+grow),Color.FromArgb(1+(15-i)/4,20,18,42));
        }
        for(int i=2;i>=0;i--){
            var fine=RectangleF.Inflate(box,i*.8f*scale,i*.8f*scale);fine.Offset(0,scale);
            Flight.Fill(g,fine,radius+i*.8f*scale,Color.FromArgb(11,20,18,42));
        }
    }
    internal void Paint(Graphics g,int scroll=0,Spot hot=Spot.None,bool copied=false,bool near=false,double body=1){
        float D(float n)=>n*scale;
        Paper(g,new(0,0,Size.Width,Size.Height),Radius,scale,null,body);
        if(caption){
            float side=D(23);
            Flight.Plane(g,new(D(20),D(14)+(text.LineHeight-side)/2,side,side));
        }else{
            Flight.Plane(g,new(D(22),D(16),D(21),D(21)));
            using var name=new Font("Segoe UI Semibold",13.5f*scale,FontStyle.Regular,GraphicsUnit.Pixel);
            using var tone=new SolidBrush(Quiet);
            RichText.Prepare(g);
            using var mid=new StringFormat{LineAlignment=StringAlignment.Center};
            g.DrawString("DeskPilot",name,tone,new RectangleF(D(48),D(11),D(150),D(31)),mid);
        }
        if(Overflow==0)g.DrawImageUnscaled(page,Body.Location);
        else{
            using(var part=Part(scroll))g.DrawImageUnscaled(part,Body.Location);
            var thumb=Thumb(scroll);
            Flight.Fill(g,thumb,D(2),near?Accent:Color.FromArgb(150,Quiet));
        }
        if(!CopyButton.IsEmpty)Button(g,CopyButton,copied?"check":"copy",hot==Spot.Copy,copied);
        Button(g,CloseButton,"quit",hot==Spot.Close,false);
    }
    RectangleF Thumb(int scroll){
        float track=Body.Height-14*scale,size=Math.Max(28*scale,track*Body.Height/page.Height);
        return new(Size.Width-11*scale,Body.Y+2*scale+(track-size)*scroll/Math.Max(1,Overflow),4*scale,size);
    }
    // The strip beside the text scrolls. Everything else moves the card.
    internal bool OnTrack(Point p)=>Overflow>0&&p.X>=Size.Width-(int)(19*scale)&&p.Y>=Body.Y&&p.Y<=Body.Bottom;
    internal int ScrollAt(int y,int scroll,int from){
        float room=Body.Height-14*scale-Thumb(0).Height;
        return Math.Clamp(from+(int)((y-scroll)*Overflow/Math.Max(1,room)),0,Overflow);
    }
    // The visible part of a long answer. The words themselves dissolve at a cut edge.
    Bitmap Part(int scroll){
        var part=page.Clone(new Rectangle(0,scroll,page.Width,Body.Height),page.PixelFormat);
        int top=scroll==0?0:(int)(28*scale),bottom=scroll>=Overflow?0:(int)(46*scale),rest=(int)(5*scale);
        var data=part.LockBits(new(Point.Empty,part.Size),System.Drawing.Imaging.ImageLockMode.ReadWrite,part.PixelFormat);
        try{
            var row=new byte[part.Width*4];
            for(int y=0;y<part.Height;y++){
                double keep=Math.Clamp(Math.Min(top==0?1:(double)(y-rest)/(top-rest),bottom==0?1:(double)(part.Height-y-rest)/(bottom-rest)),0,1);
                if(keep>=1)continue;
                keep*=keep*(3-2*keep);
                Marshal.Copy(data.Scan0+y*data.Stride,row,0,row.Length);
                for(int i=0;i<row.Length;i++)row[i]=(byte)(row[i]*keep);
                Marshal.Copy(row,0,data.Scan0+y*data.Stride,row.Length);
            }
        }finally{part.UnlockBits(data);}
        return part;
    }
    void Button(Graphics g,Rectangle box,string glyph,bool hot,bool on){
        if(hot)Flight.Fill(g,box,box.Height/2f,Color.FromArgb(Look.Light?28:44,Accent));
        float side=(glyph=="quit"?19:17)*scale;
        Flight.Glyph(g,glyph,new(box.X+(box.Width-side)/2,box.Y+(box.Height-side)/2,side,side),on||hot?Accent:Quiet);
    }
    public void Dispose(){text.Dispose();page.Dispose();}

    // Where the card hides the least. Looks only at how busy the pixels are, on this
    // computer, and keeps nothing. The caller owns the picture.
    internal static Point Clear(Bitmap? view,Rectangle work,Size size,Rectangle bar,int margin){
        int[] xs=[work.Right-margin-size.Width,work.Left+margin,work.Left+(work.Width-size.Width)/2];
        int[] ys=[work.Top+margin,work.Top+(work.Height-size.Height)/2,work.Bottom-margin-size.Height];
        var keep=Rectangle.Inflate(bar,margin/2,margin/2);
        var best=new Point(Math.Max(work.Left,xs[0]),Math.Max(work.Top,ys[2]));
        double least=double.MaxValue;
        for(int i=0;i<3;i++)for(int j=0;j<3;j++){
            var box=new Rectangle(new(Math.Max(work.Left,xs[i]),Math.Max(work.Top,ys[j])),size);
            // Prefer the right side, and the middle of the screen least of all.
            double cost=i*.6+Math.Abs(j-1)*.15+(i==2?1.2:0)+(i==2&&j==1?2:0);
            if(box.IntersectsWith(keep))cost+=1000;
            if(view!=null)cost+=Detail(view,new(box.X-work.X,box.Y-work.Y,box.Width,box.Height));
            if(cost<least){least=cost;best=box.Location;}
        }
        return best;
    }
    // Average change between neighbouring pixels, on a sparse set of rows.
    static double Detail(Bitmap view,Rectangle area){
        area.Intersect(new(Point.Empty,view.Size));
        if(area.Width<8||area.Height<8)return 0;
        var data=view.LockBits(area,System.Drawing.Imaging.ImageLockMode.ReadOnly,System.Drawing.Imaging.PixelFormat.Format32bppRgb);
        try{
            var row=new int[area.Width];long sum=0,count=0;
            for(int y=0;y<area.Height;y+=5){
                Marshal.Copy(data.Scan0+y*data.Stride,row,0,row.Length);
                for(int x=2;x<row.Length;x+=2,count++)
                    sum+=Math.Abs((row[x]>>8&255)-(row[x-2]>>8&255));
            }
            return (double)sum/Math.Max(1,count);
        }finally{view.UnlockBits(data);}
    }
}

// Shows an answer over whatever is on screen. It never takes the keyboard, can be
// dragged anywhere and stays there for the next answer.
internal sealed class AnswerCard:GlassLayer
{
    [DllImport("user32.dll")] static extern bool SetWindowPos(nint window,nint after,int x,int y,int w,int h,uint flags);
    sealed class Shade:GlassLayer
    {
        internal void Draw(Rectangle card,float radius,float scale,byte alpha){
            var area=Around(card,scale);
            Present(area,g=>{
                var face=new RectangleF(card.X-area.X,card.Y-area.Y,card.Width,card.Height);
                Card.Shadow(g,face,radius,scale);
                if(Look.Glass)Backplate.Hollow(g,face,radius);
            },alpha);
        }
        internal static Rectangle Around(Rectangle card,float scale){
            int m=(int)(24*scale);return Rectangle.FromLTRB(card.Left-m,card.Top-m,card.Right+m,card.Bottom+m+(int)(6*scale));
        }
    }
    readonly Shade shade=new();
    readonly Frost frost=new();
    readonly System.Windows.Forms.Timer motion=new(){Interval=12},life=new();
    readonly ToolTip hints=new(){InitialDelay=450};
    Card? card;
    string source="",words="";
    bool brief,sliding;
    int slideFrom;
    Rectangle area;
    // Where the operator last put the card, for each monitor.
    readonly Dictionary<string,Point> chosen=[];
    Point grip;
    int scroll;
    long began;
    float scale=1;
    bool dragging,inside,copied,leaving;
    Card.Spot hot;
    internal bool Showing=>card!=null&&!leaving;
    internal Rectangle Area=>card==null?Rectangle.Empty:area;

    // The shadow is a separate click-through layer. Only the card itself takes the mouse.
    protected override CreateParams CreateParams{get{var cp=base.CreateParams;cp.ExStyle&=~0x20;return cp;}}
    internal AnswerCard(){
        AccessibleRole=AccessibleRole.Alert;
        motion.Tick+=(_,_)=>Step();
        Look.Changed+=Restyle;Disposed+=(_,_)=>Look.Changed-=Restyle;
        life.Tick+=(_,_)=>{if(!inside)Dismiss();}; // Leaving the card starts the wait again.
    }
    // An answer stays until it is closed or replaced. A fleeting one leaves after it can be read.
    internal void Open(string text,Screen screen,Rectangle bar,bool notice=false,bool fleeting=false){
        life.Stop();motion.Stop();
        Location=screen.WorkingArea.Location;
        if(!IsHandleCreated)CreateHandle();
        var work=screen.WorkingArea;
        scale=DeviceDpi/96f;
        card?.Dispose();card=null;
        words=text;brief=notice;
        card=new Card(text,scale,work.Size,notice);
        source=Markup.Plain(text);AccessibleName="DeskPilot: "+source;
        scroll=0;hot=Card.Spot.None;copied=dragging=sliding=leaving=false;
        int margin=(int)(24*scale);
        area=new(chosen.TryGetValue(screen.DeviceName,out var p)?Aside(work,Within(work,p,card.Size),card.Size,bar):Choose(work,card.Size,bar,margin),card.Size);
        began=Environment.TickCount64;
        bool still=!SystemInformation.UIEffectsEnabled||!SystemInformation.IsMenuAnimationEnabled;
        if(still)began-=1000;
        if(!shade.Visible)shade.Show();
        if(!Visible)Show();
        Step();
        SetWindowPos(Handle,-1,0,0,0,0,3|0x10);SetWindowPos(shade.Handle,Handle,0,0,0,0,3|0x10);
        frost.Follow(shade.Handle,area,card.Radius,.01f);
        if(!still)motion.Start();
        if(fleeting){life.Interval=Math.Clamp(4500+source.Length*55,6000,16000);life.Start();}
    }
    Point Choose(Rectangle work,Size size,Rectangle bar,int margin){
        try{
            using var view=new Bitmap(work.Width,work.Height,System.Drawing.Imaging.PixelFormat.Format32bppRgb);
            using(var g=Graphics.FromImage(view))g.CopyFromScreen(work.Location,Point.Empty,work.Size);
            return Card.Clear(view,work,size,bar,margin);
        }catch(System.ComponentModel.Win32Exception){return Card.Clear(null,work,size,bar,margin);} // Locked screen.
    }
    // Never over the bar.
    internal static Point Aside(Rectangle work,Point p,Size size,Rectangle bar)=>
        new Rectangle(p,size).IntersectsWith(bar)?Within(work,new(p.X,bar.Bottom+bar.Height/3),size):p;
    internal static Point Within(Rectangle work,Point p,Size size)=>new(
        Math.Clamp(p.X,work.Left,Math.Max(work.Left,work.Right-size.Width)),Math.Clamp(p.Y,work.Top,Math.Max(work.Top,work.Bottom-size.Height)));
    internal void Dismiss(){
        if(card==null||leaving)return;
        life.Stop();hints.Hide(this);
        if(!SystemInformation.UIEffectsEnabled||!SystemInformation.IsMenuAnimationEnabled){Vanish();return;}
        leaving=true;began=Environment.TickCount64;motion.Start();
    }
    // At once, before the robot starts to use the screen.
    internal void Vanish(){
        life.Stop();motion.Stop();leaving=false;
        if(card==null)return;
        card.Dispose();card=null;inside=dragging=false;
        Hide();shade.Hide();frost.Conceal();
    }
    void Step(){
        if(card==null)return;
        double t=Math.Clamp((Environment.TickCount64-began)/(leaving?120d:190d),0,1);
        double ease=1-Math.Pow(1-t,3);
        if(t>=1){
            motion.Stop();
            if(leaving){Vanish();return;}
        }
        Draw(leaving?1-ease:ease,leaving?0:(int)((1-ease)*10*scale));
    }
    void Draw(double shown=1,int lower=0){
        if(card is not {} now)return;
        var at=area;at.Offset(0,lower);
        byte alpha=(byte)Math.Round(255*shown);
        shade.Draw(at,now.Radius,scale,alpha);
        Present(at,g=>now.Paint(g,scroll,hot,copied,inside,Look.Body),alpha);
        frost.Follow(shade.Handle,at,now.Radius,alpha/255f);
    }
    protected override void WndProc(ref Message m){
        if(m.Msg==0x21){m.Result=3;return;} // MA_NOACTIVATE
        if(m.Msg==0x20A&&card is {Overflow:>0} now){
            int next=Math.Clamp(scroll-(short)((long)m.WParam>>16)*(int)(56*scale)/120,0,now.Overflow);
            if(next!=scroll){scroll=next;Draw();}
            return;
        }
        base.WndProc(ref m);
    }
    void Track(Card.Spot next,bool within){
        if(next==hot&&within==inside)return;
        if(next!=hot)hints.SetToolTip(this,next switch{Card.Spot.Copy=>"Copy",Card.Spot.Close=>"Close",_=>null});
        if(!within&&inside&&life.Enabled){life.Stop();life.Start();}
        hot=next;inside=within;
        Cursor=hot==Card.Spot.None?Cursors.SizeAll:Cursors.Hand;
        if(!motion.Enabled)Draw();
    }
    protected override void OnMouseMove(MouseEventArgs e){
        base.OnMouseMove(e);
        if(card==null||leaving)return;
        if(sliding){
            int next=card.ScrollAt(e.Y,grip.Y,slideFrom);
            if(next!=scroll){scroll=next;Draw();}
            return;
        }
        if(!dragging){
            Track(card.At(e.Location),true);
            if(hot==Card.Spot.None)Cursor=card.OnTrack(e.Location)?Cursors.Default:Cursors.SizeAll;
            return;
        }
        var p=Control.MousePosition;
        var over=Screen.FromPoint(p);
        area.Location=Within(over.WorkingArea,new(p.X-grip.X,p.Y-grip.Y),area.Size);
        chosen[over.DeviceName]=area.Location;
        SetWindowPos(Handle,0,area.X,area.Y,0,0,1|4|0x10);
        var around=Shade.Around(area,scale);
        SetWindowPos(shade.Handle,0,around.X,around.Y,0,0,1|4|0x10);
        frost.Follow(shade.Handle,area,card.Radius);
    }
    // Dragged to a monitor with another scale: lay the same words out again.
    protected override void OnDpiChanged(DpiChangedEventArgs e){
        e.Cancel=true;base.OnDpiChanged(e);
        Rescale(e.DeviceDpiNew/96f);
    }
    internal void Rescale(float next){
        if(card==null||leaving||next==scale)return;
        Lay(next);
    }
    void Restyle(){if(card!=null&&!leaving)Lay(scale);}
    void Lay(float next){
        var work=Screen.FromRectangle(area).WorkingArea;
        grip=new((int)(grip.X*next/scale),(int)(grip.Y*next/scale));
        scale=next;
        var old=card;card=new Card(words,scale,work.Size,brief);old.Dispose();
        scroll=0;area=new(Within(work,area.Location,card.Size),card.Size);
        Draw();
    }
    protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);if(card!=null&&!leaving)Track(Card.Spot.None,false);}
    protected override void OnMouseDown(MouseEventArgs e){
        base.OnMouseDown(e);
        if(e.Button!=MouseButtons.Left||card==null||leaving||card.At(e.Location)!=Card.Spot.None)return;
        if(motion.Enabled){motion.Stop();Draw();}
        grip=e.Location;slideFrom=scroll;Capture=true;
        if(card.OnTrack(e.Location))sliding=true;else dragging=true;
    }
    protected override void OnMouseUp(MouseEventArgs e){
        base.OnMouseUp(e);
        bool moved=dragging||sliding;dragging=sliding=false;Capture=false;
        if(moved||e.Button!=MouseButtons.Left||card==null||leaving)return;
        switch(card.At(e.Location)){
            case Card.Spot.Close:Dismiss();break;
            case Card.Spot.Copy:
                try{Clipboard.SetText(source);copied=true;Draw();}
                catch(ExternalException){/* Another program is using the clipboard. */}
                break;
        }
    }
    protected override void Dispose(bool disposing){
        if(disposing){motion.Dispose();life.Dispose();hints.Dispose();shade.Dispose();frost.Dispose();card?.Dispose();card=null;}
        base.Dispose(disposing);
    }
}
