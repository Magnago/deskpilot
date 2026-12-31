using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using DeskPilot;

// The answer card: text rules, layout and, on a real screen, that it never takes focus.
internal static class AnswerTrial
{
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern void mouse_event(uint flags,int x,int y,int data,nuint extra);
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern nint WindowFromPoint(Point p);
    static void Check(bool ok,string test){
        if(!ok)throw new Exception(test);
        Console.WriteLine("PASS  "+test);
    }
    internal const string Long="**Best choice:** plant **tomatoes** and **basil** in the south bed.\n\nThe north bed is wrong for them because it gets about **3 hours** of sun, not the 6 they need (`bed-plan.txt`, lines 4–9). The west bed has enough sun, but its soil drains slowly; the label says “heavy clay” and “water weekly”.\n\n### What each bed is good for\n\n- `South` has full sun and loose soil.\n- `West` suits squash, which copes with wet soil after a long rain.\n- `North` is shaded, and `Porch` has room for two pots only.\n\n1. Loosen the soil.\n2. Add **compost**.\n3. Plant after the last frost.\n\nWater in the morning and keep the leaves dry. Basil helps most when it stands close to the tomatoes, about a hand apart.\n\nThe plan gives dates for each bed, so check the week before you start digging. See https://example.com/a/very/long/address/that/does/not/fit/on/one/line/of/this/card/at/all.html for the background.";
    internal const string Medium="I found three flights that fit.\n\n- **Air Canada**, 7:05 AM, direct, **$214**\n- **Porter**, 9:40 AM, direct, **$198**\n- **WestJet**, 6:15 PM, one stop, **$176**\n\nPorter is the cheapest direct flight.";
    internal const string Short="Halifax had a population of **439,819** in the 2021 census.";
    internal static void Rules(){
        Looks();
        var bold=Markup.Inline("a **b `c`** d");
        Check(bold.Count==4&&!bold[0].Bold&&bold[1].Bold&&bold[2] is {Bold:true,Code:true,Text:"c"}&&!bold[3].Bold,"bold text may contain code");
        Check(Markup.Plain("2 ** 3 and 4*5*6 and a_b_c")=="2 ** 3 and 4*5*6 and a_b_c","ordinary stars and underscores are kept");
        Check(Markup.Plain("**Done")=="**Done","an unfinished mark is shown as written");
        Check(Markup.Plain("See [the page](https://a.example/x) and [https://b.example](https://b.example).")=="See the page (https://a.example/x) and https://b.example.","links keep their address");
        Check(Markup.Plain("# Title\n\nText\n- one\n  - two\n3. three")=="Title\n\nText\n• one\n   • two\n3. three","headings and lists read as plain text");
        Check(Markup.Plain("```vb\nIf a Then\n    b\n```")=="If a Then\n    b","code keeps its indent");
        Check(Markup.Plain("-5 degrees\n12.5 percent")=="-5 degrees\n12.5 percent","numbers are not list marks");
        Check(Markup.Plain("| A | B |\n|---|---|\n| 1 | 2 |")=="A   ·   B\n1   ·   2","tables read as rows");
        foreach(var scale in new[]{1f,1.25f,2f}){
            var room=new Size((int)(1536*scale),(int)(912*scale));
            using var small=new Card(Short,scale,room);using var large=new Card(Long,scale,room);
            var inside=new Rectangle(Point.Empty,large.Size);
            Check(small.Caption&&small.Overflow==0&&!small.Body.IntersectsWith(small.CopyButton),"a short answer is one caption at "+scale);
            Check(!large.Caption&&inside.Contains(large.Body)&&inside.Contains(large.CloseButton)&&large.Size.Height<room.Height*.75&&large.Overflow>0,"a long answer scrolls inside its card at "+scale);
        }
        using(var tight=new Card(new string('x',900)+" "+Long,1,new(420,500)))
            Check(tight.Size.Width<=420&&tight.Size.Height<=500,"a card fits a small screen");
        using(var wide=new RichText(new string('w',400),16,300))Check(wide.Width<=300&&wide.Lines>5,"a very long word is broken");
        using(var arabic=new RichText("مرحبا بالعالم 123",16,300))Check(arabic.Height>10&&arabic.Lines==1,"right-to-left text is laid out");
        using var empty=new Card("",1,new(800,600));Check(empty.Size.Height>20,"an empty answer does not fail");

        var work=new Rectangle(0,0,1536,912);var bar=new Rectangle(650,18,236,42);var size=new Size(500,300);
        using var page=new Bitmap(work.Width,work.Height,PixelFormat.Format32bppRgb);
        using(var g=Graphics.FromImage(page)){
            g.Clear(Color.White);
            using var f=new Font("Segoe UI",11);
            for(int y=0;y<912;y+=18)g.DrawString(string.Concat(Enumerable.Repeat("words on a page ",14)),f,Brushes.Black,500,y);
        }
        Check(Card.Clear(page,work,size,bar,24).X==24,"the card goes to the empty side of the page");
        Check(Card.Clear(null,work,size,bar,24) is var free&&!new Rectangle(free,size).IntersectsWith(bar)&&work.Contains(new Rectangle(free,size)),"without a picture it still avoids the bar");
        Check(!new Rectangle(Card.Clear(page,work,new(1400,300),bar,24),new(1400,300)).IntersectsWith(bar),"a wide card avoids the bar");
        using(var notice=new Card("**Stopped.** Something failed.",1,new(1536,912),true))
            Check(notice.CopyButton.IsEmpty&&notice.At(new(notice.CloseButton.X+5,notice.CloseButton.Y+5))==Card.Spot.Close,"a notice can only be closed");
        using(var slide=new Card(Long,1,new(1536,912)))
            Check(slide.ScrollAt(100,100,7)==7&&slide.ScrollAt(9000,100,0)==slide.Overflow&&slide.ScrollAt(-9000,100,50)==0&&
                slide.OnTrack(new(slide.Size.Width-6,slide.Body.Y+40))&&!slide.OnTrack(new(100,slide.Body.Y+40)),"the strip beside the text scrolls between both ends");
        Check(!new Rectangle(AnswerCard.Aside(work,new(600,0),size,bar),size).IntersectsWith(bar)&&AnswerCard.Aside(work,new(5,300),size,bar)==new Point(5,300),"a remembered place gives way to the bar");
        Check(AnswerCard.Within(work,new(5000,-50),size)==new Point(1036,0),"a dragged card stays on the screen");
    }
    static void Scene(Graphics g,Size s,int kind){
        if(kind==0){
            g.Clear(Color.White);using var f=new Font("Georgia",12);
            for(int y=10;y<s.Height;y+=24)g.DrawString("The city of Halifax is the capital and most populous municipality of the Canadian province of Nova Scotia, and the largest in Atlantic Canada.",f,Brushes.DimGray,10,y);
        }else if(kind==1){
            g.Clear(Color.FromArgb(24,24,27));using var f=new Font("Consolas",11);
            for(int y=10;y<s.Height;y+=22)g.DrawString("public static async Task<int> Main(string[] args) => await Runner.Start(args, options); // line "+y,f,Brushes.Gray,10,y);
        }else{
            using var b=new System.Drawing.Drawing2D.LinearGradientBrush(new Rectangle(Point.Empty,s),Color.FromArgb(86,140,214),Color.FromArgb(240,170,190),35f);
            g.FillRectangle(b,new(Point.Empty,s));var r=new Random(4);
            for(int i=0;i<420;i++){using var p=new SolidBrush(Color.FromArgb(120,240,r.Next(150,220),r.Next(190,235)));g.FillEllipse(p,r.Next(s.Width),r.Next(s.Height),r.Next(8,46),r.Next(8,46));}
        }
    }
    // Text must stay readable in both looks, and the choice must survive a restart.
    static void Looks(){
        static double Contrast(Color a,Color b){
            static double Part(int v){var c=v/255d;return c<=.03928?c/12.92:Math.Pow((c+.055)/1.055,2.4);}
            static double Light(Color c)=>.2126*Part(c.R)+.7152*Part(c.G)+.0722*Part(c.B);
            double x=Light(a),y=Light(b);return (Math.Max(x,y)+.05)/(Math.Min(x,y)+.05);
        }
        var path=Path.Combine(Path.GetTempPath(),"deskpilot-look-"+Guid.NewGuid().ToString("N"),"look.txt");
        try{
            Look.Remember(path);
            foreach(var theme in new[]{Theme.Light,Theme.Dark}){
                Look.Choose(theme);
                foreach(var ink in new[]{Flight.Ink,Flight.Soft,Flight.Dim,Flight.Violet,Flight.Sky,Flight.Rose,Flight.Mint})
                    Check(Contrast(ink,Flight.Shell)>=4.5,theme+" bar text is readable "+ink);
                Check(Contrast(Flight.Violet,Flight.Active)>=4.5&&Contrast(Flight.Ink,Flight.Active)>=4.5,theme+" chosen options are readable");
                foreach(var ink in new[]{Card.Ink,Card.Strong,Card.Accent,Card.Code,Card.Quiet,Card.Alert})foreach(var paper in new[]{Look.Pick(0x262636,0xffffff),Look.Pick(0x1b1b27,0xf1efff)})
                    Check(Contrast(ink,paper)>=4.5,theme+" card text is readable "+ink);
            }
            var dark=Flight.Rose;Look.Choose(Theme.Light);
            Check(Look.Swap(dark)==Flight.Rose&&Look.Swap(Color.Red)==Color.Red,"each colour changes to its own counterpart");
            Look.Remember(path);
            Check(Look.Choice==Theme.Light&&Look.Light,"the chosen look is remembered");
            File.WriteAllText(path,"nonsense");Look.Remember(path);
            Check(Look.Choice==Theme.Light,"a damaged file is ignored");
            Look.Choose(Theme.System);Check(File.ReadAllText(path)=="System","System can be chosen");
        }finally{
            Look.Choose(Theme.Dark);Look.Forget();
            if(Directory.Exists(Path.GetDirectoryName(path)))Directory.Delete(Path.GetDirectoryName(path)!,true);
        }
    }
    internal static void Preview(string folder){
        Directory.CreateDirectory(folder);
        string[] names=["short","medium","long"];string[] texts=[Short,Medium,Long];
        foreach(var theme in new[]{Theme.Dark,Theme.Light})for(int kind=0;kind<3;kind++)for(int t=0;t<3;t++){
            Look.Choose(theme);
            const float scale=1.5f;
            using var card=new Card(texts[t],scale,new(2300,1370));
            using var sheet=new Bitmap(card.Size.Width+160,card.Size.Height+160);
            using var g=Graphics.FromImage(sheet);Scene(g,sheet.Size,kind);
            Card.Shadow(g,new(80,70,card.Size.Width,card.Size.Height),card.Radius,scale);
            g.TranslateTransform(80,70);
            card.Paint(g,t==2?card.Overflow/2:0,kind==1?Card.Spot.Copy:Card.Spot.None,false,kind==1);
            sheet.Save(Path.Combine(folder,names[t]+"-"+kind+"-"+theme+".png"),ImageFormat.Png);
        }
        foreach(var theme in new[]{Theme.Dark,Theme.Light}){
            Look.Choose(theme);
            using var guide=new Bitmap(900,520);using var g=Graphics.FromImage(guide);
            Scene(g,guide.Size,2);using var mark=new Callout();
            mark.Render(g,new Cue(new(60,330,46,46),"1. Quick Selection (W) is highlighted in the left toolbar. I'll use it to select the sharp blossoms."),guide.Size);
            guide.Save(Path.Combine(folder,"guide-"+theme+".png"),ImageFormat.Png);
        }
        Look.Choose(Theme.Dark);
    }
    // Opens the real card over whatever is on screen, for under two seconds.
    internal static int Check(){
        using var card=new AnswerCard();
        var before=Desktop.Foreground();
        var screen=Screen.PrimaryScreen!;var bar=new Rectangle(screen.WorkingArea.Width/2-118,18,236,42);
        void Pump(int ms){var end=Environment.TickCount64+ms;while(Environment.TickCount64<end){Application.DoEvents();Thread.Sleep(5);}}
        card.Open(Medium,screen,bar);Pump(400);
        Check(card.Showing&&screen.WorkingArea.Contains(card.Area)&&!card.Area.IntersectsWith(bar),"the card opens on screen, clear of the bar");
        Check(Desktop.Foreground()==before,"the card does not take the keyboard");
        card.Open(Long,screen,bar);Pump(300);
        Check(card.Showing,"a new answer replaces the old one");
        var span=card.Area.Size;card.Rescale(2);Pump(60);
        Check(card.Showing&&card.Area.Width>span.Width&&screen.WorkingArea.Contains(card.Area),"another screen scale lays the answer out again");
        card.Dismiss();Pump(300);
        Check(!card.Showing&&!card.Visible,"a closed card is gone");
        if(Look.Glass){
            // Clicks on the blur itself belong to the page.
            using var sheet=new Frost();var spot=new Rectangle(screen.WorkingArea.X+300,screen.WorkingArea.Y+300,200,80);
            var under=WindowFromPoint(new(spot.X+100,spot.Y+40));
            sheet.Follow(-1,spot,40);Pump(150);
            Check(Look.Glass&&sheet.Showing&&WindowFromPoint(new(spot.X+100,spot.Y+40))==under,"the blur lets clicks through");
            sheet.Conceal();Check(!sheet.Showing,"the blur can be taken away");
        }
        // The real mouse, only ever on the card itself.
        var home=Cursor.Position;
        T Read<T>(string n)=>(T)typeof(AnswerCard).GetField(n,BindingFlags.NonPublic|BindingFlags.Instance)!.GetValue(card)!;
        void Go(int x,int y){Cursor.Position=new(card.Area.X+x,card.Area.Y+y);Pump(40);}
        try{
            card.Open(Long,screen,bar);Pump(300);
            var face=Read<Card>("card");
            Go(100,face.Body.Y+60);mouse_event(0x800,0,0,-240,0);Pump(120);
            Check(Read<int>("scroll")>0,"the wheel scrolls the answer");
            var start=card.Area.Location;
            int lift=start.Y-screen.WorkingArea.Y>60?-6:6;
            Go(100,20);mouse_event(2,0,0,0,0);Pump(40);
            for(int i=1;i<=8;i++){Cursor.Position=new(start.X+100-i*30,start.Y+20+i*lift);Pump(15);}
            mouse_event(4,0,0,0,0);Pump(60);
            Check(card.Area.Location==new Point(start.X-240,start.Y+8*lift),"the card follows a drag");
            var put=card.Area.Location;card.Open(Medium,screen,bar);Pump(300);
            Check(card.Area.Location==put,"the next answer opens where the card was put");
            face=Read<Card>("card");
            Go(face.CloseButton.X+8,face.CloseButton.Y+8);mouse_event(2,0,0,0,0);Pump(30);mouse_event(4,0,0,0,0);Pump(350);
            Check(!card.Showing&&Desktop.Foreground()==before,"a click closes it and the front window stays in front");
        }finally{Cursor.Position=home;}
        card.Open(Short,screen,bar,true);Pump(50);card.Vanish();
        Check(!card.Visible,"the card leaves at once when a task starts");
        return 0;
    }
    // The real bar over a stand-in page: idle, working, finished, stopped and history.
    internal static int Bar(string? folder){
        const BindingFlags any=BindingFlags.NonPublic|BindingFlags.Instance;
        using var page=new Form{FormBorderStyle=FormBorderStyle.None,WindowState=FormWindowState.Maximized,StartPosition=FormStartPosition.Manual,TopMost=true,ShowInTaskbar=false};
        page.Paint+=(_,e)=>{
            var g=e.Graphics;g.Clear(Color.White);g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            using var h=new Font("Georgia",26);using var f=new Font("Georgia",12);using var top=new SolidBrush(Color.FromArgb(222,226,232));
            if(folder?.EndsWith("photo")==true){Scene(g,page.ClientSize,2);return;}
            g.FillRectangle(top,0,0,page.Width,86);g.DrawString("Halifax, Nova Scotia",h,Brushes.Black,60,120);
            var box=new RectangleF(60,190,page.Width*.55f,page.Height-220);
            g.DrawString(string.Concat(Enumerable.Repeat("Halifax is the capital and most populous municipality of the Canadian province of Nova Scotia, and the most populous municipality in Atlantic Canada. ",24)),f,Brushes.DimGray,box);
        };
        using var view=new Workspace();
        T Field<T>(string n)=>(T)typeof(Workspace).GetField(n,any)!.GetValue(view)!;
        void Set(string n,object? v)=>typeof(Workspace).GetField(n,any)!.SetValue(view,v);
        void Call(string n,params object[] a)=>typeof(Workspace).GetMethod(n,any)!.Invoke(view,a);
        void Pump(int ms){var end=Environment.TickCount64+ms;while(Environment.TickCount64<end){Application.DoEvents();Thread.Sleep(5);}}
        void Shot(string name){
            if(folder==null)return;
            Directory.CreateDirectory(folder);
            var all=Screen.PrimaryScreen!.Bounds;using var b=new Bitmap(all.Width,all.Height);
            using(var g=Graphics.FromImage(b))g.CopyFromScreen(all.Location,Point.Empty,all.Size);
            b.Save(Path.Combine(folder,name+".png"),ImageFormat.Png);
        }
        page.Show();view.Show();Pump(500);
        var rest=view.Bounds;
        Check(rest.Height<view.DeviceDpi*50/96&&view.Opacity>.5,"the bar starts closed");
        Shot("1-idle");
        bool replaced=false;
        void Work(string answer,string who){
            using var cancel=new CancellationTokenSource();
            Set("running",cancel);Call("StartRun");
            for(int i=0;i<10&&!Desktop.InFront(page.Handle);i++){mouse_event(1,0,0,0,0);Desktop.SetForegroundWindow(page.Handle);Pump(60);}
            Pump(500);
            var badge=Field<WorkingBadge>("working");
            var spot=(Rectangle)typeof(WorkingBadge).GetField("bounds",any)!.GetValue(badge)!;
            if(Desktop.InFront(page.Handle)){
                Check(badge.Showing&&view.Tucked&&spot==Backplate.Around(rest,view.DeviceDpi/96f),"the working bar takes the exact place of the bar");
                replaced=true;Shot("2-working");
            }
            Call("Entry",who,answer);Set("running",null);Call("EndRun");Pump(450);
            Check(view.Bounds==rest&&view.Opacity>.5&&!badge.Showing,"the bar is back unchanged after "+who);
        }
        Work(Long,"TERRA");
        var card=Field<AnswerCard>("answer");
        Check(card.Showing&&!card.Area.IntersectsWith(rest),"the answer is on its own card");
        Shot("3-long");
        Work(Medium,"HAIKU");Shot("4-medium");
        Work(Short,"TERRA");Shot("5-short");
        Work((string)typeof(Workspace).GetField("Ended",BindingFlags.NonPublic|BindingFlags.Static)!.GetRawConstantValue()!,"STOPPED");Shot("6-stopped");
        Check(replaced,"the working bar was seen");
        var chat=view.Controls.OfType<FlightButton>().Single(b=>b.AccessibleName=="Conversation");
        typeof(Control).GetMethod("OnClick",any)!.Invoke(chat,[EventArgs.Empty]);Pump(450);
        Check(view.Height>rest.Height*3&&!card.Showing,"the history opens on request and replaces the card");
        Shot("7-history");
        typeof(Control).GetMethod("OnClick",any)!.Invoke(chat,[EventArgs.Empty]);Pump(450);
        Check(view.Bounds==rest,"the history closes again");
        object[] key=[new Message(),Keys.Escape];
        typeof(Workspace).GetMethod("ProcessCmdKey",any)!.Invoke(view,key);Pump(100);
        Check(view.WindowState==FormWindowState.Normal&&view.Bounds==rest,"Esc on an idle bar does not hide it");
        // The look changes in place: the bar, an open card and the history.
        void Click(string name){typeof(Control).GetMethod("OnClick",any)!.Invoke(view.Controls.OfType<FlightButton>().Single(b=>b.AccessibleName==name),[EventArgs.Empty]);Pump(350);}
        var theme=view.Controls.OfType<ChoiceStrip>().Single(c=>c.AccessibleName=="Theme");
        try{
            Work(Medium,"TERRA");
            theme.SelectedIndex=1;Pump(300);
            Check(Look.Light&&view.BackColor==Flight.Shell&&card.Showing&&view.Controls.OfType<PromptBox>().Single().BackColor==Flight.Shell,"Light changes the open bar and card");
            Shot("8-light");Work(Long,"TERRA");Shot("9-light-long");
            Click("Settings");Shot("10-light-settings");Click("Settings");
            Click("Conversation");Shot("11-light-history");
            var bodies=view.Controls.OfType<ConversationView>().Single().Controls.OfType<RichTextBox>().ToArray();
            Check(bodies.Length>3&&bodies.All(b=>b.ForeColor==Flight.Ink&&(b.BackColor==Flight.Base||b.BackColor==Flight.Active)),"earlier answers change too");
            theme.SelectedIndex=0;Pump(200);
            Check(!Look.Light&&view.BackColor==Flight.Hex(0x1c1c28)&&bodies.All(b=>b.ForeColor==Flight.Ink),"Dark brings the first colours back");
            Click("Conversation");Click("Settings");Shot("12-settings");Click("Settings");
            // Without glass everything is solid again. Last, because it stays off in this process.
            Work(Medium,"TERRA");Look.LoseGlass();Pump(200);
            Check(!Look.Glass&&view.Opacity==1&&card.Showing,"without glass the bar and the card are solid");
            Shot("13-solid");
        }finally{Look.Choose(Theme.Dark);}
        return 0;
    }
}
