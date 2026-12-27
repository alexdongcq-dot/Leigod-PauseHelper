#if LOCAL_WINDOW_TEST
using System;
using System.Drawing;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PauseHelper
{
    // Real WinForms message loop, unnamed event, no production mutex or Leigod handle.
    internal static class DashboardTests
    {
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsZoomed(IntPtr h);
        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h,int command);
        const int Maximize=3, Minimize=6, Restore=9;
        static int passed;
        static void Check(string name,bool ok)
        {
            if(!ok)throw new InvalidOperationException("FAIL "+name);
            Console.WriteLine("PASS "+name);passed++;
        }
        static bool Open(Form form)
        {
            return form.Visible && IsWindowVisible(form.Handle) && !IsIconic(form.Handle)
                && Screen.FromControl(form).WorkingArea.IntersectsWith(form.Bounds);
        }
        static async Task WaitFor(Func<bool> ready)
        {
            for(int i=0;i<80 && !ready();i++)await Task.Delay(25);
        }
        static void TrayClick(NotifyIcon tray,MouseButtons button)
        {
            typeof(NotifyIcon).GetMethod("OnMouseClick",BindingFlags.Instance|BindingFlags.NonPublic)
                .Invoke(tray,new object[]{new MouseEventArgs(button,1,0,0,0)});
        }
        static async Task Run(App app,EventWaitHandle request)
        {
            var tray=(NotifyIcon)typeof(App).GetField("tray",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(app);
            var menu=tray.ContextMenuStrip.Items.Cast<ToolStripItem>().ToDictionary(i=>i.Text);
            Check("login starts in tray",tray.Visible && !IsWindowVisible(app.Handle));
            request.Set();
            await WaitFor(()=>Open(app));
            Check("one display request opens hidden startup",Open(app));
            var page=app.Controls[0];
            var original=page.Size;
            var normalClient=app.ClientSize;
            ShowWindow(app.Handle,Minimize);
            Check("normal minimize keeps the taskbar entry",app.ShowInTaskbar && IsWindowVisible(app.Handle) && IsIconic(app.Handle));
            TrayClick(tray,MouseButtons.Right);
            Check("right click does not restore the dashboard",IsIconic(app.Handle));
            TrayClick(tray,MouseButtons.Left);
            Check("single tray click restores",Open(app));
            ShowWindow(app.Handle,Minimize);
            menu["隐藏到托盘"].PerformClick();
            Check("explicit hide removes taskbar entry",!IsWindowVisible(app.Handle));
            request.Set();
            await WaitFor(()=>Open(app));
            Check("hidden iconic HWND restored on first request",Open(app));
            menu["隐藏到托盘"].PerformClick();
            menu["打开停表助手"].PerformClick();
            Check("tray menu opens hidden window",Open(app));
            app.Location=new Point(-30000,-30000);
            TrayClick(tray,MouseButtons.Left);
            Check("recover off-screen window",Open(app) && Screen.FromControl(app).WorkingArea.Contains(app.Location));
            ShowWindow(app.Handle,Maximize);
            Check("maximize enabled and page fits",app.MaximizeBox && IsZoomed(app.Handle)
                && app.ClientRectangle.Contains(page.Bounds));
            ShowWindow(app.Handle,Minimize);
            TrayClick(tray,MouseButtons.Left);
            Check("native restore preserves maximized state",Open(app) && IsZoomed(app.Handle));
            ShowWindow(app.Handle,Restore);
            for(int i=0;i<5;i++)
            {
                ShowWindow(app.Handle,Maximize);
                ShowWindow(app.Handle,Restore);
            }
            Check("restoring never shrinks the client or clips controls",
                app.ClientSize==normalClient && page.Size==original && app.ClientRectangle.Contains(page.Bounds));
            for(int i=0;i<12;i++)
            {
                ShowWindow(app.Handle,Minimize);
                if(i%2==0)ShowWindow(app.Handle,Restore);
                else TrayClick(tray,MouseButtons.Left);
                if(!Open(app))throw new InvalidOperationException("Restore failed at cycle "+i);
            }
            Check("repeated taskbar and tray restores keep original size",page.Size==original && !IsZoomed(app.Handle));
            bool dialogRestored=false;
            app.BeginInvoke(new Action(async delegate {
                var dialog=Application.OpenForms.OfType<GameSettings>().Single();
                dialog.Location=new Point(-30000,-30000);
                request.Set();
                await WaitFor(()=>Open(dialog));
                dialogRestored=Open(dialog);
                dialog.Close();
            }));
            menu["管理游戏"].PerformClick();
            Check("display request recovers the existing modal editor",dialogRestored && Open(app));
        }

        [STAThread]
        static int Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            using(var request=new EventWaitHandle(false,EventResetMode.AutoReset))
            using(var app=new App(true,request))
            {
                bool ok=false;
                app.Opacity=.03;
                EventHandler start=null;
                start=async delegate {
                    Application.Idle-=start;
                    try {await Run(app,request);ok=true;}
                    catch(Exception ex){Console.WriteLine(ex);}
                    finally {app.Close();}
                };
                Application.Idle+=start;
                Application.Run(app);
                Console.WriteLine("Passed "+passed+" dashboard tests.");
                return ok?0:1;
            }
        }
    }
}
#endif
