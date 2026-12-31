using DeskPilot;

static class ReviewEstimateChecks
{
    internal static void Run(){
        var empty=ReviewEstimate.Analyze("   \r\n");
        Checks.Check(empty==default,"Empty text has no estimated reading time");
        var example=ReviewEstimate.Analyze("A new idea?\r\nOne more.\n A   NEW idea? \nDon't skip João.");
        Checks.Check(example==new ReviewEstimate(11,3,2),"Review counts repeated lines, contractions and accents");
        var review=new ReviewEstimate(900,150,3);
        Checks.Check(review.Minutes(false,180,250,0)==(3.6,5),"Review range includes repeats by default");
        Checks.Check(review.Minutes(true,150,250,2)==(5,7),"Review range allows explicit repeats and optional extra time");
        try{review.Minutes(false,300,200,0);throw new Exception("Inverted review speeds allowed");}
        catch(ArgumentOutOfRangeException){}
        using var dialog=new ReviewEstimateDialog();
        var layout=dialog.Controls.OfType<TableLayoutPanel>().Single();
        var text=layout.Controls.OfType<TextBox>().Single();
        var label=layout.Controls.OfType<Label>().Single(l=>l.AccessibleName=="Time estimate");
        var widgets=layout.Controls.OfType<FlowLayoutPanel>().SelectMany(f=>f.Controls.Cast<Control>()).ToArray();
        var count=widgets.OfType<NumericUpDown>().Single(n=>n.AccessibleName=="Word count");
        count.Value=900;
        Checks.Check(label.Text.Contains("min")&&count.Enabled,"Count-only planning without private text");
        text.Text=string.Concat(Enumerable.Repeat("A short example.\r\n",2500));
        var skip=widgets.OfType<CheckBox>().Single();
        Checks.Check(!count.Enabled&&skip.Enabled&&label.Text.Contains("min"),"Local review handles long pasted text");
        skip.Checked=true;
        Checks.Check(label.Text.Contains("sec")&&!dialog.Visible,"Repeated text can be discounted without opening a session");
        text.Clear();
        Checks.Check(count.Enabled&&!skip.Enabled&&label.Text.Contains("min"),"Clearing pasted text restores count-only mode");
    }
}
