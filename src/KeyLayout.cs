using System.Runtime.InteropServices;

namespace DeskPilot;

// Extended marks the E0 keys. Held lists the modifiers in press order.
internal sealed record KeyStroke(ushort Key,ushort Scan,bool Extended,ushort[] Held);

// Finds the physical key that produces one character on the layout the target is using.
// Null means the layout cannot type it exactly, and Unicode delivery is used instead.
internal static class KeyLayout
{
    internal const ushort Shift=16,Control=17,Alt=18,LeftControl=0xA2,AltGr=0xA5;
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern short VkKeyScanExW(char c,nint layout);
    [DllImport("user32.dll")] static extern uint MapVirtualKeyExW(uint code,uint kind,nint layout);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int ToUnicodeEx(uint key,uint scan,byte[] state,[Out] char[] text,int size,uint flags,nint layout);
    [DllImport("user32.dll")] static extern short GetKeyState(int key);
    [DllImport("user32.dll")] static extern nint GetKeyboardLayout(uint thread);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(nint window,nint pid);
    internal static nint Of(nint window)=>GetWindowThreadProcessId(window,0) is var thread&&thread!=0?GetKeyboardLayout(thread):0;
    internal static bool CapsLock=>(GetKeyState(20)&1)!=0;
    // An input method composes several keys into other text, so a key press is not a character there.
    // Primary language numbers: Chinese, Japanese, Korean, Vietnamese, Amharic, Tigrinya and Indic.
    internal static bool Composes(nint layout)=>layout==0||
        ((int)(layout&0x3ff)) is 0x04 or 0x11 or 0x12 or 0x2a or 0x5e or 0x73 or 0x39 or (>=0x45 and <=0x4f) or 0x57 or 0x61||
        // Classic input method handles start with E. ImmIsIME answers yes for every layout on current Windows.
        ((uint)(layout&0xffffffff)>>28)==0xE;
    internal static KeyStroke? Find(char c,nint layout,bool caps){
        if(char.IsControl(c)||char.IsSurrogate(c)||Composes(layout))return null;
        short found=VkKeyScanExW(c,layout);
        if(found==-1)return null;
        ushort key=(ushort)(found&0xff);
        int state=(found>>8)&0xff;
        // Control or Alt alone would be a shortcut. Number pad keys depend on Num Lock.
        if((state&~7)!=0||(state&6) is not (0 or 6)||key is 0 or (>=0x60 and <=0x6f))return null;
        uint scan=MapVirtualKeyExW(key,4,layout);
        if((scan&0xff)==0)return null;
        // Caps Lock reverses Shift for some keys only. Ask the layout instead of guessing.
        foreach(int modifiers in new[]{state,state^1})
            if(Produces(key,scan,modifiers,caps,layout)==c)
                return new(key,(ushort)(scan&0xff),(scan&0xff00)!=0,Modifiers(modifiers));
        return null;
    }
    static ushort[] Modifiers(int state)=>(state&1,state&6) switch{
        (0,0)=>[],(1,0)=>[Shift],(0,_)=>[AltGr],_=>[Shift,AltGr]
    };
    // A dead key returns a negative count, and a ligature more than one character.
    static char? Produces(ushort key,uint scan,int modifiers,bool caps,nint layout){
        var state=new byte[256];
        if((modifiers&1)!=0)state[16]=state[0xA0]=0x80;
        if((modifiers&6)!=0)state[17]=state[0xA2]=state[18]=state[0xA5]=0x80;
        if(caps)state[20]=1;
        state[key]=0x80;
        var text=new char[8];
        // Flag 4 leaves the keyboard's own dead-key state untouched.
        return ToUnicodeEx(key,scan,state,text,text.Length,4,layout)==1?text[0]:null;
    }
    internal static ushort ScanOf(ushort key,nint layout=0)=>(ushort)(MapVirtualKeyExW(key,4,layout==0?GetKeyboardLayout(0):layout)&0xff);
}
