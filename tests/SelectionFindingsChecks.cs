using DeskPilot;
using System.Text.Json;
using static Checks;

internal static class SelectionFindingsChecks
{
    internal static void Run(){
        const string request="Compare the three offers. Click the cheapest once, then verify the selection. Report each total in dollars.";
        const string lines="Oak | 12.50 | $\nElm | 10 | $\nPine | 14 | $";
        const string verified="Pine|14.00|$\r\nOak|12.5|$\r\nElm|10|$";
        const string pt="Compare as três opções. Clique na mais barata uma vez e confira a seleção. Informe os valores.";
        const string missing=ClickReceipt.Missing;
        static VisualAction Done(string text)=>new("done",text);
        static string Answer(string text)=>JsonSerializer.Serialize(new[]{new{op="done",value=text}});
        var waiting=ClickReceipt.Create(request,false)!;
        var done=Done(lines);
        Check(SelectionFindings.Requested(request)&&SelectionFindings.Requested(pt)&&
              !SelectionFindings.Requested("Compare three offers and click the cheapest.")&&
              !SelectionFindings.Requested("Report the current price."),"only requested comparison measurements");
        Check(SelectionFindings.Candidate(waiting,done,true)==null,"never publish first premature answer");
        waiting.Withhold(Done("Clicked"),true);
        Check(SelectionFindings.Candidate(waiting,done,false)==null&&
            SelectionFindings.Candidate(waiting,new("verified"),true)==null&&
            SelectionFindings.Candidate(waiting,new("type",lines),true)==null,"no out-of-scope partial report or action");
        foreach(string invalid in new[]{"Oak | 12 | USD","Oak|12|USD\noak|12|USD","X|1|s\nY|1|min",
            lines+"\n\nI clicked Elm",lines.Replace("Oak","I clicked Oak"),lines.Replace("Elm","Selecionei Elm"),
            lines.Replace("Elm","Click"),lines.Replace("Oak","Open terminal"),lines.Replace("Elm","Elm\u202E"),
            lines.Replace("Elm","Elm\u0000"),lines.Replace("Elm","Elm|EUR"),lines.Replace("Pine","123"),
            lines.Replace("12.50","1e3"),lines.Replace("12.50","1,250"),lines.Replace("12.50","12.5004"),
            lines.Replace("14","-2"),lines.Replace("14","NaN"),lines.Replace("14","1234567890123456"),
            lines.Replace("Elm","=cmd"),lines.Replace("Oak","Long Label With Five Words"),
            string.Join("\n",Enumerable.Range(1,9).Select(i=>"Label "+i+"|5|km")),new string('X',900)})
            Check(SelectionFindings.Candidate(waiting,Done(invalid),true)==null,"reject ambiguous, unsafe or incomplete values");
        var report=SelectionFindings.Candidate(waiting,done,true)!;
        var frame=new Frame(1,10,new(0,0,120,90),new(120,90),[1,2,3]);
        int calls=0,views=0;
        string Review(string raw,string goal=request,Frame? changed=null,int changeAt=0,
            int cancelAt=0,SelectionFindings? comparison=null){
            using var stop=new CancellationTokenSource();
            calls=views=0;
            if(cancelAt==-1)stop.Cancel();
            Task<Frame> Capture(){
                views++;
                if(cancelAt==views)stop.Cancel();
                return Task.FromResult(changeAt==views?changed!:frame);
            }
            Task<string> Inspect(string message,byte[] image,CancellationToken token){
                calls++;
                var payload=JsonSerializer.Deserialize<JsonElement>(message);
                if(!payload.GetProperty("observeOnly").GetBoolean()||payload.GetProperty("comparisonCriteria").GetString()!=goal||
                    !image.SequenceEqual(frame.Jpeg)||message.Contains("Oak")||message.Contains("Elm")||
                    message.Contains("12.50")||message.Contains("reviewDraft")||!token.CanBeCanceled)
                    throw new Exception("Isolated calculation received a prior answer or lacked the protected frame.");
                if(cancelAt==3)stop.Cancel();
                return Task.FromResult(raw);
            }
            return (comparison??report).Check(goal,frame,Capture,Inspect,stop.Token).GetAwaiter().GetResult();
        }
        Check(Review(Answer(verified))==missing+"\n\nPartial results\n• Oak — $12.5\n• Elm — $10\n• Pine — $14"&&
              calls==1&&views==2,"only independently matched amounts shown under unconfirmed selection");
        var brazil=SelectionFindings.Candidate(waiting,Done(lines.Replace("$","BRL")),true);
        Check(Review(Answer(verified.Replace("$","BRL")),pt,comparison:brazil).Contains("Oak — 12,5 BRL"),
            "Portuguese notice and decimal formatting");
        Check(Review(Answer(verified),request.Replace("three","four"))==missing&&views==0&&calls==0,
            "no inference for a recognized count mismatch");
        foreach(var bad in new[]{verified.Replace("Pine","Birch"),verified.Replace("10","11"),verified.Replace("$","USD"),
            "Pine|14|$\nOak|12.5|$","Pine|10|$\nOak|12.5|$\nElm|14|$",verified+"\nPine|14|$"})
            Check(Review(Answer(bad))==missing&&calls==1,"no partial data after number, unit, membership or pairing mismatch");
        foreach(var raw in new[]{"bad", """[{"op":"verified"}]""","""[{"op":"click","x":12,"y":34}]""",
            """[{"op":"see"},{"op":"done","value":"unknown"}]"""})
            Check(Review(raw)==missing&&calls==1&&views==1,"isolated response cannot dispatch an action or approve itself");
        foreach(var wrong in new[]{frame with{Handle=2},frame with{Pid=7},frame with{Jpeg=[1,2,4]},
            frame with{Host=frame.Bounds},frame with{Bounds=new(1,2,120,90)},frame with{ImageSize=new(119,90)}})
            foreach(int stage in new[]{1,2})
                Check(Review(Answer(verified),changed:wrong,changeAt:stage)==missing&&views==stage&&calls==stage-1,
                    "ownership, geometry and every pixel must match before and after review");
        foreach(int at in new[]{-1,1,2,3}){
            bool stopped=false;
            try{Review(Answer(verified),cancelAt:at);}catch(OperationCanceledException){stopped=true;}
            Check(stopped&&calls==(at is -1 or 1?0:1),"cancellation stops review without a report");
        }
        waiting.Begin();
        Check(SelectionFindings.Candidate(waiting,done,true)==null,"uncertain press never enters comparison recovery");
        waiting.Complete();
        Check(SelectionFindings.Candidate(waiting,done,true)==null,"delivered press follows normal verification");
    }
}
