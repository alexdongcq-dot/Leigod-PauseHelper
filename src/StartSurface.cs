using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows.Automation;

namespace PauseHelper
{
    internal sealed partial class Client
    {
        [DllImport("user32.dll")] static extern IntPtr ChildWindowFromPointEx(IntPtr owner,Point point,uint skip);
        [DllImport("user32.dll")] static extern bool ScreenToClient(IntPtr h,ref Point p);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr h,StringBuilder name,int max);
        [DllImport("user32.dll",SetLastError=true)] static extern bool PostMessage(IntPtr h,uint msg,IntPtr w,IntPtr l);

        internal static IntPtr StartHandle()
        {
#if LOCAL_WINDOW_TEST
            IntPtr h=WindowTests.Target;
#else
            IntPtr h=FindWindow(null,"雷神加速器");
#endif
            return h!=IntPtr.Zero && IsWindowEnabled(h) && Stamp(h)!=null?h:IntPtr.Zero;
        }
        internal static bool LaunchInstalled(Func<bool> valid)
        {
#if LOCAL_WINDOW_TEST
            return false;
#else
            // Bound at installation to the exact signed local launcher. A
            // changed launcher is never started from an unverified registry command.
            var processes=Process.GetProcessesByName("leigod");
            foreach(var p in processes)p.Dispose();
            if(processes.Length!=0)return false;
            var config=Path.Combine(Path.GetDirectoryName(Games.FileName),"launcher.conf");
            if(!File.Exists(config))return false;
            var lines=File.ReadAllLines(config,Encoding.UTF8);
            if(lines.Length!=2 || !Path.IsPathRooted(lines[0]) ||
                !String.Equals(Path.GetFileName(lines[0]),"leigod_launcher.exe",StringComparison.OrdinalIgnoreCase))return false;
            string file=lines[0];
            if(!File.Exists(file) || file.StartsWith(@"\\") || new DriveInfo(Path.GetPathRoot(file)).DriveType!=DriveType.Fixed)return false;
            using(var hash=SHA256.Create())
            using(var stream=File.OpenRead(file))
            {
                if(BitConverter.ToString(hash.ComputeHash(stream)).Replace("-","")!=lines[1] || !valid())return false;
                using(var process=Process.Start(new ProcessStartInfo(file){
                    UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(file),WindowStyle=ProcessWindowStyle.Minimized
                }))return process!=null;
            }
#endif
        }
        internal Bitmap GameSurface()
        {
            if(!CurrentLayout || !Interactive())return null;
            using(var raw=new Bitmap(width,height,PixelFormat.Format32bppRgb))
            {
                using(var g=Graphics.FromImage(raw))
                {
                    IntPtr dc=g.GetHdc();
                    try{if(!PrintWindow(window,dc,3))return null;}
                    finally{g.ReleaseHdc(dc);}
                }
                if(!CurrentLayout)return null;
                if(width==1200 && height==750)return raw.Clone(new Rectangle(0,0,1200,750),PixelFormat.Format32bppArgb);
                return new Bitmap(raw,1200,750);
            }
        }
        internal Bitmap VisibleStartSurface()
        {
            if(!Exposed || !Interactive())return null;
            var result=new Bitmap(1200,750,PixelFormat.Format32bppArgb);
            bool ok=false;
            try
            {
                using(var output=Graphics.FromImage(result))
                {
                    output.Clear(Color.Black);
                    foreach(var r in new[]{Reading.GameBox,new Rectangle(939,13,70,29),
                        new Rectangle(389,85,510,40),new Rectangle(59,291,170,454)})
                    {
                        var b=Map(r);
                        if(!Visible(b))continue;
                        using(var temp=new Bitmap(b.Width,b.Height,PixelFormat.Format32bppRgb))
                        {
                            using(var g=Graphics.FromImage(temp))g.CopyFromScreen(b.Location,Point.Empty,b.Size);
                            if(Visible(b))output.DrawImage(temp,r);
                        }
                    }
                }
                if(!Exposed)return null;
                ok=true;return result;
            }
            finally{if(!ok)result.Dispose();}
        }
        // Send to the verified client's own window. Do not move the physical
        // pointer, change foreground focus, use keyboard shortcuts or target
        // whatever happens to be visible at the same point on the desktop.
        internal bool Route(Point logical,out IntPtr target,out IntPtr param)
        {
            target=window;param=IntPtr.Zero;
            if(!CurrentLayout || !Interactive())return false;
            var screen=Map(new Rectangle(logical.X,logical.Y,1,1)).Location;
            Point pt=screen;
            if(!ScreenToClient(target,ref pt))return false;
            for(int level=0;level<4;level++)
            {
                var child=ChildWindowFromPointEx(target,pt,7);
                if(child==IntPtr.Zero||child==target)break;
                if(GetAncestor(child,2)!=window)return false;
                var kind=new StringBuilder(120);
                GetClassName(child,kind,kind.Capacity);
                if(!kind.ToString().StartsWith("Chrome_",StringComparison.Ordinal))return false;
                target=child;pt=screen;
                if(!ScreenToClient(target,ref pt))return false;
            }
            if(pt.X<0 || pt.Y<0 || pt.X>32767 || pt.Y>32767 || !IsWindowEnabled(target))return false;
            param=new IntPtr((pt.Y<<16)|pt.X);
            return CurrentLayout && GetAncestor(target,2)==window;
        }
        internal Delivery SendToClient(Point logical,Func<bool> authorize)
        {
            IntPtr target,param;
            if(Busy || !Route(logical,out target,out param))return Delivery.Deferred;
            if(!CurrentLayout || Busy || GetAncestor(target,2)!=window || !authorize())return Delivery.Deferred;
            if(!PostMessage(target,0x0200,IntPtr.Zero,param))return Delivery.Blocked;
            if(!PostMessage(target,0x0201,new IntPtr(1),param))return Delivery.Blocked;
            return PostMessage(target,0x0202,IntPtr.Zero,param)?Delivery.Sent:Delivery.Blocked;
        }
    }

    internal sealed class StartSurface : IDisposable
    {
        internal readonly Bitmap Image;
        internal readonly Reading Reading;
        internal readonly Label Game,Time;
        internal StartSurface(Bitmap bitmap)
        {
            Image=bitmap;
            Reading=new Reading{
                Game=Crop(Reading.GameBox),Title=Crop(Reading.TitleBox),
                Time=Crop(Reading.TimeBox),LowerTime=Crop(Reading.LowerTimeBox)};
            new Profile().Identify(Reading,out Game,out Time);
        }
        internal Patch Crop(Rectangle box)
        {
            using(var b=Image.Clone(box,PixelFormat.Format32bppArgb))return Patch.Make(b);
        }
        internal Patch Mark(int row)
        {
            if(row==0)return Reading.Title;
            return Crop(new Rectangle(60,row-11,170,22));
        }
        public void Dispose(){Image.Dispose();}
        internal static StartSurface Capture(Client c)
        {
            var image=c.GameSurface();
            if(image!=null)
            {
                var captured=new StartSurface(image);
                if(captured.Time!=Label.Unknown)return captured;
                captured.Dispose();
            }
            image=c.VisibleStartSurface();
            return image==null?null:new StartSurface(image);
        }
        internal bool Matches(StartSurface previous,int row)
        {
            return previous!=null && Time==Label.Idle && previous.Time==Label.Idle &&
                Game!=Label.Active && previous.Game!=Label.Active &&
                (row!=0 || (Game==Label.Idle && previous.Game==Label.Idle)) &&
                Mark(row).Match(previous.Mark(row))>=.86;
        }
    }

    // Accessibility is optional on Electron. Verify geometric placement
    // as well as the entire title, never a substring of a different game.
    internal sealed class StartHints
    {
        public Client Source;
        public bool CorrectPage;
        public int Row;
        public AutomationElement Start;
        public static StartHints Inspect(Client c,Games games,string key)
        {
            try
            {
                if(!c.CurrentLayout)return null;
                var root=AutomationElement.FromHandle(c.Handle);
                if(root==null)return null;
                var hints=new StartHints{Source=c};
                var bounds=c.Bounds;
                var controls=root.FindAll(TreeScope.Descendants,new OrCondition(
                    new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Text),
                    new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Button),
                    new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Hyperlink)));
                foreach(AutomationElement e in controls)
                {
                    string title=e.Current.Name;
                    if(title!="开始加速" && !games.TargetMatches(key,title))continue;
                    var r=e.Current.BoundingRectangle;
                    if(r.IsEmpty || e.Current.IsOffscreen)continue;
                    double x=(r.X-bounds.X)*1200/bounds.Width;
                    double y=(r.Y+r.Height/2-bounds.Y)*750/bounds.Height;
                    double w=r.Width*1200/bounds.Width;
                    if(title=="开始加速")
                    {
                        if(Math.Abs(x+w/2-358)<12 && Math.Abs(y-406)<10 && w>=55 && w<=221 &&
                            e.Current.IsEnabled && (e.Current.ControlType==ControlType.Button || e.Current.ControlType==ControlType.Hyperlink))
                            hints.Start=e;
                    }
                    else if(Math.Abs(x-396)<17 && Math.Abs(y-105)<11)hints.CorrectPage=true;
                    else if(x>=56 && x<=88 && y>=299 && y<=738 && w<180)
                        hints.Row=hints.Row==0 || Math.Abs(hints.Row-y)<8?(int)Math.Round(y):-1;
                }
                return c.CurrentLayout?hints:null;
            }
            catch{return null;}
        }
        public Delivery TryInvoke(Client c,Func<bool> authorize)
        {
            bool attempted=false;
            try
            {
                if(Start==null || !c.Same(Source) || !CorrectPage || Start.Current.Name!="开始加速" ||
                    !Start.Current.IsEnabled || Start.Current.IsOffscreen)return Delivery.Deferred;
                var box=Start.Current.BoundingRectangle;
                var center=new System.Windows.Point(c.Bounds.Left+c.Bounds.Width*358.0/1200,c.Bounds.Top+c.Bounds.Height*406.0/750);
                object pattern;
                if(!box.Contains(center) || !Start.TryGetCurrentPattern(InvokePattern.Pattern,out pattern) ||
                    !c.CurrentLayout || !authorize())return Delivery.Deferred;
                attempted=true;
                ((InvokePattern)pattern).Invoke();
                return Delivery.Sent;
            }
            catch{return attempted?Delivery.Blocked:Delivery.Deferred;}
        }
    }
}
