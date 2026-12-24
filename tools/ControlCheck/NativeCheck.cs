using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Threading;

// Use only the Windows UIAutomationCore type library, in memory with REGKIND_NONE.
// This is independent of the managed .NET UI Automation reader used in 3.9.
internal sealed class NativeCheck : ITypeLibImporterNotifySink
{
    [DllImport("oleaut32.dll",CharSet=CharSet.Unicode,PreserveSig=false)]
    static extern void LoadTypeLibEx(string file,int kind,out ITypeLib tlb);
    public void ReportEvent(ImporterEventKind kind,int code,string message){}
    public Assembly ResolveRef(object typeLib){return typeof(Accessibility.IAccessible).Assembly;}
    readonly Assembly types;
    object Call(string type,object target,string method,params object[] args)
    {
        var t=types.GetType("Reader."+type,true);
        var fn=t.GetMethods().First(x=>x.Name==method && x.GetParameters().Length==args.Length);
        var p=fn.GetParameters();
        for(int i=0;i<p.Length;i++)
        {
            var k=p[i].ParameterType;
            if(k.IsEnum)args[i]=Enum.ToObject(k,args[i]);
        }
        return fn.Invoke(target,args);
    }
    NativeCheck()
    {
        ITypeLib library;
        LoadTypeLibEx(Path.Combine(Environment.SystemDirectory,"UIAutomationCore.dll"),2,out library);
        types=new TypeLibConverter().ConvertTypeLibToAssembly(library,"Reader.dll",TypeLibImporterFlags.ImportAsAgnostic,
            this,null,null,"Reader",null);
    }
    void Read(IntPtr h)
    {
        object client=Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("E22AD333-B25F-460C-83D0-0581107395C9"),true));
        object root=Call("IUIAutomation",client,"ElementFromHandle",h);
        object all=Call("IUIAutomation",client,"CreateTrueCondition");
        var summaries=new System.Collections.Generic.SortedDictionary<string,int>();
        for(int round=1;round<=2;round++)
        {
            if(round>1)Thread.Sleep(700);
            var items=Call("IUIAutomationElement",root,"FindAll",4,all);
            int size=(int)Call("IUIAutomationElementArray",items,"get_Length");
            int named=0,invokable=0,targets=0,errors=0;
            summaries.Clear();
            for(int i=0;i<Math.Min(1500,size);i++)
            {
                try{
                    var item=Call("IUIAutomationElementArray",items,"GetElement",i);
                    string name=(string)Call("IUIAutomationElement",item,"get_CurrentName");
                    if(!String.IsNullOrWhiteSpace(name))named++;
                    bool canInvoke=Convert.ToBoolean(Call("IUIAutomationElement",item,"GetCurrentPropertyValue",30031));
                    if(canInvoke)invokable++;
                    string category=ControlCheck.Classify(name);
                    if(category==null)continue;
                    targets++;
                    string label=category+(canInvoke?"/invokable":"/read");
                    int n;summaries.TryGetValue(label,out n);summaries[label]=n+1;
                }catch{errors++;}
            }
            Console.WriteLine("UIA8 sample="+round+" descendants="+size+" named="+named+" invoke="+invokable+
                " targets="+targets+" errors="+errors+" limited="+(size>1500)+" "+String.Join(" ",summaries.Select(x=>x.Key+"="+x.Value)));
        }
    }
    internal static void Inspect(IntPtr h)
    {
        try{new NativeCheck().Read(h);}
        catch(Exception e){var x=e.GetBaseException();Console.WriteLine("UIA8 unavailable "+x.GetType().Name+" "+x.HResult);}
    }
}
