using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace PauseHelper
{
    internal sealed partial class Client
    {
        [DllImport("user32.dll",EntryPoint="SetWindowLongW",SetLastError=true)]
        static extern int ChangeStyle(IntPtr hwnd,int index,int value);
        [DllImport("user32.dll")] static extern bool SetLayeredWindowAttributes(IntPtr h,uint key,byte opacity,uint flags);
        [DllImport("user32.dll")] static extern bool GetLayeredWindowAttributes(IntPtr h,out uint key,out byte opacity,out uint flags);
        const int Layered=0x80000,Transparent=0x20,NoActivate=0x8000000,QuietBits=Layered|Transparent|NoActivate;
        internal static bool IsQuiet(IntPtr h)
        {
            byte opacity;uint key,flags;
            return (WindowStyle(h,-20)&QuietBits)==QuietBits &&
                GetLayeredWindowAttributes(h,out key,out opacity,out flags) && (flags&2)!=0 && opacity==0;
        }
        internal static bool NeedsQuiet(IntPtr h){return IsIconic(h) || !IsWindowVisible(h);}
        internal bool Protected {get{return QuietWindow.Owns(window) || IsQuiet(window);}}

        // An iconic Chromium window has no live surface. Mask it before asking
        // it to paint. No restoration, z-order lift or input fallback is allowed
        // unless the window has the exact identity and visibility expected here.
        internal sealed class QuietWindow : IDisposable
        {
            static readonly object gate=new object();
            static volatile QuietWindow current;
            readonly IntPtr h;
            readonly string stamp;
            readonly int style;
            EventWaitHandle done=null;
            Process guard=null;
            bool changed,opened,disposed;
#if LOCAL_WINDOW_TEST
            uint priorColor,priorFlags;
            byte priorOpacity;
            [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h,int command);
#endif
            QuietWindow(IntPtr handle)
            {
                h=handle;stamp=Stamp(h);style=WindowStyle(h,-20);
            }
            internal static bool Owns(IntPtr handle)
            {
                var item=current;
                return item!=null && item.h==handle;
            }
            bool SameTarget(){return stamp!=null && Stamp(h)==stamp;}
            bool Eligible()
            {
                if(!SameTarget() || !Interactive() || StartHandle()!=h || !IsIconic(h) ||
                    !IsWindowVisible(h) || style!=WindowStyle(h,-20))return false;
#if LOCAL_WINDOW_TEST
                // The translucent test canvas already has its own opacity.
                if((style&Layered)!=0 && !GetLayeredWindowAttributes(h,out priorColor,out priorOpacity,out priorFlags))return false;
                return (style&(Transparent|NoActivate))==0;
#else
                return (style&QuietBits)==0;
#endif
            }
            internal static QuietWindow Open(IntPtr handle)
            {
                lock(gate)
                {
                    if(handle==IntPtr.Zero || current!=null)return null;
                    var q=new QuietWindow(handle);
                    if(!q.Eligible())return null;
                    current=q;
                    try
                    {
                        if(!q.Arm() || !q.Eligible())return null;
                        q.changed=true;
                        ChangeStyle(handle,-20,q.style|QuietBits);
                        if(WindowStyle(handle,-20)!=(q.style|QuietBits) ||
                            !SetLayeredWindowAttributes(handle,0,0,2) || !q.Reopen())return null;
                        q.opened=true;
                        return q;
                    }
                    catch{return null;}
                    finally{if(!q.opened)q.Dispose();}
                }
            }
            internal bool Reopen()
            {
                return !disposed && SameTarget() && StartHandle()==h && IsIconic(h) &&
                    IsWindowVisible(h) && Interactive() && IsQuiet(h) && ShowWindowAsync(h,4);
            }
            bool Restore()
            {
                if(!SameTarget())return true;
                // Restore requests are asynchronous. Let an in-flight request
                // settle before unmasking a cancelled or timed-out operation.
                if(opened && IsIconic(h))Thread.Sleep(120);
                if(!SameTarget())return true;
                if(!IsIconic(h) && IsQuiet(h))
                {
#if LOCAL_WINDOW_TEST
                    var form=System.Windows.Forms.Control.FromHandle(h);
                    if(form!=null && !form.InvokeRequired)ShowWindow(h,7);
                    else ShowWindowAsync(h,7);
#else
                    ShowWindowAsync(h,7);
#endif
                    for(int i=0;i<65 && !IsIconic(h);i++)Thread.Sleep(20);
                }
                // Keep the window transparent through the minimize animation.
                if(IsIconic(h) && IsQuiet(h))Thread.Sleep(240);
                if(opened && !IsIconic(h) && IsQuiet(h))return false;
                if(!SameTarget())return true;
                int now=WindowStyle(h,-20);
                int ours=QuietBits&~style;
#if LOCAL_WINDOW_TEST
                if((style&Layered)!=0)SetLayeredWindowAttributes(h,priorColor,priorOpacity,priorFlags);
#endif
                if((now&ours)!=0)ChangeStyle(h,-20,now&~ours);
                return (WindowStyle(h,-20)&ours)==0;
            }
            public void Dispose()
            {
                lock(gate)
                {
                    if(disposed)return;
                    disposed=true;
                    try
                    {
                        bool clean=!changed || Restore();
                        if(!clean)
                        {
                            // A hung window must not stay invisible forever.
                            opened=false;
                            clean=Restore();
                        }
                        if(clean && done!=null)done.Set();
                    }
                    finally
                    {
                        if(current==this)current=null;
                        if(done!=null)done.Dispose();
                        if(guard!=null)guard.Dispose();
                    }
                }
            }
            internal static void CloseCurrent(){var q=current;if(q!=null)q.Dispose();}

            // This short-lived instance never clicks. It independently snapshots
            // the minimized target before acknowledging, and repairs the mask if
            // the owner crashes or hangs. Neither styles nor paths come from IPC.
            const string Prefix=@"Local\PauseHelper.Window.";
            bool Arm()
            {
#if LOCAL_WINDOW_TEST
                return true;
#else
                var id=Guid.NewGuid().ToString("N");bool created;
                using(var me=Process.GetCurrentProcess())
                using(var ready=new EventWaitHandle(false,EventResetMode.ManualReset,Prefix+id+".ready",out created))
                {
                    if(!created)return false;
                    done=new EventWaitHandle(false,EventResetMode.ManualReset,Prefix+id+".done",out created);
                    if(!created)return false;
                    guard=Process.Start(new ProcessStartInfo(me.MainModule.FileName,
                        "--window-guard "+me.Id+" "+h.ToInt64()+" "+id){
                        UseShellExecute=false,WindowStyle=ProcessWindowStyle.Hidden,CreateNoWindow=true});
                    return guard!=null && ready.WaitOne(1300) && !guard.HasExited;
                }
#endif
            }
            internal static void Guard(string[] args)
            {
                try
                {
                    int pid;long target;Guid key;
                    if(args.Length!=4 || !Int32.TryParse(args[1],out pid) ||
                        !Int64.TryParse(args[2],out target) || !Guid.TryParseExact(args[3],"N",out key))return;
                    using(var me=Process.GetCurrentProcess())
                    using(var owner=Process.GetProcessById(pid))
                    using(var ready=EventWaitHandle.OpenExisting(Prefix+key.ToString("N")+".ready"))
                    using(var end=EventWaitHandle.OpenExisting(Prefix+key.ToString("N")+".done"))
                    {
                        if(me.Id==pid || me.SessionId!=owner.SessionId ||
                            !String.Equals(me.MainModule.FileName,owner.MainModule.FileName,StringComparison.OrdinalIgnoreCase))return;
                        var handle=StartHandle();
                        if(handle==IntPtr.Zero || handle.ToInt64()!=target)return;
                        var q=new QuietWindow(handle);
                        if(!q.Eligible() || end.WaitOne(0))return;
                        ready.Set();
                        var clock=Stopwatch.StartNew();
                        while(!end.WaitOne(150))
                        {
                            if(!owner.HasExited && clock.ElapsedMilliseconds<50000)continue;
                            if(q.SameTarget() && (WindowStyle(handle,-20)&QuietBits)==QuietBits)
                                if(!q.Restore())q.Restore();
                            return;
                        }
                    }
                }
                catch{}
            }
        }

        // Opt-in, no clicks, no launch or stored screen images.
        static string CheckGame(Client c,Games g,string key)
        {
            var deadline=new StartDeadline(DateTime.UtcNow);
            using(var surface=StartSurface.Capture(c))
            {
                if(surface==null)return " gameSurface=unavailable";
                var heading=GameText.Heading(surface.Image,g,key,deadline);
                var row=GameText.Row(surface.Image,g,key,deadline);
                return " headingMatch="+heading+" sidebarY="+row;
            }
        }
        internal static string QuietCheck(string key)
        {
            Games settings=null;
            if(key!=null)
            {
                settings=Games.Load(Games.FileName);
                settings.Library=Catalog.Scan();
                if(!settings.AutoName(key) && !settings.Names.Contains(key))return "Not monitored";
            }
            var h=StartHandle();
            if(h==IntPtr.Zero || !Interactive() || !IsIconic(h) || !IsWindowVisible(h))return "Not minimized";
            int old=WindowStyle(h,-20);
            var foreground=GetForegroundWindow();
            string s="";
            using(var q=QuietWindow.Open(h))
            {
                if(q==null)return "Quiet window unavailable";
                for(int i=0;i<10;i++)
                {
                    Thread.Sleep(120);
                    var c=ForPreview();
                    s+=" hidden="+IsQuiet(h)+" sameFocus="+(GetForegroundWindow()==foreground);
                    if(!IsQuiet(h))break;
                    if(c==null || c.Handle!=h)continue;
                    var capture=Task.Run(()=>c.Offscreen());
                    if(!capture.Wait(800)){s+=" timeout";break;}
                    Label a,t;new Profile().Identify(capture.Result,out a,out t);
                    s+=" "+a+"/"+t;
                    if(a!=Label.Unknown && t!=Label.Unknown && i>=2)
                    {
                        IntPtr dst,p;
                        s+=" startRoute="+c.Route(new System.Drawing.Point(358,406),out dst,out p)+
                            " timeRoute="+c.Route(new System.Drawing.Point(974,27),out dst,out p)+
                            " exposed="+c.Exposed;
                        if(settings!=null)
                        {
                            var inspect=Task.Run(()=>CheckGame(c,settings,key));
                            s+=inspect.Wait(5100)?inspect.Result:" checkTimeout";
                        }
                        break;
                    }
                }
            }
            return s+" finalMinimized="+IsIconic(h)+" sameStyle="+(WindowStyle(h,-20)==old)+" sameFocus="+(GetForegroundWindow()==foreground);
        }
    }
}
