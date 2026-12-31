using System.Text.RegularExpressions;

namespace DeskPilot;

// Local planning aid. Does not interact with the controller or the session clock.
internal readonly record struct ReviewEstimate(int Words,int Repeated,int Questions)
{
    static readonly Regex Word=new(@"[\p{L}\p{N}]+(?:['’-][\p{L}\p{N}]+)*",RegexOptions.NonBacktracking);
    static readonly Regex Spaces=new(@"\s+",RegexOptions.NonBacktracking);

    internal static ReviewEstimate Analyze(string text){
        var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int words=0,repeated=0,questions=0;
        foreach(var raw in text.EnumerateLines()){
            var line=Spaces.Replace(raw.Trim().ToString()," ");
            int count=Word.Count(line);
            if(count==0)continue;
            words+=count;
            if(!seen.Add(line))repeated+=count;
            if(line.EndsWith('?'))questions++;
        }
        return new(words,repeated,questions);
    }

    internal (double Low,double High) Minutes(bool skipRepeated,int lowWpm,int highWpm,int extra){
        if(lowWpm<1||highWpm<lowWpm||extra<0)throw new ArgumentOutOfRangeException();
        double words=Words-(skipRepeated?Repeated:0);
        return (words/highWpm+extra,words/lowWpm+extra);
    }
}

internal sealed class ReviewEstimateDialog:Form
{
    readonly TextBox passage=new(){Multiline=true,MaxLength=500000,ScrollBars=ScrollBars.Vertical,
        AccessibleName="Review text",Dock=DockStyle.Fill,BorderStyle=BorderStyle.FixedSingle,
        PlaceholderText="Paste non-sensitive material here, or use just the word count below."};
    readonly NumericUpDown manual=Number("Word count",0,1000000,0),
        slow=Number("Lower words per minute",1,1500,180),fast=Number("Upper words per minute",1,1500,250),
        extra=Number("Additional minutes",0,1440,0);
    readonly CheckBox skip=new(){Text="Count repeated lines only once",AutoSize=true};
    readonly Label result=new(){AccessibleName="Time estimate",Dock=DockStyle.Fill,ForeColor=Flight.Ink};
    static NumericUpDown Number(string name,int min,int max,int value)=>new(){
        AccessibleName=name,Minimum=min,Maximum=max,Value=value,Width=100,ThousandsSeparator=true};
    ReviewEstimate measured;
    internal ReviewEstimateDialog(){
        Text="DeskPilot  /  Estimate time";
        Font=Flight.Face(10);ForeColor=Flight.Ink;BackColor=Flight.Base;
        StartPosition=FormStartPosition.CenterParent;
        AutoScaleMode=AutoScaleMode.Dpi;AutoScaleDimensions=new SizeF(96,96);
        ClientSize=new(600,510);MinimumSize=new(490,440);ShowInTaskbar=false;
        var layout=new TableLayoutPanel{Dock=DockStyle.Fill,Padding=new(16),ColumnCount=1,RowCount=8};
        layout.ColumnStyles.Add(new(SizeType.Percent,100));
        for(int i=0;i<layout.RowCount;i++)layout.RowStyles.Add(new(i==1?SizeType.Percent:SizeType.AutoSize,100));
        Controls.Add(layout);
        Label Caption(string text)=>new(){Text=text,AutoSize=true,Margin=new(3,6,4,6)};
        FlowLayoutPanel Row(params Control[] controls){
            var row=new FlowLayoutPanel{AutoSize=true,Dock=DockStyle.Fill,Margin=Padding.Empty};
            row.Controls.AddRange(controls);
            return row;
        }
        layout.Controls.Add(Caption("Plan your own review locally. No model calls, screen actions or saved text."));
        layout.Controls.Add(passage);
        layout.Controls.Add(Row(Caption("Word count"),manual,skip));
        layout.Controls.Add(Row(Caption("Reading speed"),slow,Caption("to"),fast,Caption("words/min")));
        layout.Controls.Add(Row(Caption("Extra minutes for decisions, images, research and writing"),extra));
        layout.Controls.Add(Caption("Change the sample speeds to match your reading. Extra time starts at zero."));
        result.AutoSize=true;
        result.MinimumSize=new(0,64);
        layout.Controls.Add(result);
        var clear=new Button{Text="Clear",AutoSize=true,ForeColor=SystemColors.ControlText,UseVisualStyleBackColor=true};
        var done=new Button{Text="Close",AutoSize=true,ForeColor=SystemColors.ControlText,UseVisualStyleBackColor=true,DialogResult=DialogResult.Cancel};
        layout.Controls.Add(Row(clear,done));
        CancelButton=done;
        clear.Click+=(_,_)=>{passage.Clear();manual.Value=extra.Value=0;skip.Checked=false;passage.Focus();};
        passage.TextChanged+=(_,_)=>{measured=ReviewEstimate.Analyze(passage.Text);RefreshEstimate();};
        foreach(var n in new[]{manual,slow,fast,extra})n.ValueChanged+=(_,_)=>RefreshEstimate();
        skip.CheckedChanged+=(_,_)=>RefreshEstimate();
        RefreshEstimate();
    }

    void RefreshEstimate(){
        bool pasted=passage.TextLength>0;
        manual.Enabled=!pasted;
        skip.Enabled=pasted&&measured.Repeated>0;
        var data=pasted?measured:new ReviewEstimate((int)manual.Value,0,0);
        if(slow.Value>fast.Value){result.Text="The first speed must be at most the second speed.";return;}
        if(data.Words==0){result.Text="Enter a word count or paste text to see the reading range.";return;}
        bool omit=skip.Enabled&&skip.Checked;
        var read=data.Minutes(omit,(int)slow.Value,(int)fast.Value,0);
        var total=data.Minutes(omit,(int)slow.Value,(int)fast.Value,(int)extra.Value);
        static string Range((double Low,double High) t)=>t.High<1?
            $"{Math.Ceiling(t.Low*60)}–{Math.Ceiling(t.High*60)} sec":$"{t.Low:F1}–{t.High:F1} min";
        result.Text=$"{data.Words:N0} words"+(pasted?$"  ·  {data.Repeated:N0} in repeated lines  ·  {data.Questions} lines ending in ?":"")+
            $"\nReading {Range(read)}  ·  With extras {Range(total)}"+
            "\nOnly the extra minutes you enter are included beyond reading.";
    }
}
