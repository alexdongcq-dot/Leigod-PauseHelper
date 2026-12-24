using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;

// Separate validation executable with a transparent, local form. No real client is queried.
internal sealed class Fixture:Form
{
    int clicks;
    protected override bool ShowWithoutActivation { get {return true;} }
    protected override CreateParams CreateParams
    {
        get{var p=base.CreateParams;p.ExStyle|=0x08000020;return p;}
    }
    Fixture()
    {
        Opacity=0;ShowInTaskbar=false;FormBorderStyle=FormBorderStyle.None;
        SetBounds(5,5,300,140);
        foreach(string label in new[]{"开始加速","暂停时长","开启时长","彩虹六号：围攻 X","Apex 英雄"})
        {
            var b=new Button{Text=label,AccessibleName=label,TabStop=false};
            b.SetBounds(5,4+Controls.Count*26,200,24);
            b.Click+=delegate{clicks++;};
            Controls.Add(b);
        }
    }
    [STAThread]
    static int Main(string[] args)
    {
        int status=1;
        using(var f=new Fixture())
        using(var timeout=new Timer{Interval=20000})
        {
            timeout.Tick+=delegate{f.Close();};
            timeout.Start();
            f.Shown+=async delegate{
                bool minimize=Array.IndexOf(args,"--minimized")>=0;
                if(minimize){f.WindowState=FormWindowState.Minimized;await Task.Delay(400);}
                IntPtr h=f.Handle;
                int id=Process.GetCurrentProcess().Id;
                var log=new StringWriter();
                var old=Console.Out;
                try{
                    Console.SetOut(log);
                    await Task.Run(delegate{
                        ControlCheck.Read(h,1);
                        ControlCheck.Compare(h,id);
                        NativeCheck.Inspect(h);
                    });
                    string lines=log.ToString();
                    old.WriteLine(lines);
                    if(lines.Contains("minimized="+minimize) && lines.Contains("labelMatches=5") && lines.Contains("pauseClock hits=1") &&
                       lines.Contains("targetActions=5") && lines.Contains("targets=5 errors=0") &&
                       lines.Contains("pauseClock/invokable=1") && f.clicks==0)
                    {status=0;old.WriteLine("PASS all three readers, five known labels, zero actions.");}
                }
                finally{Console.SetOut(old);f.Close();}
            };
            Application.Run(f);
        }
        return status;
    }
}
