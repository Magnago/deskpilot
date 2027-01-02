global using System.IO;
using System.Diagnostics;
namespace DeskPilot;

static class Program
{
    internal static string Version=>typeof(Program).Assembly.GetName().Version!.ToString(3);
    [STAThread]
    static void Main(string[] args) {
        using var instance=new InstanceGate(InstanceGate.Slot(args));
        if(!instance.Primary)return;
        ApplicationConfiguration.Initialize();
        Look.Remember(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"DeskPilot","look.txt"));
        using Form form=new Workspace();
        if(args.Contains("--evaluation"))form.Text+="   [test]";
        form.Shown+=(_,_)=>instance.Listen(()=>{
            if(form.IsDisposed||!form.IsHandleCreated)return;
            try{
                form.BeginInvoke(()=>{
                    if(form is Workspace {Stowed:true} away){away.Reveal();return;}
                    if(form.IsDisposed||!form.Visible||!form.Enabled||
                       form is Workspace {IsRunning:true})return;
                    if(form.WindowState==FormWindowState.Minimized)form.WindowState=FormWindowState.Normal;
                    form.Activate();
                    Desktop.SetForegroundWindow(form.Handle);
                });
            }catch(InvalidOperationException)when(form.IsDisposed||!form.IsHandleCreated){ }
        });
        Application.Run(form);
    }
}

internal static class Style
{
    public static readonly Color Bg=Color.FromArgb(19,25,30),Surface=Color.FromArgb(33,43,51),Ink=Color.FromArgb(244,247,250),
        Muted=Color.FromArgb(176,193,204),Green=Color.FromArgb(168,235,163);
    public static Button Action(string text,int width, bool primary=false)
    {
        var b=new Button{Text=text,Width=width,Height=42,FlatStyle=FlatStyle.Flat,BackColor=primary?Green:Surface,
            ForeColor=primary?Bg:Ink,Cursor=Cursors.Hand,UseVisualStyleBackColor=false};
        b.FlatAppearance.BorderSize=0;
        return b;
    }
}
