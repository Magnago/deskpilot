using System.Drawing.Imaging;
using System.Reflection;
using DeskPilot;

internal static class UiTrial
{
    static void Check(bool ok,string test){
        if(!ok)throw new Exception(test);
        Console.WriteLine("PASS  "+test);
    }
    public static int HiddenSettings(string? preview=null){
        using var view=new Workspace();
        var click=typeof(Control).GetMethod("OnClick",BindingFlags.NonPublic|BindingFlags.Instance)!;
        void Press(Control button)=>click.Invoke(button,[EventArgs.Empty]);
        T Named<T>(string name) where T:Control=>view.Controls.OfType<T>().Single(b=>b.AccessibleName==name);
        T WithText<T>(string text) where T:Control=>view.Controls.OfType<T>().Single(b=>b.Text==text);
        var settings=WithText<FlightButton>("Settings");
        Press(settings);
        var more=WithText<FlightButton>("Advanced");
        var models=Named<ComboBox>("Model");
        var picker=Named<ChoiceStrip>("Mode");
        var buttons=picker.Controls.OfType<FlightButton>().ToArray();
        var research=WithText<FlightSwitch>("Auto mode");
        var focus=WithText<FlightSwitch>("Auto context");
        var slips=WithText<FlightSwitch>("Simulate typos");
        var manual=WithText<FlightButton>("Select window");
        var automatic=Named<Label>("Automatic window selection");
        var tier=Named<ChoiceStrip>("Inference");
        var vision=Named<ChoiceStrip>("Live vision");
        var duration=Named<ChoiceStrip>("Task time limit");
        var estimate=WithText<FlightButton>("Estimate time");
        using var quiet=new Callout();
        quiet.Clear();
        Check(!quiet.IsHandleCreated&&!quiet.Visible&&quiet.Snapshot().cue==null,"normal input creates no overlay handle");
        Check(!view.Visible,"settings fixture starts without a foreground window");
        var steered=VisionSession.Steer("Book 3 seats.","Make it 5.");
        Check(steered.StartsWith("Book 3 seats.")&&steered.EndsWith("Make it 5.")&&steered.Contains("takes priority"),"a change typed during a task keeps the original request");
        view.Tuck(true);
        Check(view.Tucked&&view.Opacity==0,"the bar gives way to the status badge during a task");
        view.Tuck(false);
        Check(!view.Tucked&&view.Opacity>.5,"the bar returns after a task");
        Check(view.Controls.OfType<ComboBox>().Count()==1&&models.DropDownStyle==ComboBoxStyle.DropDownList&&
            models.Items.Cast<string>().SequenceEqual(["Terra · Medium","Haiku · Medium","Haiku API"]),"single dropdown contains all three models");
        Check(buttons.Select(b=>b.Text).SequenceEqual(["Human","Robot"])&&buttons[1].Selected&&view.SelectedPace==Pace.Robot&&
            !view.AutoEstimate&&!view.DraftCorrections&&!slips.Enabled,"Robot is the default mode");
        var hide=WithText<FlightSwitch>("Background mode");
        Check(!hide.Checked&&!view.Stowed,"Background mode is off by default");
        foreach(var mode in buttons){
            Press(mode);hide.Checked=true;
            Check(hide.Checked&&mode.Selected,"Background mode works with "+mode.Text);
            hide.Checked=false;
        }
        Check(hide.Top>picker.Bottom&&models.Top>hide.Bottom&&hide.Enabled,"Background mode sits between Mode and Model");
        Press(buttons[0]);
        Check(buttons[0].Selected&&view.SelectedPace==Pace.Humanized&&view.AutoEstimate&&slips.Checked&&slips.Enabled&&view.DraftCorrections,"Human has natural timing, live estimates and draft corrections");
        Check(models.Top>picker.Bottom&&more.Top>models.Bottom&&view.ClientRectangle.Contains(more.Bounds),"main rows fit without overlap");
        Check(research.Checked&&focus.Checked&&duration.SelectedIndex==3&&vision.SelectedIndex==0,"automation and context on with Hybrid and 60 minute limit");
        Check(view.Mode==Provider.TerraFast&&tier.Enabled,"Terra Medium defaults to Fast");
        foreach(var (index,mode) in new[]{(1,Provider.Subscription),(2,Provider.Api),(0,Provider.TerraFast)}){
            models.SelectedIndex=index;
            Check(view.Mode==mode&&tier.Enabled==(index==0),"model mapping and inference availability "+mode);
        }
        void Render(string name,bool basic){
            if(preview==null)return;
            view.Opacity=0;
            view.ShowInTaskbar=false;
            view.Show();
            try{
                Check(models.Visible==basic&&picker.Visible==basic&&research.Visible!=basic&&tier.Visible!=basic&&
                    estimate.Visible!=basic&&focus.Visible!=basic&&duration.Visible!=basic&&vision.Visible!=basic,"page visibility "+name);
                if(basic){
                    models.DroppedDown=true;
                    Check(models.DroppedDown&&models.Items.Count==3,"native model dropdown opens");
                    models.DroppedDown=false;
                }
                using var pixels=new Bitmap(view.Width,view.Height);
                view.DrawToBitmap(pixels,view.ClientRectangle);
                pixels.Save(preview+"-"+name+".png",ImageFormat.Png);
            }finally{view.Hide();}
        }
        int compact=view.Height;
        Render("human",true);
        Press(buttons[1]);
        Check(buttons[1].Selected&&view.SelectedPace==Pace.Robot&&!view.AutoEstimate&&!view.DraftCorrections&&
            !slips.Enabled&&research.Checked&&focus.Checked&&view.Mode==Provider.TerraFast,"Robot bypasses forecast and corrections, retains automatic operation");
        Render("robot",true);
        Press(buttons[0]);
        Press(more);
        Check(more.Text=="Back"&&view.Height>compact&&slips.Enabled&&view.DraftCorrections,"Advanced opens and Human restores its defaults");
        Check(estimate.Width>100&&estimate.Left>=slips.Right&&view.ClientRectangle.Contains(estimate.Bounds),"local estimate fits next to draft options");
        Check(vision.Controls.Count==4&&vision.Controls.Cast<Control>().All(c=>vision.ClientRectangle.Contains(c.Bounds)&&c.Width>85),"all capture options fit");
        Check(view.ClientRectangle.Contains(research.Bounds)&&research.Bottom<focus.Top,"automation fits above context");
        Check(!manual.Enabled&&automatic.Width>100,"automatic selection hides manual picker");
        Check(WithText<FlightSwitch>("Visual guides").Checked,"guidance is available on request");
        Render("advanced",false);
        focus.Checked=false;
        Check(manual.Enabled&&manual.Bounds==automatic.Bounds&&view.Controls.OfType<Label>().Any(x=>x.Text.Contains(Workspace.PickerShortcut)),"manual shortcut remains available");
        research.Checked=false;slips.Checked=false;tier.SelectedIndex=0;
        Press(more);
        Press(buttons[1]);Press(buttons[0]);
        Check(!focus.Checked&&!research.Checked&&!view.DraftCorrections&&view.Mode==Provider.Terra,"explicit user choices survive mode changes");
        Press(more);Press(settings);Press(settings);
        Check(more.Text=="Advanced"&&view.Height==compact,"reopening settings always returns to compact page");
        return 0;
    }
}
