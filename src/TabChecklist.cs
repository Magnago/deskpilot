using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows.Automation;

namespace DeskPilot;

// Scoped to one visible tab strip inside a document. Never inspect browser
// chrome or invoke controls. Only ordinal counts go into the planner packet.
internal sealed class TabChecklist
{
    readonly int declared;
    internal TabChecklist(int size){count=declared=size;}
    internal sealed record View(string Strip,int Count,int Index,bool Ready,int Content);
    readonly HashSet<int> seen=[];
    string? strip;
    int count,blocked,waiting;
    internal int Remaining=>Math.Max(0,count-seen.Count);
    internal bool Complete=>count>0&&seen.Count==count;
    internal string Status=>count==0?"In-page tabs / coverage unknown":
        $"In-page tabs / {seen.Count} of {count} panels observed";
    internal static TabChecklist? For(string goal){
        if(goal.Length>4096||InputRules.NoScreen(goal)||InputRules.Private(goal)||
           InputRules.Has(goal,@"browser tabs?|new tabs?|abas? do navegador|except|exceto|(?:don't|do not|never|não) (?:read|inspect|check|review|compare|visit|open|leia|verifique|abra)"))return null;
        var m=Regex.Match(goal,@"\b(?:read|inspect|check|review|compare|visit|open|leia|verifique|abra)\s+(?:(?:all|both|every|each|todas|ambas|cada)\s+)(?:of\s+)?(?:the\s+|as\s+)?(?:(?<n>[1-9]|1[0-2])\s+)?(?:in[- ]page |page |visible |content |da página )?(?:tabs?|abas?)\b",
            RegexOptions.IgnoreCase|RegexOptions.CultureInvariant|RegexOptions.NonBacktracking);
        if(!m.Success)return null;
        int n=int.TryParse(m.Groups["n"].Value,out int size)?size:InputRules.Has(m.Value,"both|ambas")?2:0;
        return new(n);
    }
    internal static bool DetailedRead(string request)=>InputRules.Has(request,"read|review|compare|leia|verifique|comparar")&&For(request)!=null;
    internal string Hint(View? current){
        var pending=Enumerable.Range(0,count).Where(i=>!seen.Contains(i)&&!(current is {Ready:true}&&i==current.Index));
        return "Use only the requested in-page tab strip. Read each loaded panel, including any exceptions or corrections. "+
            "Do not treat selection, a loading message or a summary as the panel's evidence. Use one tab change per decision. "+
            "Check all requested steps before reporting success. Report anything missing. "+
            (current==null?"Tab state not confirmed.":$"Current tab {current.Index+1} of {current.Count}. "+
            (current.Ready?"Check this panel now.":"Panel still loading or not visible. Wait for its contents.")+
            (strip==current.Strip?" Other unobserved positions: "+string.Join(", ",pending):""));
    }
    internal bool Record(View? before,View? after){
        if(before is not {Ready:true} v||v!=after||v.Count is <2 or >12||v.Index<0||v.Index>=v.Count||
           declared>0&&declared!=v.Count)return false;
        if(strip!=null&&strip!=v.Strip)throw new Handoff("Incomplete. The in-page tab list changed. Coverage is unconfirmed.");
        strip=v.Strip;count=v.Count;
        if(!seen.Add(v.Index))return false;
        blocked=waiting=0;
        return true;
    }
    internal bool Hold(VisualAction[] actions,View? current=null){
        if(Complete)return false;
        if(current!=null&&declared>0&&declared!=current.Count)
            throw new Handoff($"Incomplete. Found {current.Count} in-page tabs, expected {declared}. Check the page.");
        if(current!=null&&strip!=null&&current.Strip!=strip)
            throw new Handoff("Incomplete. The in-page tab list changed. Check the page.");
        if(current is {Ready:false}&&++waiting>=4)
            throw new Handoff($"Incomplete. Tab {current.Index+1} has no confirmed content. "+Status+".");
        // A second click in the same plan could leave a tab without any observation.
        bool leaving=actions.Any(a=>a.Op=="click");
        bool pending=current!=null&&!seen.Contains(current.Index);
        if(!actions.Any(a=>a.MayEdit||a.Op is "done" or "verified")&&
           !(leaving&&(pending||actions.Length>1||current==null)))return false;
        if(++blocked>=2)throw new Handoff("Incomplete. "+Status+". Cannot confirm coverage. No further entry or completion.");
        return true;
    }
    // A slow accessibility provider must not accumulate background probes.
    static readonly SemaphoreSlim gate=new(1);
    internal static async Task<View?> Probe(WindowContext owner,Frame frame,CancellationToken stop,PageReview.Sample? sample=null,string? request=null){
        stop.ThrowIfCancellationRequested();
        if(owner.App?.IsBrowser!=true||frame.Host!=null||!owner.Valid||!frame.SameWindow()||
           frame.Handle!=owner.Window||frame.Pid!=owner.Pid||!gate.Wait(0))return null;
        var work=Task.Run(()=>{
            try{return Read(owner,frame,sample,request);}
            catch(Exception e)when(e is InvalidOperationException or COMException or ElementNotAvailableException or ArgumentException or NotSupportedException){return null;}
            finally{gate.Release();}
        });
        try{return await work.WaitAsync(TimeSpan.FromMilliseconds(550),stop);}
        catch(TimeoutException){return null;}
    }
    static View? Read(WindowContext owner,Frame frame,PageReview.Sample? sample,string? request){
        if(!Desktop.InFront(owner.Window))return null;
        var window=AutomationElement.FromHandle(owner.Window);
        static PropertyCondition Is(ControlType t)=>new(AutomationElement.ControlTypeProperty,t);
        var doc=window.FindFirst(TreeScope.Descendants,Is(ControlType.Document));
        if(doc==null||doc.Current.IsOffscreen||doc.Current.IsPassword)return null;
        var area=doc.Current.BoundingRectangle;
        bool Visible(AutomationElement el){
            var info=el.Current;
            var r=info.BoundingRectangle;
            return !info.IsOffscreen&&!info.IsPassword&&!r.IsEmpty&&r.Width>1&&r.Height>1&&area.IntersectsWith(r);
        }
        var strips=doc.FindAll(TreeScope.Descendants,Is(ControlType.Tab)).Cast<AutomationElement>().Where(Visible).Take(2).ToArray();
        if(strips.Length!=1)return null;
        if(sample!=null&&request!=null)sample.Related=PageReview.Relevant(request,strips[0].Current.Name);
        var items=strips[0].FindAll(TreeScope.Descendants,Is(ControlType.TabItem));
        if(items.Count is <2 or >12)return null;
        var key=new HashCode();
        key.Add(owner.Window);key.Add(owner.Pid);
        foreach(var node in new[]{doc,strips[0]}.Concat(items.Cast<AutomationElement>())){
            if(node.GetRuntimeId() is not {Length:>0} id)return null;
            foreach(int n in id)key.Add(n);
        }
        int index=-1;
        for(int i=0;i<items.Count;i++){
            var item=items[i];
            if(!Visible(item)||!item.TryGetCurrentPattern(SelectionItemPattern.Pattern,out var raw)||
                raw is not SelectionItemPattern state)return null;
            if(!state.Current.IsSelected)continue;
            if(index!=-1)return null;
            index=i;
        }
        if(index<0)return null;
        var panels=doc.FindAll(TreeScope.Descendants,Is(ControlType.Pane)).Cast<AutomationElement>()
            .Where(el=>Visible(el)&&InputRules.Has(el.Current.LocalizedControlType,"tab panel|painel de guias|painel de abas")).Take(2).ToArray();
        string strip=key.ToHashCode().ToString();
        if(panels.Length!=1)return new(strip,items.Count,index,false,0);
        var texts=panels[0].FindAll(TreeScope.Descendants,Is(ControlType.Text));
        var hash=new HashCode();
        bool any=false;
        foreach(AutomationElement text in texts){
            if(!Visible(text))continue;
            var value=text.Current.Name.Trim();
            if(value.Length==0)continue;
            if(InputRules.Has(value,@"^(?:loading|please wait|carregando|aguarde|failed to load|unable to load|error loading)"))
                return new(strip,items.Count,index,false,0);
            sample?.Add(value);
            hash.Add(value);any=true;
        }
        if(!Desktop.InFront(owner.Window)||!frame.SameWindow())return null;
        return new(strip,items.Count,index,any,hash.ToHashCode());
    }
}
