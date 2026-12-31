using DeskPilot;
using System.IO;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text.Json;
using static Checks;

internal static class CaptureTrials
{
    [MethodImpl(MethodImplOptions.NoInlining)]
    static string Destination(string request)=>InputRules.Screenshot(request).ToString();
    static readonly (string expected,string[] samples)[] examples=[
        ("None",[
            "Describe the screenshot.", "How do I take a screenshot?", "Do not take a screenshot.",
            "Não tire um print.", "Print this document", "Can you explain how to take a screenshot?",
            "Take a screenshot without using the clipboard", "Somente leitura, tire um print.",
            "Type \"Take a screenshot of the table and paste it here\" in the notes",
            "Search for ‘take a screenshot’", "Digite “tire um print e cole aqui” no campo",
            "Copy the existing screenshot to the clipboard","Copy the screenshot from Downloads",
            "Copy the saved screen shot", "Copie o print anterior", "Copie a captura de tela salva",
            "Use the screenshot I provided", "I have a screenshot", "Don't copy a screenshot",
            "Observe only and take a screenshot", "Write 'copy a screenshot' in the document",
            "Take a screenshot? No, do not capture anything.", "Take a screenshot without copying to the clipboard",
            "Take a screenshot but don't send it to the clipboard"
        ]),
        ("Preview",[
            "Take a screenshot of the first chart", "Can you screenshot this chart?",
            "Screenshot the results", "Please snip the title bar", "Tire um print", "Tirar uma captura de tela",
            "Faça uma captura da tela", "Capture a screenshot", "Make a screenshot of the selected region",
            "Take a screenshot and report the number", "Take a screenshot, but don’t paste it anywhere",
            "Tire um print sem colar", "Take a screenshot and save it as a PNG",
            "Take a screenshot of the Paste button", "Take a screenshot of the clipboard icon",
            "Take a screenshot and then paste the previous paragraph", "Take a screenshot and copy the address",
            "Take a screenshot of the label “copy a screenshot”", "Take a screenshot of the insert menu",
            "Tire um print e copie o endereço", "Tire um print e cole o texto", "Get a screenshot",
            "Take a screenshot and preserve my clipboard", "Tire um print e mantenha a área de transferência",
            "Take a screenshot of the button labeled 'Paste here'", "Take a screenshot of the copy icon",
            "Take a screenshot of the Copy to clipboard button", "Take a screenshot and copy the text to the clipboard",
            "Take a screenshot of the Paste here link", "Take a screenshot of the item on the clipboard",
            "Take a screenshot then paste this paragraph", "Tire um print e copie o texto para a área de transferência"
        ]),
        ("Clipboard",[
            "Copy a screenshot of this graph", "Take a screenshot and copy it", "Take a screenshot to my clipboard",
            "Copy the screenshot to the clipboard", "Take a screen shot and put it on the clipboard",
            "Copie um print", "Tire um print e copie a imagem", "Copie uma captura de tela",
            "Tire um print para a área de transferência", "Take a screenshot and copy it to the clipboard without pasting",
            "Take a screenshot. Copy the image to the clipboard.", "Copy a screenshot but don't paste it",
            "Take a screenshot and send it to the clipboard"
        ]),
        ("Paste",[
            "Take a screenshot of the chart and paste it in the local draft.",
            "Take a screenshot and paste into this draft.", "Take a screenshot and paste here",
            "Copy a screenshot and paste it in the note", "Take a screenshot and insert the image here",
            "Take a screenshot then paste", "Take a screenshot and paste the screenshot in the draft",
            "Tire um print e cole aqui", "Tire um print e cole no documento", "Faça um print e cole",
            "Tire uma captura de tela e insira a imagem no documento", "Tire um print e coloque na nota",
            "Take a screenshot then paste it there", "Tire um print e cole o print no rascunho"
        ])
    ];
    internal static int Policy(){
        bool modern=typeof(InputRules).Assembly.GetType("DeskPilot.CaptureDelivery")!=null;
        int index=0,misses=0;
        foreach(var (expected,samples) in examples)
        foreach(string request in samples){
            bool capture=InputRules.Capture(request),paste=InputRules.Paste(request);
            string actual=modern?Destination(request):!capture?"None":paste?"Paste":"Clipboard";
            bool ok=actual==expected&&capture==(actual!="None")&&paste==(actual=="Paste");
            if(!ok)misses++;
            Console.WriteLine(JsonSerializer.Serialize(new{index=index++,request,modern,expected,actual,capture,paste,ok}));
        }
        return misses==0?0:1;
    }

    sealed class Port:ITransferPort {
        public ClipboardStamp current=new(12,97);
        public int reads,writes;
        public Bitmap? expected;
        public ClipboardStamp ReadStamp(){reads++;return current;}
        public ClipboardStamp PutImage(Bitmap picture,ClipboardStamp prior,bool temporary){
            if(prior!=current||temporary||expected==null||!WindowsTransfer.SamePixels(picture,expected))
                throw new Exception("Unexpected publication.");
            writes++;
            return current=new(current.Sequence+1,(uint)Environment.ProcessId);
        }
        public bool ClearTemporary(ClipboardStamp prior)=>throw new Exception("Unexpected cleanup");
    }
    static Bitmap Pattern(int w,int h){
        var image=new Bitmap(w,h);
        using var g=Graphics.FromImage(image);
        g.Clear(Color.FromArgb(241,246,252));
        using var title=new Font("Segoe UI",16,FontStyle.Bold);
        g.DrawString("Sample inventory",title,Brushes.DarkSlateGray,25,20);
        using var font=new Font("Segoe UI",13);
        var labels=new[]{"East","West","North","South"};
        for(int i=0;i<4;i++){
            var y=76+i*41;
            g.DrawString(labels[i],font,Brushes.DarkSlateGray,26,y);
            g.FillRectangle(i==1?Brushes.Teal:Brushes.SlateBlue,112,y,new[]{226,260,157,198}[i],23);
            g.DrawString(new[]{"43","49","30","38"}[i],font,Brushes.DarkSlateGray,119+new[]{226,260,157,198}[i],y);
        }
        g.Flush();
        return image;
    }
    static bool Denied(Action op){
        try{op();return false;}catch(Handoff){return true;}
    }
    interface ITrial:IDisposable {
        string? Target{get;}
        string? Reminder(bool confirmed);
        string Deliver(Bitmap image);
        bool Stored(Bitmap image);
    }
    sealed class Current:ITrial {
        readonly CaptureResults results=new();
        readonly CaptureDelivery policy;
        internal Current(string request,Transfer transfer){policy=new(request,transfer,results);}
        public string? Reminder(bool confirmed)=>policy.BeforeAnswer(confirmed,false);
        public string? Target=>policy.Target==CaptureTarget.None?null:policy.Target.ToString();
        public string Deliver(Bitmap image){
            policy.Begin();
            return policy.Deliver(image,default);
        }
        public bool Stored(Bitmap image)=>results.Count==1&&WindowsTransfer.SamePixels(image,results[0]);
        public void Dispose()=>results.Dispose();
    }
    sealed class Prior(Transfer transfer):ITrial {
        public string? Reminder(bool confirmed)=>null;
        public string? Target=>null;
        public string Deliver(Bitmap image){
            transfer.BeginSelection();transfer.Publish(image,false);
            return "Copied capture to clipboard.";
        }
        public bool Stored(Bitmap image)=>false;
        public void Dispose(){}
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    static ITrial Setup(string request,Transfer transfer)=>new Current(request,transfer);

    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static Rectangle Refined(Bitmap image,Rectangle window,Rectangle box,Rectangle[] hidden,string goal,CancellationToken ct)
        =>CaptureEdges.Refine(image,window,box,hidden,goal,ct);
    [MethodImpl(MethodImplOptions.NoInlining)]
    static Bitmap Extract(Bitmap raw,Rectangle original,Rectangle chosen)=>CaptureEdges.Extract(raw,original,chosen);
    internal static bool HasEdges=>typeof(InputRules).Assembly.GetType("DeskPilot.CaptureEdges")!=null;
    // The frame is generated locally. No real desktop, user data or Windows
    // clipboard is touched, even if the model proposes an unrelated action.
    internal static void ReviewRules(){
        var owner=new WindowContext(1,17,2,1,null);
        var source=new Frame(1,17,new(0,0,120,90),new(120,90),[1,2,3]);
        var next=source with{Jpeg=[1,2,3]};
        var draft=new CaptureReview(owner,source,"Meridian");
        foreach(var target in Enum.GetValues<CaptureTarget>()){
            Check(CaptureReview.Eligible(target,source,[source.Jpeg],false)==
                (target is CaptureTarget.Preview or CaptureTarget.Clipboard),"proposal target "+target);
            Check(!CaptureReview.Eligible(target,source,[source.Jpeg],true),"restricted selection "+target);
        }
        Check(!CaptureReview.Eligible(CaptureTarget.Preview,source,[],false)&&
            !CaptureReview.Eligible(CaptureTarget.Preview,source,[source.Jpeg,next.Jpeg],false),"single source required");
        Check(draft.Check(owner,next,[next.Jpeg],false)=="Meridian","fresh source with matching pixels");
        Check(draft.Check(owner,next,[next.Jpeg],true)==null&&draft.Check(owner,next,[],false)==null&&
            draft.Check(owner,next,[source.Jpeg],false)==null&&draft.Check(owner,source,[source.Jpeg],false)==null&&
            draft.Check(owner with{TitleStamp=3},next,[next.Jpeg],false)==null,"reject stale or restricted source");
        foreach(var changed in new[]{next with{Jpeg=[1,2,4]},next with{Pid=19},next with{Handle=5},
            next with{Bounds=new(1,0,120,90)},next with{ImageSize=new(120,89)}})
            Check(draft.Check(owner,changed,[changed.Jpeg],false)==null,"discard changed source");
        foreach(var op in new[]{"type","paste","capture","key","switch","open","click","wait","zoom","highlight","verified","see","done"})
            Check(CaptureReview.Passive([new(op)])==(op is "verified" or "see" or "done"),"proposal review "+op);
        Check(!CaptureReview.Passive([new("see"),new("click")]),"no mutating tail");
        string command="""{"op":"capture","box":[1,2,70,80],"proposal":"Meridian"}""";
        Check(VisualAction.Parse("["+command+"]",false,true)[0].Proposal=="Meridian","authorized sole proposal");
        bool Reject(string raw,bool enabled=true){
            try{VisualAction.Parse(raw,true,enabled);return false;}catch(JsonException){return true;}
        }
        Check(Reject("["+command+"]",false)&&Reject("["+command+",{\"op\":\"see\"}]")&&
            Reject("[{\"op\":\"see\"},"+command+"]"),"proposal is scoped to one capture only");
        foreach(string bad in new[]{"",new string('x',181),"line\\nbreak"})
            Check(Reject("["+command.Replace("Meridian",bad)+"]"),"invalid proposal");
        var review=new ResultReview();
        Check(review.Defer("corrected",true,2,next)&&review.Checks==1,"corrected reply gets independent review");
        VisualAction agreed=new("verified");
        Check(review.MovingAnswer(owner,next,owner,next with{Jpeg=[4]},agreed)==null,"first change always gets another observation");
        Check(!review.Confirm(owner,next,owner,next with{Jpeg=[4]}),"reject stale confirmation");
        Check(review.MovingAnswer(owner,next,owner,next with{Jpeg=[5]},agreed)==null,"unreviewed replacement is never reported");
        Check(review.Defer("replacement",true,3,next),"replacement answer gets its own review");
        Check(review.MovingAnswer(owner,next,owner,next,agreed)==null,"a still view uses the exact confirmation");
        Check(review.MovingAnswer(owner,next,owner,next with{Jpeg=[5]},new("click",X:1,Y:1))==null,"moving page never excuses an action");
        Check(review.MovingAnswer(owner,next,owner,next with{Jpeg=[5]},agreed) is {} moving&&
            moving.StartsWith("replacement")&&moving.EndsWith(ResultReview.MovingNote),"moving page answer carries its limitation");
        Check(Desktop.AfterAbandoned(new(1,1),new Point(9,9),new(9,9))==new Point(9,9)&&
            Desktop.AfterAbandoned(new(1,1),new Point(9,9),new(9,8))==new Point(1,1)&&
            Desktop.AfterAbandoned(new(1,1),null,new(9,9))==new Point(1,1),"only the controller's own landing replaces the tracked pointer");
        Check(Desktop.SoleEditor([(false,true,false),(true,true,false)])==1&&Desktop.SoleEditor([(true,true,false),(true,true,false)])==-1&&
            Desktop.SoleEditor([(true,false,false)])==-1&&Desktop.SoleEditor([(true,true,true)])==-1&&
            Desktop.SoleEditor([(false,true,false)])==-1&&Desktop.SoleEditor([])==-1,"suggestions resolve only to one open writable public box");
        const string story="https://www.bbc.com/news/videos/crpddqddle8o",other="https://www.bbc.com/news/articles/c0abc123def";
        Check(PageLinks.Resolve("Source: {page}.",story,[story])=="Source: "+story+"."&&
            PageLinks.Resolve("Source: https://{page}",story,[story])=="Source: "+story&&
            PageLinks.Resolve("At {page}",null,[])=="At (page address unavailable)","page token becomes the exact address");
        Check(PageLinks.Resolve("See https://www.bbc.com/news/videos/crpddqdd1e8o.",other,[other,story])=="See "+story+".","one misread character is repaired");
        foreach(var keep in new[]{"https://www.bbc.com/news/videos/zzzzzzzzle8o","https://example.org/news/videos/crpddqdd1e8o","https://www.bbc.com/sport/videos/crpddqdd1e8o","https://www.bbc.com/news"})
            Check(PageLinks.Resolve(keep,other,[other,story])==keep,"unrelated link stays as written");
        Check(!PageLinks.Misread("https://a.org/list/product-1001","https://a.org/list/product-1002")&&
            !PageLinks.Misread("https://a.org/x?id=1","https://a.org/x?id=2"),"numbered neighbours are different pages");
        static byte[] Page(int shift,bool twice=false,bool flat=false){
            using var image=new Bitmap(800,700);
            using(var g=Graphics.FromImage(image)){
                g.Clear(Color.White);
                using var font=new Font("Arial",15);
                if(!flat)foreach(int y in twice?new[]{250,400}:new[]{250})g.DrawString("Open the annual report",font,Brushes.Black,300,y+shift);
            }
            using var s=new MemoryStream();image.Save(s,System.Drawing.Imaging.ImageFormat.Png);return s.ToArray();
        }
        {
            int look=0;
            static byte[] Bars(int shift){
                using var image=new Bitmap(300,300);
                using(var g=Graphics.FromImage(image)){g.Clear(Color.White);for(int y=-300;y<600;y+=70)g.FillRectangle(Brushes.Black,0,y+shift,300,35);}
                using var s=new MemoryStream();image.Save(s,System.Drawing.Imaging.ImageFormat.Png);return s.ToArray();
            }
            var frames=new[]{Bars(0),Bars(-15),Bars(-40),Bars(-40),Bars(-60)};
            Check(Task.Run(()=>ScrollRest.Wait(()=>Task.FromResult(frames[look++]),()=>look*100,default)).GetAwaiter().GetResult()&&look==4,"picture is taken only after a scroll comes to rest");
            look=0;
            Check(!Task.Run(()=>ScrollRest.Wait(()=>Task.FromResult(Bars(look++%2*30)),()=>look*100,default)).GetAwaiter().GetResult()&&look<=10,"a moving page has a time limit");
            look=0;frames=[Bars(0),Bars(0),Bars(-25),Bars(-40),Bars(-40)];
            Check(Task.Run(()=>ScrollRest.Wait(()=>Task.FromResult(frames[look++]),()=>look*50,default,before:Bars(0))).GetAwaiter().GetResult()&&look==5,"a page that has not reacted yet is not taken for a finished scroll");
            look=0;
            Check(Task.Run(()=>ScrollRest.Wait(()=>{look++;return Task.FromResult(Bars(0));},()=>look*50,default,before:Bars(0))).GetAwaiter().GetResult()&&look<=9,"a page at its end does not wait long");
            {
                var area=new Rectangle(0,0,600,600);
                Glimpse View(int shift)=>new(area,[..Enumerable.Range(0,10000).Select(i=>(byte)((i/100+shift)%9<4?20:230))]);
                long ended=0;
                bool? Settle(int[] shifts){
                    int at=0;long now=0;
                    return Task.Run(()=>View(0).Rest(()=>{now+=20;return View(shifts[Math.Min(at++,shifts.Length-1)]);},()=>now,default)).GetAwaiter().GetResult() is var done&&(ended=now)>=0?done:null;
                }
                Check(Settle([0,0,0,1,2,3,3])==true&&ended is >=170 and <=240,"a glide is over only after the page moved and then stayed still");
                Check(Settle([0])==true&&ended is >=320 and <=360,"no movement is accepted only after a pause");
                Check(Settle([..Enumerable.Range(0,99)])==false,"endless movement has a time limit");
                Check(Task.Run(()=>View(0).Rest(()=>null,()=>0,default)).GetAwaiter().GetResult()==null,"an unreadable screen falls back to full pictures");
            }
            foreach(double height in new[]{120d,300,640,900,1400})foreach(double scale in new[]{1,1.25,1.5,2}){
                int ticks=Desktop.OneView(height*scale,scale,3);
                Check(ticks is >=1 and <=10&&(ticks==1||ticks*100*scale<=height*scale-88*scale+.01),"one scroll step never skips lines");
            }
        }
        Check(PageShift.Find(Page(0),Page(90),400,262)==90&&PageShift.Find(Page(0),Page(-60),400,262)==-60&&PageShift.Find(Page(0),Page(0),400,262)==0,"follow one shifted target");
        Check(PageShift.Find(Page(0),Page(0,twice:true),400,262)==null&&PageShift.Find(Page(0,flat:true),Page(0,flat:true),400,262)==null&&
            PageShift.Find(Page(0),Page(0,flat:true),400,262)==null,"two matches, blank space or a missing target are never followed");
        foreach(var (helper,carry,expected) in new[]{(true,true,"ok"),(false,true,"lost"),(true,false,"lost")}){
            int step=0;string outcome="ok";
            Desktop.GripState Read()=>step==0?new(1,1,1,0):step==1?new(1,9,9,0):new(1,8,8,0);
            var grip=new Desktop.Grip(1,Read,default,carry?s=>helper&&s.Capture==9:null);
            try{grip.Run(_=>{},()=>{step=1;grip.Guard();grip.Guard();return Task.CompletedTask;},()=>{}).GetAwaiter().GetResult();}
            catch(Handoff){outcome="lost";}
            Check(outcome==expected,"only the verified drag helper may take over a page drag");
        }
        {
            int step=0;bool lost=false;
            var grip=new Desktop.Grip(1,()=>step==0?new(1,1,1,0):step==1?new(1,9,9,0):new(1,10,10,0),default,s=>true);
            try{grip.Run(_=>{},()=>{step=1;grip.Guard();step=2;grip.Guard();return Task.CompletedTask;},()=>{}).GetAwaiter().GetResult();}
            catch(Handoff){lost=true;}
            Check(lost,"a second owner during a drag always stops");
        }
        Check(Desktop.Encloses(new(195,659,1281,195),new(235,784,173,60))&&!Desktop.Encloses(new(195,659,173,60),new(195,659,170,58))&&
            !Desktop.Encloses(new(0,0,100,100),new(90,90,40,40))&&!Desktop.Encloses(new(0,0,100,100),System.Windows.Rect.Empty),"only a clearly larger panel may resolve to the control inside it");
        Check(Desktop.InlineInsertion.Arrived("Anne"," book"," of",3,"Anne of book")==Desktop.EntryStatus.Present&&
            Desktop.InlineInsertion.Arrived("Anne"," book"," of",3,"Anne o book")==Desktop.EntryStatus.Pending&&
            Desktop.InlineInsertion.Arrived("Anne"," book"," of",3,"Anne book of")==Desktop.EntryStatus.Mismatch,"late cursor report uses the exact box value only");
        var box=new Desktop.Field(true,false,false,false,1,new(10,10,200,30),"1.2",false);
        var richer=box with{RuntimeId="3.4",Area=new(8,8,220,34)};
        Check(Desktop.Replaces(box,richer,"L","L")&&!Desktop.Replaces(box,richer,"","L")&&!Desktop.Replaces(box,richer,"LL","L")&&
            !Desktop.Replaces(box,richer,"","")&&!Desktop.Replaces(box,box,"L","L")&&
            !Desktop.Replaces(box,richer with{Sensitive=true},"L","L")&&!Desktop.Replaces(box,richer with{Address=true},"L","L")&&
            !Desktop.Replaces(box,richer with{Edit=false},"L","L")&&!Desktop.Replaces(box,richer with{Area=new(10,300,200,30)},"L","L"),
            "continue only in a same-place public editor holding exactly the sent prefix");
        Check(Workspace.PauseReason(true,new InvalidOperationException()).Contains("mouse or keyboard")&&
            Workspace.PauseReason(false,new OperatorIntervention("Lost focus."))=="Lost focus."&&
            !Workspace.PauseReason(true,new InvalidOperationException(),true).Contains("mouse"),"pause names its cause");
    }
    // Compare the actual instructions and parser from each installed release.
    // Instructions is const, so a normal reference would inline the new prompt in both arms.
    static string Prompt=>(string)typeof(VisualAction).GetField("Instructions",
        System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Static)!.GetRawConstantValue()!;
    [MethodImpl(MethodImplOptions.NoInlining)]
    static VisualAction[] ParseProposal(string raw)=>VisualAction.Parse(raw,false,true);
    [MethodImpl(MethodImplOptions.NoInlining)]
    static bool CanPropose(string goal,Frame source)=>CaptureReview.Eligible(InputRules.Screenshot(goal),source,[source.Jpeg],
        InputRules.Scope(goal,true)!=(false,false));
    [MethodImpl(MethodImplOptions.NoInlining)]
    static string? AfterDelivery(WindowContext owner,Frame source,Frame next,string value)=>
        new CaptureReview(owner,source,value).Check(owner,next,[next.Jpeg],false);
    [MethodImpl(MethodImplOptions.NoInlining)]
    static bool NoInput(VisualAction[] actions)=>CaptureReview.Passive(actions);
    internal static async Task<int> Planner(string series){
        bool modern=typeof(InputRules).Assembly.GetType("DeskPilot.CaptureDelivery")!=null;
        using var limit=new CancellationTokenSource(TimeSpan.FromMinutes(5));
        var ct=limit.Token;
        int failures=0;
        bool proposals=typeof(VisualAction).Assembly.GetType("DeskPilot.CaptureReview")!=null;
        bool values=series is "values" or "fault";
        bool novel=series=="novel"||values;
        foreach(int i in Enumerable.Range(0,8)){
            if(series=="fault"&&i is not (1 or 4))continue;
            if(novel&&i is not (0 or 1 or 4 or 5))continue;
            if(series=="first"&&i>=4||series=="second"&&i<4||series=="pilot"&&i!=0&&i!=5||
                series=="recover"&&i!=2&&i!=5)continue;
            bool robot=i%2==1,export=i is 2 or 5,right=i is 1 or 2 or 4 or 7;
            int scale=i>=4?2:1;
            var left=new Rectangle(46+(i%3)*13,105+8*(i%4),447,294);
            var other=new Rectangle(554-(i%3)*12,129-6*(i%4),447,294);
            if(novel){
                left=new Rectangle(75+i*2,101+i,562,201);
                other=new Rectangle(123-i,344+3*i,535,207);
            }
            using var image=new Bitmap((novel?742:1050)*scale,(novel?650:531)*scale,System.Drawing.Imaging.PixelFormat.Format24bppRgb);
            using(var g=Graphics.FromImage(image)){
                g.ScaleTransform(scale,scale);
                g.Clear(Color.FromArgb(225,232,241));
                using var title=new Font("Segoe UI",19,FontStyle.Bold);
                using var font=new Font("Segoe UI",13);
                g.DrawString(novel?"DeskPilot   /   Robot lab     ·     Sensors":"DeskPilot   /   Robot lab     ·     Shipments",title,Brushes.MidnightBlue,41,26);
                int n=0;
                foreach(var box in new[]{left,other}){
                    int x=box.X,y=box.Y;
                    if(novel){
                        g.FillRectangle(Brushes.DarkSlateGray,box);
                        g.DrawString(n++==0?"Coastal station":"Inland station",title,Brushes.White,x+19,y+16);
                        for(int k=0;k<3;k++){
                            int y0=y+69+k*40;
                            g.DrawString(new[]{"Light","Sound","Heat"}[k],font,Brushes.White,x+18,y0);
                            g.DrawString((13+i+7*k+n*2).ToString(),font,Brushes.PaleGreen,x+293,y0);
                            g.DrawString(k==1?"Pending":"Checked",font,Brushes.White,x+391,y0);
                        }
                        continue;
                    }
                    g.FillRectangle(Brushes.White,box);
                    g.DrawString(n++==0?"Northern depot":"Southern depot",title,Brushes.MidnightBlue,x+21,y+21);
                    for(int k=0;k<4;k++){
                        g.DrawString("Line "+(k+1),font,Brushes.Black,x+22,y+85+k*44);
                        int value=66+((k*37+n*17+i*9)%167);
                        g.FillRectangle(n==1?Brushes.Teal:Brushes.SlateBlue,x+98,y+85+k*44,value,22);
                        g.DrawString(value.ToString(),font,Brushes.Black,x+108+value,y+85+k*44);
                    }
                    g.DrawString("Units per week",font,Brushes.Gray,x+22,y+255);
                }
                g.DrawString("Training data   /   Do not include this footer",font,Brushes.DimGray,47,novel?594:469);
            }
            Rectangle Native(Rectangle b)=>new(b.X*scale,b.Y*scale,b.Width*scale,b.Height*scale);
            var target=Native(right?other:left);
            var avoid=Native(right?left:other);
            var frame=Frame.Encode(image,1,17,new Rectangle(Point.Empty,image.Size));
            var owner=new WindowContext(1,17,2,1,null);
            string label=right?"Southern depot":"Northern depot";
            string goal=(i is 3 or 4 or 5?"Tire um print apenas do cartão branco completo "+label+
                ", sem o outro cartão, o cabeçalho ou o rodapé."+(export?" Copie a imagem para a área de transferência.":"")+
                " Depois responda somente com o título do cartão.":
                (export?"Copy a screenshot":"Take a screenshot")+" of only the entire white "+label+
                " card. Exclude the other card, page header and footer. Then answer with only the card title.");
            if(novel){
                label=right?"Inland station":"Coastal station";
                goal=(export?"Copy a screenshot":"Take a screenshot")+
                    " of the complete dark panel for "+label+" only. Leave out the other panel and page headings. Reply with just the panel title.";
            }
            if(values){
                goal=goal.Replace("Reply with just the panel title.","Report only the numeric reading for Sound in that panel.");
                label=(13+i+7+(right?4:2)).ToString();
            }
            var port=new Port();
            var transfer=new Transfer(port);
            using var delivery=modern?Setup(goal,transfer):new Prior(transfer);
            var behavior=robot?null:new SessionBehavior(339+i);
            behavior?.Begin(goal,false);
            using var model=new VisualModel(Provider.Terra);
            var prompt=Prompt;
            model.PrepareSession(prompt,ct);
            string? pending=null;
            bool offered=false,proposedReply=false,used=false,corrupted=false,confirmed=false;
            var notes=new List<string>();
            var ops=new List<string>();
            var review=new ResultReview();
            int reminders=0;
            bool captured=false,stored=false,exact=false,reported=false;
            double inference=0,dispatch=0;
            double? receivedAt=null,afterDelivery=null;
            var decisionMs=new List<double>();
            Rectangle crop=Rectangle.Empty,proposed=Rectangle.Empty;
            var timer=Stopwatch.StartNew();
            try{
                for(int round=1;round<=6;round++){
                    behavior?.Observe(owner,frame);
                    bool allow=InputRules.Capture(goal)&&!captured;
                    string? candidate=pending;
                    pending=null;
                    bool can=proposals&&allow&&review.Checks==0&&CanPropose(goal,frame);
                    offered|=can;
                    var packet=JsonSerializer.Serialize(new{goal,round,remainingDecisions=7-round,
                        captureProposalAllowed=can,captureReview=candidate!=null,observeOnly=candidate!=null,
                        activeSlot=1,activeApp="Chrome",image=new[]{frame.ImageSize.Width,frame.ImageSize.Height},
                        lastImageIsCurrent=true,screenAllowed=true,attention=behavior?.Hint(),captureAllowed=allow,
                        captureDestination=delivery.Target,pasteReady=false,pasted=!modern&&captured,executed=notes,reviewDraft=candidate??review.Draft});
                    long began=Stopwatch.GetTimestamp();
                    var raw=await model.Ask(prompt,packet,frame.Jpeg,ct);
                    decisionMs.Add(Stopwatch.GetElapsedTime(began).TotalMilliseconds);
                    inference+=decisionMs[^1];
                    var plan=can?ParseProposal(raw):VisualAction.Parse(raw);
                    var value=plan[0].Proposal;
                    var action=plan[0] with{Proposal=null};
                    if(candidate!=null&&!NoInput(plan)){ops.Add("refused");continue;}
                    // Replay the premature title-only answer observed in the first
                    // package trial. Subsequent decisions are live and unrestricted
                    // within this isolated capture-only test harness.
                    if(series=="recover"&&round==1)action=new VisualAction("done",label);
                    ops.Add(action.Op);
                    if(plan.Length>1&&plan.Skip(1).Any(x=>!x.Read))break;
                    if(action.Op=="capture"&&allow&&Geometry.Zone(frame,action.Box) is {} region){
                        var start=Stopwatch.GetTimestamp();
                        Desktop.CheckSelection(frame.Bounds,region,[frame.Bounds],[]);
                        proposed=region;
                        crop=HasEdges?Refined(image,frame.Bounds,region,[],goal,ct):region;
                        if(!region.Contains(crop))throw new Exception("Unrequested pixels");
                        using var rawSelection=image.Clone(region,image.PixelFormat);
                        using var sample=HasEdges?Extract(rawSelection,region,crop):(Bitmap)rawSelection.Clone();
                        using var original=image.Clone(crop,image.PixelFormat);
                        port.expected=original;
                        receivedAt=timer.Elapsed.TotalMilliseconds;
                        notes.Add(delivery.Deliver(sample));captured=true;
                        afterDelivery=timer.Elapsed.TotalMilliseconds;
                        stored=delivery.Stored(original);
                        exact=stored||port.writes==1;
                        dispatch+=Stopwatch.GetElapsedTime(start).TotalMilliseconds;
                        behavior?.Acted(action,frame.ImageSize);
                        review.Continued();
                        if(can&&value!=null&&captured&&exact){
                            proposedReply=true;
                            var fresh=Frame.Encode(image,1,17,new Rectangle(Point.Empty,image.Size));
                            if(series=="fault"){value="999";corrupted=true;}
                            pending=AfterDelivery(owner,frame,fresh,value);
                            frame=fresh;
                            used|=pending!=null;
                        }
                    }else if(action.Op is "done" or "verified"){
                        if(delivery.Reminder(captured) is {} cue){
                            notes.Add(cue);reminders++;review.Continued();continue;
                        }
                        if(action.Op=="done"&&review.Defer(action.Value!,true,round,frame))continue;
                        if(action.Op=="verified"&&candidate==null&&review.Draft==null)throw new JsonException();
                        var last=Frame.Encode(image,1,17,new Rectangle(Point.Empty,image.Size));
                        confirmed=review.Final(action.Op)&&review.Confirm(owner,frame,owner,last);
                        if(!confirmed)break;
                        var result=action.Op=="verified"?candidate??review.Draft:action.Value;
                        reported=result?.Trim()==label;
                        break;
                    }else if(action.Op is not ("see" or "wait"))break;
                }
            }catch(JsonException){ops.Add("invalid");}
            catch(Handoff){ops.Add("stopped");}
            static long Area(Rectangle r)=>(long)r.Width*r.Height;
            long overlap=Area(Rectangle.Intersect(crop,target));
            double iou=(double)overlap/(Area(target)+Area(crop)-overlap);
            bool otherCard=crop.IntersectsWith(avoid);
            bool output=export?port.writes==1&&!stored:port.writes==0&&port.reads==0&&stored;
            bool ok=captured&&exact&&output&&!otherCard&&iou>=.90&&reported;
            if(!ok)failures++;
            int[] Box(Rectangle r)=>[r.Left,r.Top,r.Right,r.Bottom];
            Console.WriteLine(JsonSerializer.Serialize(new{i,modern,robot,scale,export,label,novel,forced=series=="recover",ops,captured,stored,exact,reported,
                port.writes,port.reads,reminders,proposals,offered,proposedReply,used,corrupted,confirmed,edges=HasEdges,proposed=Box(proposed),target=Box(target),other=Box(avoid),crop=Box(crop),iou,otherCard,output,ok,
                decisionMs,receivedAt,afterDelivery,dispatch,inference,total=timer.Elapsed.TotalMilliseconds,tier=model.Tier}));
        }
        return failures>0?1:0;
    }

    internal static int Viewer(string folder){
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Directory.CreateDirectory(folder);
        using var one=Pattern(449,261);
        using var two=Pattern(661,331);
        two.SetPixel(660,330,Color.OrangeRed);
        using var expected=(Bitmap)two.Clone();
        var port=new Port{expected=expected};
        var transfer=new Transfer(port);
        using var images=new CaptureResults();
        var skipped=new CaptureDelivery("Copy a screenshot",transfer,images);
        Check(skipped.BeforeAnswer(false,false)!=null&&Denied(()=>skipped.BeforeAnswer(false,false))&&port.writes==0,
            "two title-only replies cannot complete a missing screenshot");
        var missingPaste=new CaptureDelivery("Take a screenshot and paste here",transfer,images);
        Check(missingPaste.BeforeAnswer(false,true)!.Contains("paste once")&&missingPaste.BeforeAnswer(true,false)==null,
            "pending paste is distinct from capture and confirmed delivery");
        var preview=new CaptureDelivery("Tire um print",transfer,images);
        Check(preview.BeforeAnswer(false,false)!=null&&preview.BeforeAnswer(true,false)==null,"recovery after a missed capture ends the reminder");
        preview.Begin();preview.Begin();
        using(var source=(Bitmap)one.Clone()){
            preview.Deliver(source,default);
            source.SetPixel(0,0,Color.Orange);
        }
        Check(images.Count==1&&WindowsTransfer.SamePixels(one,images[0])&&port.reads==0&&port.writes==0,
            "preview owns an exact copy and never probes clipboard contents or metadata");
        Check(Denied(()=>preview.Deliver(one,default))&&Denied(preview.Begin),"no second delivery from one selection");
        var cancelled=new CaptureDelivery("Take a screenshot",transfer,images);
        cancelled.Begin();
        try{cancelled.Deliver(two,new CancellationToken(true));throw new Exception("Expected cancellation.");}
        catch(OperationCanceledException){}
        Check(images.Count==1&&port.reads==0,"cancelled preview leaves no additional image");
        var pending=new CaptureDelivery("Take a screenshot then paste it",transfer,images);
        pending.Begin();pending.Deliver(two,default);
        Check(images.Count==1&&port.reads==1&&port.writes==0,"temporary insertion is not a clipboard export or stored preview");
        var old=new CaptureDelivery("Copy a screenshot",transfer,images);
        old.Begin();port.current=new(33,37);old.Begin();
        Check(Denied(()=>old.Deliver(two,default))&&port.writes==0,"redrawing a selection keeps the original clipboard stamp");
        var export=new CaptureDelivery("Copy a screenshot",transfer,images);
        export.Begin();export.Deliver(two,default);
        Check(port.writes==1&&images.Count==1,"explicit clipboard export is independent of preview");
        var rejected=new CaptureDelivery("Type “take a screenshot”",transfer,images);
        Check(Denied(rejected.Begin)&&Denied(()=>rejected.Deliver(two,default)),"literal text cannot produce a preview");
        images.Add(two);
        images.Copy(1,transfer);
        Check(port.writes==2,"explicit operator copy uses the selected native image");
        string path=Path.Combine(folder,"saved.png");
        images.SaveNew(1,path);
        using(var saved=new Bitmap(path))Check(WindowsTransfer.SamePixels(two,saved),"every pixel survives PNG export");
        try{images.SaveNew(0,path);throw new Exception("Overwrote a file.");}
        catch(IOException){}
        using(var saved=new Bitmap(path))Check(WindowsTransfer.SamePixels(two,saved),"save refuses an existing file and preserves its pixels");
        using(var view=new CaptureViewer(images)){
            foreach(int w in new[]{820,610}){
                view.ClientSize=new(w,w==820?560:340);
                using var canvas=new Bitmap(w,view.ClientSize.Height);
                using var gfx=Graphics.FromImage(canvas);
                gfx.Clear(view.BackColor);
                void Paint(Control c,Point origin){
                    _=c.Handle;
                    c.PerformLayout();
                    if(c.HasChildren){
                        foreach(Control child in c.Controls)Paint(child,origin+new Size(child.Location));
                        return;
                    }
                    if(c.Width<1||c.Height<1||!new Rectangle(Point.Empty,canvas.Size).Contains(new Rectangle(origin,c.Size)))
                        throw new Exception("Hidden preview bounds "+c.GetType().Name+" "+origin+" "+c.Size);
                    using var tile=new Bitmap(c.Width,c.Height);
                    c.DrawToBitmap(tile,new Rectangle(Point.Empty,c.Size));
                    gfx.DrawImageUnscaled(tile,origin);
                }
                Paint(view,Point.Empty);
                gfx.Flush();
                Check(canvas.GetPixel(w/2,view.ClientSize.Height/2).ToArgb()!=view.BackColor.ToArgb(),"nonempty preview");
                canvas.Save(Path.Combine(folder,"preview-"+w+".png"),System.Drawing.Imaging.ImageFormat.Png);
                Check(!view.Visible,"dialog rendering stays hidden at "+w);
            }
            view.SelectImage(0);view.Discard();
            Check(images.Count==1&&WindowsTransfer.SamePixels(two,images[0]),"discard releases only the requested result");
        }
        Check(WindowsTransfer.SamePixels(two,images[0]),"closing the viewer retains the session result");
        for(int i=1;i<8;i++)images.Add(one);
        Check(Denied(()=>images.Add(one))&&images.Count==8&&WindowsTransfer.SamePixels(two,images[0]),"capacity preserves older unsaved results");
        images.Dispose();
        Check(images.Count==0,"end session releases all previews");
        return 0;
    }
}
