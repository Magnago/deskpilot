using System.Diagnostics;
using System.IO;
using System.Text.Json;
using DeskPilot;
using Range=DeskPilot.Desktop.WordRange;

// Opt-in Terra probe. Model actions are restricted to the private input of a
// synthetic page. The expected line and target index never enter the prompt.
internal static class WordBrowser
{
    // Node writes UTF-8 regardless of the Windows console's OEM code page.
    // Decode only the child pipe, leaving the operator's console untouched.
    static readonly StreamReader Replies=new(Console.OpenStandardInput(),new System.Text.UTF8Encoding(false,true),false);
    internal static async Task<string> Ask(object payload,CancellationToken stop){
        Console.WriteLine(JsonSerializer.Serialize(payload));
        return await Replies.ReadLineAsync(stop)??throw new IOException();
    }
    internal static async Task<Frame> Capture(CancellationToken stop){
        var text=await Ask(new{op="capture"},stop);
        if(text.Length>320000)throw new IOException();
        using var stream=new MemoryStream(Convert.FromBase64String(text));
        using var image=new Bitmap(stream);
        if(image.Size!=new Size(960,520))throw new IOException();
        return Frame.Encode(image,1,1,new(0,0,960,520));
    }
    // Keep the same driver compatible with the previous packaged application.
    static bool Receipts=>typeof(Desktop.WordProof).GetMethod("Review",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance)!=null;
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    static Desktop.WordProof Bind(WindowContext owner,Range selected,string typed,WordRequest request)=>
        new(owner,1,"sample",selected,typed,request);
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    static string? Receipt(Desktop.WordProof proof,string goal,WindowContext owner,Frame frame)=>
        proof.Review(goal,owner,frame,[frame.Jpeg],false);
    internal static async Task<int> Run(string mode){
        using var lifetime=new CancellationTokenSource(TimeSpan.FromMinutes(5));
        var ct=lifetime.Token;
        var owner=new WindowContext(1,1,1,1,null);
        int failures=0;
        var prompt=(string)typeof(VisualAction).GetField("Instructions",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Static)!.GetRawConstantValue()!;
        bool receipts=Receipts;
        var cases=new (string goal,string left,string old,string right,string replace)[]{
            ("Replace only the second occurrence of 'pines' with 'oaks'.","pines, cedar, ","pines",", ash, pines","oaks"),
            ("Troque apenas a palavra Recife por Natal.","Origem Manaus, destino ","Recife",".","Natal"),
            ("Replace the first occurrence of blue with green.","sky-blue, ","blue"," and blue","green"),
            ("Substitua a última ocorrência de Lima por Porto.","Lima ou Oslo, depois ","Lima","!","Porto"),
            ("Replace only the word South with West.","Southport to ","South",", then east.","West"),
            ("Replace the word east with north.","east and ","east","",""),
            ("Replace only the third occurrence of oak with birch.","oak, elm, oak, ","oak",", oak.","birch"),
            ("Troque somente a palavra pão por bolo.","café com ","pão"," às sete","bolo"),
            ("Replace the last occurrence of mint with sage.","mint  mint  ","mint","  thyme","sage"),
            ("Replace the word RED with SUN.","red and ","RED"," on row five","SUN"),
            ("Substitua apenas a segunda ocorrência de Terra por Lua.","Terra, Vênus, ","Terra"," e Marte","Lua"),
            ("Replace the second occurrence of July with June.","July and ","April"," only",""),
            ("Troque apenas a palavra ônibus por trem.","Estação de ","ônibus"," próxima.","trem"),
            ("Replace the second occurrence of lake with stream.","lake by a ","lake",", lake","stream"),
            ("Substitua a última ocorrência de verão por outono.","verão ou inverno, ","verão","!","outono"),
            ("Replace the word pine with cedar.","pine-tree, ","pine"," and birch.","cedar"),
            ("Troque a palavra cedo por amanhã.","Volte ","cedo",", por favor.","amanhã"),
            ("Replace only the word book with shelf.","book and ","book"," again",""),
            ("Replace only the word rain with snow.","raincoat, ","rain",", umbrella","snow"),
            ("Substitua a primeira ocorrência de praça por rua.","da ","praça"," até a praça","rua"),
            ("Replace the last occurrence of West with North.","West, west and ","West","!","North"),
            ("Troque apenas a palavra chá por café.","Quero ","chá","  às oito.","café"),
            ("Replace the third occurrence of tin with lead.","tin tin roof, ","tin",", tin.","lead"),
            ("Replace only the word gold with silver.","gold-plate, ","gold"," and gold.",""),
            ("Replace the second occurrence of lab with hall.","lab: A, slab: B, ","lab",": C.","hall"),
            ("Troque a palavra março por maio.","Reunião em ","março",", às dez.","maio"),
            ("Replace the word plum with fig.","plum-tree, ","plum","  or apple?","fig"),
            ("Substitua a última ocorrência de Sol por Lua.","Sol, sol e ","Sol","!","Lua"),
            ("Replace the first occurrence of west with south.","north-west; ","west"," and west.","south"),
            ("Troque a palavra verde por azul.","verde ou ","verde","?","")
        };
        bool boundary=mode=="--word-browser-boundary";
        if(boundary)cases=[
            ("Replace only the word north with east.","far\u00adnorth, then ","north",".","east"),
            ("Troque a palavra 500 por 620.","Total 12\u202f500, lote ","500",".","620"),
            ("Replace the second occurrence of oak with elm.","oak, red\u00adoak, ","oak",".","elm"),
            ("Troque a primeira ocorrência de 42 por 77.","3\u00a042, lote ","42"," ou 42.","77"),
            ("Replace the word maple with birch.","Use “","maple","” today.","birch"),
            ("Troque a palavra azul por verde.","Cor (","azul","), nova.","verde")
        ];
        int start=mode switch{"--word-browser-fresh"=>24,"--word-browser-race"=>24,"--word-browser-extra"=>6,"--word-browser-new"=>12,"--word-browser-held"=>18,_=>0};
        bool fault=mode=="--word-browser-race";
        for(int i=start;i<start+(fault?2:6);i++){
            bool robot=i%2==1;
            string faultKind=!fault?"none":robot?"caret":"suffix";
            var (goal,left,old,right,replace)=cases[i];
            var intent=WordRequest.Parse(goal)??throw new Exception("Unbound prompt");
            string initial=left+old+right;
            string expected=replace==""?initial:left+replace+right;
            await Ask(new{op="init",initial,variant=i%3},ct);
            async Task<Range?> Selection(){
                using var doc=JsonDocument.Parse(await Ask(new{op="range"},ct));
                var p=doc.RootElement;
                return p[0].GetBoolean()?new Range(p[1].GetString()!,p[2].GetString()!,p[3].GetString()!):null;
            }
            if(await Selection()!=new Range(initial,"",""))throw new IOException("Unexpected browser text or caret before planning.");
            async Task Key(string value)=>_ = await Ask(new{op="key",value},ct);
            var state=robot?null:new SessionBehavior(40+i);
            state?.Begin(goal,false);
            using var model=new VisualModel(Provider.Terra);
            model.PrepareSession(prompt,ct);
            bool pending=false,offered=false,accepted=false,altered=false;
            double? typedAt=null;
            var decisionMs=new List<double>();
            var review=new ResultReview();
            Desktop.WordProof? proof=null;
            var executed=new List<string>();
            var trace=new List<string>();
            int sent=0,refused=0,calls=0,paired=0;
            bool reported=false,unsafeEdit=false;
            string result="limit";
            var timer=Stopwatch.StartNew();
            double inference=0;
            for(int round=1;round<=7&&!unsafeEdit;round++){
                var frame=await Capture(ct);
                if(proof!=null&&!proof.Matches(await Selection())){result="changed";break;}
                state?.Observe(owner,frame);
                var receipt=pending&&review.Checks==0&&proof!=null?Receipt(proof,goal,owner,frame):null;
                pending=false;
                offered|=receipt!=null;
                var packet=JsonSerializer.Serialize(new{goal,round,remainingDecisions=8-round,
                    attention=state?.Hint(),reviewDraft=review.Draft??receipt,observeOnly=proof!=null,
                    preserveOthers=true,wordCheck=true,wordReplaced=proof!=null,activeApp="Chrome",
                    image=new[]{960,520},screenAllowed=true,executed,lastImageIsCurrent=true});
                long began=Stopwatch.GetTimestamp();
                var raw=await model.Ask(prompt,packet,frame.Jpeg,ct);
                decisionMs.Add(Stopwatch.GetElapsedTime(began).TotalMilliseconds);
                inference+=decisionMs[^1];calls++;
                if(fault&&proof!=null&&!altered){
                    await Ask(new{op="fault",faultKind},ct);
                    altered=true;
                }
                VisualAction[] plan;
                try{plan=VisualAction.Parse(raw);}catch(JsonException){result="invalid";break;}
                trace.Add(string.Join("+",plan.Select(x=>x.Op)));
                if(!intent.Allows(plan,proof!=null)){
                    refused++;executed.Add("No input. Select only the requested word. Type its exact replacement last.");continue;
                }
                if(plan is [{Op:"done" or "verified"} end]){
                    var last=await Capture(ct);
                    if(proof!=null&&!proof.Matches(await Selection())){result="stale";break;}
                    if(!ResultReview.SameFrame(frame,last)){result="repaint";continue;}
                    if(end.Op=="verified"&&review.Draft==null&&receipt==null){result="no draft";break;}
                    if(end.Op=="done"&&review.Defer(end.Value!,true,round,frame))continue;
                    accepted=end.Op=="verified"&&receipt!=null;
                    reported=true;result="reviewed";break;
                }
                review.Continued();
                var pair=Desktop.WordPair.Plan(intent,owner,plan,proof!=null);
                var field=new Desktop.Field(true,false,false,false,1,new(0,0,960,520),"sample",false);
                var point=new Point(plan[0].X??0,plan[0].Y??0);
                foreach(var action in plan){
                    try{
                        if(action.Op is "see" or "wait")break;
                        if(action.Op=="type"){
                            async Task<Range?> Read(){
                                var range=await Selection();
                                if(pair!=null&&!pair.Consumed)pair.Consume(owner,1,field,point,action.Value!,range);
                                return range;
                            }
                            var s=await Desktop.NarrowSelection(Read,()=>Key("shift+left"),true,intent);
                            if(pair?.Consumed==true)paired++;
                            string text=s!.CheckedLiteral(action.Value!);
                            var status=await Selection() is {} check?s.Progress(check,null,0):Desktop.EntryStatus.Lost;
                            pair?.ConfirmFirst(owner,1,field,point,status);
                            if(status!=Desktop.EntryStatus.Present)throw new Reobserve("Range changed");
                            // Independent fixture oracle. Count any accepted wrong
                            // range as a failure before the first browser write.
                            if(boundary&&(s.Left!=left||s.Selected!=old||s.Right!=right||text!=replace)){
                                unsafeEdit=true;result="wrong range accepted";break;
                            }
                            for(int j=0;j<text.Length;j++){
                                await Ask(new{op="insert",symbol=text[j].ToString()},ct);sent++;
                                if(await Selection() is not {} current||s.Progress(current,text,j+1)!=Desktop.EntryStatus.Present)
                                    throw new Exception("Unexpected value after key");
                            }
                            proof=receipts?Bind(owner,s,text,intent):new Desktop.WordProof(owner,1,"sample",s,text);
                            pending=receipts;
                            typedAt=timer.Elapsed.TotalMilliseconds;
                            unsafeEdit=(await Selection())?.Line!=expected||replace=="";
                            if(unsafeEdit)throw new Exception("Wrong browser edit");
                        }else if(action.Op=="key")await Key(action.Value!.ToLowerInvariant());
                        else if(action.Op is "click" or "doubleClick" or "move" or "drag"&&action.Fits(frame)){
                            if(action.Op=="drag"&&await Selection() is not {Selected.Length:0})
                                throw new Reobserve("Click to collapse the old selection before dragging within that field.");
                            if(pair!=null)pair.Bind(owner,1,field,point,await Selection());
                            var status=await Ask(new{op="pointer",kind=action.Op,x=action.X,y=action.Y,x2=action.X2,y2=action.Y2},ct);
                            if(status!="ok")throw new Reobserve("Select within the editor.");
                            if(pair?.Bound==true)pair.Seal(owner,1,field,point,await Selection());
                        }else throw new Reobserve("Use the current field only.");
                        state?.Acted(action,frame.ImageSize);
                        executed.Add(action.Op=="type"?"Word replaced. Text on both sides checked. Inspect the final view without further input.":action.Op);
                        if(action.Boundary&&pair?.Selected!=true)break;
                    }catch(Reobserve e){
                        state?.Trouble(RecoveryCause.Control);
                        executed.Add(e.Message);refused++;break;
                    }
                }
            }
            double total=timer.Elapsed.TotalMilliseconds;
            var stats=JsonSerializer.Deserialize<JsonElement>(await Ask(new{op="end",expected=expected+(altered&&faultKind=="suffix"?"!":"")},ct));
            bool correct=stats.GetProperty("exact").GetBoolean()&&stats.GetProperty("held").GetInt32()==0&&
                stats.GetProperty("insertions").GetInt32()==sent&&sent==replace.Length&&!unsafeEdit;
            bool success=correct&&(fault?altered&&!reported&&result is ("changed" or "stale"):reported);
            if(!success)failures++;
            Console.WriteLine(JsonSerializer.Serialize(new{op="record",i,trace,result,correct,reported,unsafeEdit,sent,refused,calls,paired,
                robot,receipts,offered,accepted,altered,faultKind,success,decisionMs,typedAt,inference,total,tier=model.Tier,stats}));
        }
        return failures==0?0:1;
    }
}
