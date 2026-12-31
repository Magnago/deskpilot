using DeskPilot;
using System.Reflection;

internal static class WindowPickChecks
{
    internal static void Run(){
        var picked=new WindowContext(10,1,1,1,null);
        var recent=new WindowContext(20,2,2,2,null);
        int queries=0;
        WindowContext? Identify(nint handle){queries++;return handle==recent.Window?recent:null;}
        Checks.Check(Workspace.RequestContext(false,true,picked,20,Identify)==(recent,false)&&queries==1,
            "Auto context uses the immediately preceding window instead of a stale manual pick");
        Checks.Check(Workspace.RequestContext(false,true,picked,30,Identify)==(null,false)&&queries==2,
            "Ineligible foreground cannot fall back to another window");
        Checks.Check(Workspace.RequestContext(false,false,picked,20,Identify)==(picked,false)&&queries==2,
            "Manual mode uses an explicit choice only");
        Checks.Check(Workspace.RequestContext(false,false,null,20,Identify)==(null,false)&&queries==2,
            "Disabled auto context does not inspect the previous window");
        Checks.Check(Workspace.RequestContext(true,true,picked,20,Identify)==(null,true)&&queries==2,
            "Resuming retains the session window");
        Checks.Check(Workspace.RequestContext(false,true,null,0,Identify)==(null,true)&&queries==2,
            "An immediate follow-up can retain the existing session");
        Checks.Check(Workspace.PickerKey==(uint)Keys.F9&&Workspace.PickerModifiers==0x4006&&Workspace.PickerShortcut=="Ctrl+Shift+F9",
            "Manual shortcut text and registration agree");
    }

    sealed class Fixture:Form
    {
        protected override bool ShowWithoutActivation=>true;
        internal Fixture(){
            ShowInTaskbar=false;Opacity=0;StartPosition=FormStartPosition.Manual;
            Location=new(-20000,-20000);Size=new(300,160);Text="Local check";
        }
    }
    // Feed activation notifications for owned fixtures into the real workspace
    // handler. No focus switching, user keystrokes, model or screen capture.
    internal static int LocalWindows(){
        using var view=new Workspace();
        using var a=new Fixture();
        using var b=new Fixture();
        using var dialog=new Fixture{Owner=view};
        a.Show();b.Show();
        var flag=BindingFlags.Instance|BindingFlags.NonPublic;
        var method=typeof(Workspace).GetMethod("ObserveActivation",flag)!;
        var field=typeof(Workspace).GetField("previousWindow",flag)!;
        var toggle=view.Controls.OfType<FlightSwitch>().Single(x=>x.Text=="Auto context");
        nint Previous()=>(nint)field.GetValue(view)!;
        void From(Form source)=>method.Invoke(view,[Message.Create(view.Handle,6,1,source.Handle)]);
        From(a);
        Checks.Check(Previous()==a.Handle&&Desktop.IdentifyContext(Previous())?.Window==a.Handle,"First window qualifies");
        From(b);
        Checks.Check(Previous()==b.Handle&&Desktop.IdentifyContext(Previous())?.Window==b.Handle,"New foreground replaces the first");
        From(dialog);
        Checks.Check(Previous()==b.Handle,"DeskPilot dialog preserves user window");
        b.Hide();
        Checks.Check(Workspace.RequestContext(false,true,null,Previous(),Desktop.IdentifyContext)==(null,false),"Hidden target is rejected");
        toggle.Checked=false;
        From(a);
        Checks.Check(Previous()==0,"Manual mode ignores activation");
        toggle.Checked=true;
        From(a);
        Checks.Check(Previous()==a.Handle,"Auto selection resumes after toggling");
        if(!Desktop.RegisterHotKey(view.Handle,55,Workspace.PickerModifiers,Workspace.PickerKey))
            throw new Exception("Shortcut already reserved");
        try{Checks.Check(true,"Manual shortcut registration available");}
        finally{Desktop.UnregisterHotKey(view.Handle,55);}
        return 0;
    }
}
