using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using DeskPilot;

internal static class UiTrial
{
    static void Check(bool ok,string test){
        if(!ok)throw new Exception(test);
        Console.WriteLine("PASS  "+test);
    }
    public static int HiddenSettings(string? preview=null){
        using var view=new Workspace();
        var button=view.Controls.OfType<FlightButton>().Single(b=>b.Text=="Settings");
        typeof(Control).GetMethod("OnClick",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic)!
            .Invoke(button,[EventArgs.Empty]);
        var models=view.Controls.OfType<ChoiceStrip>().Single(b=>b.AccessibleName=="Model");
        var choices=models.Controls.OfType<FlightButton>().ToArray();
        Check(choices.Length==4&&choices[0].Selected&&choices[0].Text.Contains("Terra")&&choices[1].Text=="Haiku · Med"&&choices[2].Text=="Terra · Low"&&choices[3].Text=="Haiku API","model and effort choices");
        Check(choices.All(c=>models.ClientRectangle.Contains(c.Bounds)&&c.Width>85),"all model choices fit");
        var tier=view.Controls.OfType<ChoiceStrip>().Single(c=>c.AccessibleName=="Inference");
        Check(tier.Enabled&&tier.Top>=models.Bottom&&tier.Controls.Count==2,"two separate Terra inference options");
        models.SelectedIndex=1;
        Check(!tier.Enabled,"Fast only applies to Terra Medium");
        Check(choices[1].Selected&&!choices[0].Selected,"change to Haiku");
        models.SelectedIndex=0;
        var vision=view.Controls.OfType<ChoiceStrip>().Single(c=>c.AccessibleName=="Live vision");
        var modes=vision.Controls.OfType<FlightButton>().ToArray();
        Check(modes.Length==4&&modes[0].Selected&&modes[3].Text=="Snapshots","optional snapshot mode with Hybrid default");
        Check(modes.All(c=>vision.ClientRectangle.Contains(c.Bounds)&&c.Width>85),"all capture options fit");
        var switches=view.Controls.OfType<FlightSwitch>().ToArray();
        var research=switches.Single(s=>s.Text=="Auto mode");
        var focus=switches.Single(s=>s.Text=="Auto context");
        using var quiet=new Callout();
        quiet.Clear();
        Check(!quiet.IsHandleCreated&&!quiet.Visible&&quiet.Snapshot().cue==null,"normal input creates no overlay handle");
        Check(switches.Single(s=>s.Text=="Visual guides").Checked,"guidance is available on request");
        Check(!view.Visible,"settings fixture uses no foreground window");
        Check(research.Checked&&focus.Checked,"both automation and context default on");
        var picker=view.Controls.OfType<ComboBox>().Single(c=>c.AccessibleName=="Mode");
        Check(picker.DropDownStyle==ComboBoxStyle.DropDownList&&picker.Items.Cast<string>().SequenceEqual(["Human","Robot"])&&
            view.SelectedPace==Pace.Humanized,"Human is the default in a two-mode dropdown");
        Check(picker.Top>=tier.Bottom&&picker.Bottom<=view.Controls.OfType<ChoiceStrip>().Single(c=>c.AccessibleName=="Live vision").Top,
            "mode picker fits between inference and vision");
        void Render(string mode){
            if(preview==null)return;
            view.Opacity=0;
            view.ShowInTaskbar=false;
            view.Show();
            try{
                picker.DroppedDown=true;
                Check(picker.DroppedDown&&picker.Items.Count==2,"native popup opens for "+mode);
                picker.DroppedDown=false;
                using var pixels=new Bitmap(view.Width,view.Height);
                view.DrawToBitmap(pixels,view.ClientRectangle);
                pixels.Save(preview+"-"+mode+".png",ImageFormat.Png);
            }finally{view.Hide();}
        }
        Render("human");
        picker.SelectedIndex=1;
        Render("robot");
        Check(view.SelectedPace==Pace.Robot&&choices[0].Selected&&research.Checked&&focus.Checked,"Robot keeps model and automation settings");
        picker.SelectedIndex=0;
        Check(view.SelectedPace==Pace.Humanized,"Human restores coordinated pacing");
        Check(view.ClientRectangle.Contains(research.Bounds)&&research.Bottom<focus.Top,"research row fits above context");
        research.Checked=false;
        Check(!research.Checked&&focus.Checked,"settings are independent");
        research.Checked=true;
        return 0;
    }
}
