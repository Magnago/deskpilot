using Microsoft.Win32;
namespace DeskPilot;

internal enum Theme{Dark,Light,System}

// Dark, light, or whatever Windows uses. Everything DeskPilot draws takes its colours from here.
internal static class Look
{
    // Each row is one role: its dark colour, then its light one.
    static readonly int[,] roles={
        {0x1c1c28,0xfefdff}, // Shell
        {0x282838,0xf1eff9}, // Tile
        {0x34344a,0xdcd8ec}, // Edge
        {0xf5f5ff,0x211f33}, // Ink
        {0xb2b4c9,0x55536c}, // Soft
        {0xa8abc3,0x605e77}, // Dim
        {0xb5a6ff,0x6249dc}, // Violet
        {0x79dcff,0x0a6fa8}, // Sky
        {0x393454,0xe8e3ff}, // Active
        {0xffabbd,0xbd3055}, // Rose
        {0x74e1c2,0x0b7a5e}, // Mint
    };
    internal static Theme Choice{get;private set;}
    internal static bool Light{get;private set;}
    // Follows the Windows setting "Transparency effects".
    internal static bool Glass{get;private set;}=WantsGlass();
    // How much of its own colour a surface keeps over the blurred screen.
    internal static double Body=>Glass?Light?.78:.76:1;
    internal static event Action? Changed;
    internal static Color Role(int i)=>Flight.Hex(roles[i,Light?1:0]);
    internal static Color Pick(int dark,int light)=>Flight.Hex(Light?light:dark);
    internal static string Scrollbars=>Light?"Explorer":"DarkMode_Explorer";

    internal static void Choose(Theme theme){
        Choice=theme;
        Save();Refresh();
    }
    internal static void Refresh(){
        bool light=Choice==Theme.Light||Choice==Theme.System&&WindowsIsLight();
        bool glass=WantsGlass();
        if(light==Light&&glass==Glass)return;
        Repainted=light!=Light;
        Light=light;Glass=glass;Changed?.Invoke();
    }
    // Colours only swap when the theme itself changed.
    internal static bool Repainted{get;private set;}
    internal static bool GlassFailed{get;private set;}
    internal static void LoseGlass(){GlassFailed=true;Refresh();}
    static bool WantsGlass()=>!GlassFailed&&!SystemInformation.HighContrast&&Setting("EnableTransparency",1)!=0;
    static bool WindowsIsLight()=>Setting("AppsUseLightTheme",1)!=0;
    static int Setting(string name,int normal){
        try{return Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",name,normal) is int value?value:normal;}
        catch(Exception e)when(e is System.Security.SecurityException or IOException){return normal;}
    }
    // The same role in the look that is now in use. Other colours stay as they are.
    internal static Color Swap(Color old){
        for(int i=0;i<roles.GetLength(0);i++)
            if((old.ToArgb()&0xffffff)==roles[i,Light?0:1])return Role(i);
        return old;
    }
    internal static string Swap(string rtf){
        static string Entry(int rgb)=>$@"\red{rgb>>16&255}\green{rgb>>8&255}\blue{rgb&255};";
        for(int i=0;i<roles.GetLength(0);i++)rtf=rtf.Replace(Entry(roles[i,Light?0:1]),Entry(roles[i,Light?1:0]));
        return rtf;
    }
    internal static void Repaint(Control root){
        foreach(Control c in root.Controls){
            c.BackColor=Swap(c.BackColor);
            if(c is RichTextBox{TextLength:>0} box&&box.Multiline&&root is not ConversationView)box.Rtf=Swap(box.Rtf!);
            else c.ForeColor=Swap(c.ForeColor);
            Repaint(c);c.Invalidate();
        }
        root.BackColor=Swap(root.BackColor);root.ForeColor=Swap(root.ForeColor);root.Invalidate();
    }

    // One word in a file. Only the app itself remembers; tests leave the file alone.
    static string? file;
    internal static void Remember(string path){
        file=path;
        try{if(Enum.TryParse(File.ReadAllText(path).Trim(),true,out Theme saved)&&Enum.IsDefined(saved))Choice=saved;}
        catch(Exception e)when(e is IOException or UnauthorizedAccessException){/* First start. */}
        Refresh();
    }
    internal static void Forget()=>file=null;
    static void Save(){
        if(file==null)return;
        try{Directory.CreateDirectory(Path.GetDirectoryName(file)!);File.WriteAllText(file,Choice.ToString());}
        catch(Exception e)when(e is IOException or UnauthorizedAccessException){/* The look still applies until the app closes. */}
    }
}
