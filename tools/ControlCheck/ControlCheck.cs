// Standalone read-only check for PauseHelper. No clicks, capture, window changes or network.
// Only aggregate statistics and known category names leave the UI Automation reader.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Automation;
using Accessibility;

internal static class ControlCheck
{
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    delegate bool WindowReader(IntPtr h,IntPtr parameter);
    [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr parent,WindowReader read,IntPtr parameter);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr h,System.Text.StringBuilder s,int count);
    [DllImport("oleacc.dll")] static extern int AccessibleObjectFromWindow(IntPtr h,uint type, ref Guid iid,
        [MarshalAs(UnmanagedType.Interface)] out IAccessible root);
    [DllImport("oleacc.dll")] static extern int AccessibleChildren(IAccessible parent, int from, int count,
        [Out,MarshalAs(UnmanagedType.LPArray,SizeParamIndex=2)] object[] children, out int returned);
    // Read the MSAA client object only. Never request a value, focus, navigate or execute an action.
    sealed class Legacy
    {
        int total,named,action,errors;
        bool limited;
        readonly Dictionary<string,int> hits=categories.ToDictionary(x=>x,x=>0);
        readonly SortedDictionary<int,int> roles=new SortedDictionary<int,int>();
        void Visit(IAccessible a,int id,int depth)
        {
            if(depth>42 || total>=1500){limited=true;return;}
            total++;
            int role=0;
            try{role=Convert.ToInt32(a.get_accRole(id));}catch{errors++;}
            int n;roles.TryGetValue(role,out n);roles[role]=n+1;
            // Omit edit controls and private values. Discard unrelated element names.
            if(role!=42)
            {
                try{
                    string name=a.get_accName(id);
                    if(!String.IsNullOrWhiteSpace(name))named++;
                    string key=Classify(name);
                    if(key!=null){
                        hits[key]++;
                        if(!String.IsNullOrWhiteSpace(a.get_accDefaultAction(id)))action++;
                    }
                }catch{errors++;}
            }
            if(id!=0 || limited)return;
            try{
                int count=a.accChildCount;
                if(count<=0)return;
                if(count>1500)count=1500;
                var children=new object[count];
                int number;
                if(AccessibleChildren(a,0,count,children,out number)<0){errors++;return;}
                for(int i=0;i<number && !limited;i++)
                {
                    var child=children[i] as IAccessible;
                    if(child!=null)Visit(child,0,depth+1);
                    else if(children[i] is int && (int)children[i]>0)Visit(a,(int)children[i],depth+1);
                    else errors++;
                }
            }catch{errors++;}
        }
        public void Scan(IntPtr h,string part)
        {
            IAccessible client;
            Guid id=typeof(IAccessible).GUID;
            int hr=AccessibleObjectFromWindow(h,0xFFFFFFFC,ref id,out client);
            if(hr<0 || client==null){Console.WriteLine("MSAA "+part+" unavailable "+hr);return;}
            Visit(client,0,0);
            Console.WriteLine("MSAA "+part+" nodes="+total+" named="+named+" targetActions="+action+
                " errors="+errors+" limited="+limited);
            Console.WriteLine("roles "+String.Join(" ",roles.Select(x=>x.Key+"="+x.Value)));
            Console.WriteLine(String.Join(" ",hits.Select(x=>x.Key+"="+x.Value)));
        }
    }
    internal static void Compare(IntPtr h,int pid)
    {
        var views=new List<IntPtr>();
        int count=0;
        EnumChildWindows(h,delegate(IntPtr child,IntPtr unused)
        {
            count++;
            if(!Same(child,pid))return true;
            var s=new System.Text.StringBuilder(130);
            GetClassName(child,s,s.Capacity);
            if(s.ToString()=="Chrome_RenderWidgetHostHWND")views.Add(child);
            return true;
        },IntPtr.Zero);
        Console.WriteLine("childWindows="+count+" sameProcessRendererViews="+views.Count);
        new Legacy().Scan(h,"main");
        foreach(IntPtr child in views)
        {
            if(!Same(child,pid))continue;
            new Legacy().Scan(child,"renderer");
            try{Read(child,0);}catch(Exception ex){Console.WriteLine("renderer UIA unavailable "+ex.GetType().Name);}
        }
    }
    static readonly string[] categories={"start","stop","resumeClock","pauseClock","library","siege","apex","otherGame","timer"};
    internal static string Classify(string name)
    {
        if(String.IsNullOrWhiteSpace(name) || name.Length>80)return null;
        string s=name.Replace(" ","").Replace("　","").Replace("：",":").Trim().ToLowerInvariant();
        switch(s)
        {
            case "开始加速":return "start";
            case "停止加速":case "结束加速":case "断开加速":return "stop";
            case "开启时长":case "恢复时长":return "resumeClock";
            case "暂停时长":return "pauseClock";
            case "我的加速":return "library";
            case "彩虹六号:围攻x":case "彩虹六号围攻x":case "彩虹六号:围攻":case "彩虹六号围攻":case "rainbowsixsiege":case "rainbowsixsiegex":return "siege";
            case "apex英雄":case "apexlegends":return "apex";
            case "杀手暗杀世界":case "三角洲行动":case "gta5":case "gta5增强版":case "极限竞速:地平线5":case "极限竞速地平线5":return "otherGame";
        }
        if(System.Text.RegularExpressions.Regex.IsMatch(s,@"^\d{1,3}:\d{2}:\d{2}$"))return "timer";
        return null;
    }
    sealed class Record
    {
        public int Count,Enabled,InView,Invoke,Ready,Select,Toggle;
        public readonly SortedSet<string> Kinds=new SortedSet<string>();
        public void See(AutomationElement e, ControlType t)
        {
            var c=e.Cached;
            bool invoke=(bool)e.GetCachedPropertyValue(AutomationElement.IsInvokePatternAvailableProperty);
            if(t!=null)Kinds.Add(t.ProgrammaticName.Replace("ControlType.",""));
            Count++;
            if(c.IsEnabled)Enabled++;
            if(!c.IsOffscreen)InView++;
            if(invoke)Invoke++;
            if(c.IsEnabled && !c.IsOffscreen && invoke)Ready++;
            if((bool)e.GetCachedPropertyValue(AutomationElement.IsSelectionItemPatternAvailableProperty))Select++;
            if((bool)e.GetCachedPropertyValue(AutomationElement.IsTogglePatternAvailableProperty))Toggle++;
        }
        public override string ToString()
        {
            return "hits="+Count+" enabled="+Enabled+" inView="+InView+" invoke="+Invoke+
                " invokeInViewEnabled="+Ready+" select="+Select+" toggle="+Toggle+" types="+String.Join(",",Kinds);
        }
    }
    internal static void Read(IntPtr handle, int round)
    {
        var root=AutomationElement.FromHandle(handle);
        var request=new CacheRequest{TreeScope=TreeScope.Element, TreeFilter=Automation.RawViewCondition,AutomationElementMode=AutomationElementMode.None};
        foreach(var prop in new[]{AutomationElement.NameProperty, AutomationElement.ControlTypeProperty,
            AutomationElement.IsEnabledProperty, AutomationElement.IsOffscreenProperty,
            AutomationElement.IsInvokePatternAvailableProperty,AutomationElement.IsSelectionItemPatternAvailableProperty,
            AutomationElement.IsTogglePatternAvailableProperty}) request.Add(prop);
        AutomationElementCollection items;
        using(request.Activate()) items=root.FindAll(TreeScope.Descendants,Condition.TrueCondition);
        var summary=categories.ToDictionary(x=>x,x=>new Record());
        var types=new SortedDictionary<string,int>();
        int named=0,errors=0,invokable=0,visible=0;
        foreach(AutomationElement item in items)
        {
            try{
                var c=item.Cached;
                var t=c.ControlType;
                string key=t==null?"unknown":t.ProgrammaticName.Replace("ControlType.","");
                int n;types.TryGetValue(key,out n);types[key]=n+1;
                if(!c.IsOffscreen)visible++;
                if((bool)item.GetCachedPropertyValue(AutomationElement.IsInvokePatternAvailableProperty))invokable++;
                string label=c.Name;
                if(!String.IsNullOrWhiteSpace(label))named++;
                var bucket=Classify(label);
                if(bucket!=null)summary[bucket].See(item,t);
            }catch(Exception){errors++;}
        }
        string subject=round==0?"UIA renderer":"UIA main sample="+round+" minimized="+IsIconic(handle);
        Console.WriteLine(subject+" descendants="+items.Count+" named="+named+
            " inView="+visible+" invoke="+invokable+" errors="+errors);
        Console.WriteLine("types "+String.Join(" ",types.Select(x=>x.Key+"="+x.Value)));
        Console.WriteLine("labelMatches="+summary.Values.Sum(r=>r.Count));
        foreach(var entry in summary)if(entry.Value.Count>0)Console.WriteLine(entry.Key+" "+entry.Value);
    }
    static bool Same(IntPtr h,int id)
    {
        uint actual;
        return GetWindowThreadProcessId(h,out actual)!=0 && actual==id;
    }
    [MTAThread]
    public static int Main()
    {
        try
        {
            int id=0;IntPtr h=IntPtr.Zero;
            int session;
            using(var self=Process.GetCurrentProcess())session=self.SessionId;
            foreach(var p in Process.GetProcessesByName("leigod"))
            using(p)
            {
                if(p.SessionId!=session || p.MainWindowHandle==IntPtr.Zero ||
                   !p.MainWindowTitle.Contains("雷神加速器"))continue;
                if(h!=IntPtr.Zero){Console.WriteLine("ambiguous window");return 2;}
                h=p.MainWindowHandle;id=p.Id;
            }
            if(h==IntPtr.Zero || !Same(h,id)){Console.WriteLine("no LeiGod window");return 2;}
            var before=GetForegroundWindow();
            bool mini=IsIconic(h);
            Console.WriteLine("minimized="+mini+" visibleStyle="+IsWindowVisible(h)+" foreground="+(before==h));
            for(int i=1;i<=3;i++)
            {
                if(i>1)Thread.Sleep(950);
                if(!Same(h,id) || mini!=IsIconic(h)){Console.WriteLine("state changed");return 3;}
                Read(h,i);
                if(i==1 && Same(h,id))Compare(h,id);
            }
            if(Same(h,id) && mini==IsIconic(h))NativeCheck.Inspect(h);
            bool stable=Same(h,id) && mini==IsIconic(h);
            Console.WriteLine("sameWindowAndState="+stable+" sameForeground="+(before==GetForegroundWindow()));
            return stable?0:3;
        }
        catch(Exception ex){Console.WriteLine("probe error "+ex.GetType().Name+" "+ex.HResult);return 4;}
    }
}
