using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Automation;

namespace PauseHelper
{
    internal sealed partial class Client
    {
        [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr h,IntPtr dc,uint flags);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h,IntPtr after,int x,int y,int w,int height,uint flags);
        [DllImport("user32.dll",EntryPoint="GetWindowLongW")] static extern int WindowStyle(IntPtr h,int index);
        [DllImport("user32.dll")] static extern IntPtr OpenInputDesktop(uint flags,bool inherit,uint access);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)]
        static extern bool GetUserObjectInformation(IntPtr obj,int index,StringBuilder value,int length,out int needed);
        [DllImport("user32.dll")] static extern bool CloseDesktop(IntPtr desktop);
        internal static bool Interactive()
        {
            var desktop=OpenInputDesktop(0,false,1);
            if(desktop==IntPtr.Zero)return false;
            try
            {
                int n;var name=new StringBuilder(256);
                return GetUserObjectInformation(desktop,2,name,512,out n) &&
                    String.Equals(name.ToString(),"Default",StringComparison.OrdinalIgnoreCase);
            }
            finally {CloseDesktop(desktop);}
        }
        internal bool CurrentLayout {get{return Same(Inspect(window)) && (!QuietWindow.Owns(window) || IsQuiet(window));}}
        internal bool Minimized {get{return IsIconic(window)||!IsWindowVisible(window);}}
        internal bool Exposed {get{return CurrentLayout && AllVisible();}}
        internal void Raise()
        {
            if(Minimized || Protected || !CurrentLayout)return;
            // SWP_NOACTIVATE: keep keyboard focus in the user's window.
            SetWindowPos(window,IntPtr.Zero,0,0,0,0,0x4213);
        }
        internal bool Lift()
        {
            if(!CurrentLayout || Protected || (WindowStyle(window,-20)&8)!=0)return false;
            return SetWindowPos(window,new IntPtr(-1),0,0,0,0,0x4213);
        }
        internal void Lower()
        {
            if(Stamp(window)+"|"+width+"x"+height==Key)
                SetWindowPos(window,new IntPtr(-2),0,0,0,0,0x4213);
        }
        internal void MinimizeAgain(){ShowWindowAsync(window,7);}
        internal Rectangle PauseRect {get{return time;}}
        internal Rectangle TitleRect {get{return titleBox;}}
        internal IntPtr Handle {get{return window;}}
        static Patch Region(Bitmap surface,Rectangle area,Rectangle normal)
        {
            using(var small=new Bitmap(normal.Width,normal.Height,PixelFormat.Format32bppArgb))
            {
                using(var g=Graphics.FromImage(small))
                {
                    g.InterpolationMode=System.Drawing.Drawing2D.InterpolationMode.HighQualityBilinear;
                    g.DrawImage(surface,new Rectangle(Point.Empty,normal.Size),area,GraphicsUnit.Pixel);
                }
                return Patch.Make(small);
            }
        }
        internal static Reading ReadSurface(IntPtr hwnd,int w,int h)
        {
            using(var image=new Bitmap(w,h,PixelFormat.Format32bppRgb))
            {
                using(var g=Graphics.FromImage(image))
                {
                    IntPtr dc=g.GetHdc();
                    try {if(!PrintWindow(hwnd,dc,3))return null;} // client only, full content
                    finally {g.ReleaseHdc(dc);}
                }
                Func<Rectangle,Patch> extract=box=>Region(image,new Rectangle(
                    (int)Math.Round(w*box.X/1200.0),(int)Math.Round(h*box.Y/750.0),
                    (int)Math.Round(w*box.Width/1200.0),(int)Math.Round(h*box.Height/750.0)),box);
                return new Reading{Game=extract(Reading.GameBox),Time=extract(Reading.TimeBox),
                    LowerTime=extract(Reading.LowerTimeBox),Title=extract(Reading.TitleBox),
                    Seconds=extract(Reading.SecondsBox)};
            }
        }
        internal Reading Offscreen()
        {
            if(!CurrentLayout || !Interactive())return null;
            var r=ReadSurface(window,width,height);
            return r!=null && CurrentLayout?r:null;
        }
    }

    // Only use an explicitly invokable, unique Pause control in the expected
    // header. An inaccessible child, a popup, or a stale name cannot be used.
    internal static class Accessible
    {
        public static string Heading(Client c)
        {
            if(!c.CurrentLayout)return null;
            var box=c.TitleRect;
            var root=AutomationElement.FromHandle(c.Handle);
            if(root==null)return null;
            var all=root.FindAll(TreeScope.Descendants,new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Text));
            string text=null;
            foreach(AutomationElement e in all)
            {
                var r=e.Current.BoundingRectangle;
                if(r.IsEmpty || r.Width<20 || r.Height<box.Height*.45 || r.Height>box.Height*1.45 ||
                    Math.Abs(r.Left-box.Left)>box.Width*.10 || Math.Abs((r.Top+r.Height*.5)-(box.Top+box.Height*.5))>box.Height*.32)
                    continue;
                var s=e.Current.Name;
                if(String.IsNullOrWhiteSpace(s)||s.Length>150)continue;
                if(text!=null && text!=s)return null;
                text=s;
            }
            return c.CurrentLayout?text:null;
        }
        internal static bool Geometry(string label,bool enabled,bool offscreen,Rectangle header,Rectangle box)
        {
            return enabled && !offscreen && label=="暂停时长" && box.Width>=header.Width*.50 &&
                box.Width<=header.Width*1.6 && box.Height>=header.Height*.45 && box.Height<=header.Height*1.9 &&
                box.Contains(header.Left+header.Width/2,header.Top+header.Height/2);
        }
        static bool Check(AutomationElement e,Rectangle header)
        {
            var data=e.Current;
            var r=data.BoundingRectangle;
            if(r.IsEmpty || (data.ControlType!=ControlType.Button && data.ControlType!=ControlType.Hyperlink))return false;
            return Geometry(data.Name,data.IsEnabled,data.IsOffscreen,header,
                new Rectangle((int)r.X,(int)r.Y,(int)r.Width,(int)r.Height));
        }
        internal static AutomationElement Find(IntPtr hwnd,Rectangle header)
        {
            var root=AutomationElement.FromHandle(hwnd);
            if(root==null)return null;
            var all=root.FindAll(TreeScope.Descendants,new PropertyCondition(AutomationElement.NameProperty,"暂停时长"));
            AutomationElement button=null;
            foreach(AutomationElement e in all)
            {
                object pattern;
                if(!Check(e,header)||!e.TryGetCurrentPattern(InvokePattern.Pattern,out pattern))continue;
                if(button!=null)return null;
                button=e;
            }
            return button;
        }
        internal static Delivery Invoke(AutomationElement item,Rectangle header,Func<bool> stillSafe)
        {
            if(item==null)return Delivery.Deferred;
            bool attempted=false;
            try
            {
                var watch=Stopwatch.StartNew();
                object pattern;
                if(!item.TryGetCurrentPattern(InvokePattern.Pattern,out pattern)||!Check(item,header)||
                    watch.ElapsedMilliseconds>350||!stillSafe())return Delivery.Deferred;
                attempted=true;
                ((InvokePattern)pattern).Invoke();
                return Delivery.Sent;
            }
            catch {return attempted?Delivery.Blocked:Delivery.Deferred;}
        }
    }

    // A single bounded outstanding capture. Never treat the task starting,
    // an old frame, or a black Chromium surface as proof of either button.
    internal sealed class Background
    {
        Task<Reading> capture;
        Task<AutomationElement> probe;
        Client source,probeSource,recover,clicked;
        long requested,probed,recoverAt,next;
        bool minimized,raised,liftTried,reopened;
        Client lifted;
        long liftedAt;
        PauseProof proof;
        Games exitGames;
        Client.QuietWindow quiet;
        Reading recent;
        Client recentSource;
        long recentAt;
        public bool FromBackground {get;private set;}
        public string LastCapture {get;private set;}
        public bool Invoked {get;private set;}
        public bool Directed {get;private set;}
        public bool BackgroundSent {get{return Invoked || Directed;}}
        public bool ExitSent {get{return proof!=null;}}
        public bool Stopped {get{return proof!=null && proof.Stopped;}}
        public bool Recovering {get{return recover!=null;}}
        public bool Restored {get{return quiet!=null;}}
        public bool QuietUnavailable {get{return minimized && quiet==null;}}
        internal static bool FreshEnough(long now,long start){return now>=start && now-start<=550;}
        public Reading Fresh(Client c,long now)
        {
            return recent!=null && c.Same(recentSource) && FreshEnough(now,recentAt)?recent:null;
        }
        public Reading Read(Client c,long now,bool urgent,bool playing)
        {
            FromBackground=false;
            recent=null;
            if(c==null || !Client.Interactive()){source=null;probeSource=null;next=0;return null;}
            var direct=c.Read();
            if(direct!=null){source=null;probeSource=null;next=now;return direct;}
            FromBackground=true;
            if(capture!=null && capture.IsCompleted)
            {
                if(c.Same(source) && FreshEnough(now,requested))
                {
                    recent=capture.Result;recentAt=requested;recentSource=source;
                    LastCapture="unavailable";
                    if(recent!=null)
                    {
                        Label a,t;new Profile().Identify(recent,out a,out t);
                        LastCapture=a+"/"+t;
                        // A partial update can veto a retry (resume visible, or
                        // restart observed), but can never authorize a click.
                        bool partial=ExitSent && (a!=Label.Unknown || t==Label.Idle);
                        if((!partial && (a==Label.Unknown || t==Label.Unknown)) ||
                            recent.Title.Match(recent.Title)<.83)recent=null;
                        if(!urgent && t==Label.Idle)next=now+1600;
                    }
                    if(!urgent && recent==null)next=now+1400;
                }
                else LastCapture="expired";
                capture=null;
            }
            if(capture==null && (urgent || now>=next))
            {
                source=c;requested=now;
                next=now+(playing && !urgent?2200:0);
                capture=Task.Run<Reading>(delegate{try{return c.Offscreen();}catch{return null;}});
            }
            if(urgent && !c.Protected && (probe==null || (probe.IsCompleted && (now-probed>1500 || !c.Same(probeSource)))))
            {
                probeSource=c;probed=now;
                probe=Task.Run<AutomationElement>(delegate{try{return Accessible.Find(c.Handle,c.PauseRect);}catch{return null;}});
            }
            return recent;
        }
        public void Reveal(Client original,string id,long now)
        {
            if(original==null || !original.Original(id) || Client.Busy || !Client.Interactive())return;
            if(recover!=null && recover.Session==id)return;
            recover=original;recoverAt=now;minimized=original.Minimized;
            raised=liftTried=false;
            if(minimized)quiet=Client.QuietWindow.Open(original.Handle);
        }
        public void Maintain(long now,bool verifying)
        {
            if(lifted!=null && (now-liftedAt>=1700 || now<liftedAt))ReleaseLift();
            if(recover==null)return;
            if(now<recoverAt || now-recoverAt>32000 || !recover.Original(recover.Session)){Clear();return;}
            if(Client.Busy || now-recoverAt<520 || !Client.Interactive())return;
            if(!minimized && recover.Minimized)
            {
                ReleaseLift();minimized=true;quiet=Client.QuietWindow.Open(recover.Handle);
            }
            if(minimized || recover.Protected)return;
            // Give a readable restored client time to accept its directed
            // request before raising it over the user's current window.
            if(!verifying && FromBackground && recent!=null && now-recoverAt<2400)return;
            if(verifying && proof!=null && !proof.CanExpose(now))return;
            Client live=Client.ForPreview();
            if(live!=null && live.Session==recover.Session && live.Exposed)return;
            if(!raised)
            {
                raised=true;
                recover.Raise();
            }
            else if(!liftTried && now-recoverAt>=1200 && live!=null && live.Session==recover.Session)
            {
                liftTried=true;
                if(live.Lift()){lifted=live;liftedAt=now;}
            }
        }
        void ReleaseLift()
        {
            if(lifted==null)return;
            lifted.Lower();lifted=null;
        }
        void InvalidateCapture()
        {
            // A capture already in progress can still show the pre-click state.
            source=probeSource=recentSource=null;recent=null;next=0;
        }
        static Delivery HeaderRequest(Client c,Func<bool> valid)
        {
            var b=Reading.TimeBox;
            return c.SendToClient(new Point(b.Left+b.Width/2,b.Top+b.Height/2+2),valid);
        }
        public Delivery Dispatch(Client c,bool covered,long now,Games games,Reading original)
        {
            Invoked=Directed=false;
            var timer=Stopwatch.StartNew();
            Delivery result;
            if(covered)
            {
                if(original==null || original!=Fresh(c,now))return Delivery.Deferred;
                Label game,time;new Profile().Identify(original,out game,out time);
                if(time!=Label.Active || game==Label.Unknown || (games==null && game!=Label.Idle))
                    return Delivery.Deferred;
                AutomationElement item=!c.Protected && probe!=null && probe.IsCompleted && c.Same(probeSource) &&
                    now>=probed && now-probed<=2400 ? probe.Result:null;
                Func<bool> valid=delegate {
                    return (games==null || (games.Enabled && games.Running()=="")) &&
                        c.CurrentLayout && Client.Interactive() && !Client.Busy &&
                        Fresh(c,now+timer.ElapsedMilliseconds)==original;
                };
                // A rendered Electron header often has no native Button. In
                // that case route to the verified window, never the desktop.
                if(item==null)
                {
                    result=HeaderRequest(c,valid);
                    Directed=result==Delivery.Sent;
                }
                else
                {
                    result=Accessible.Invoke(item,c.PauseRect,valid);
                    Invoked=result==Delivery.Sent;
                }
                if(result==Delivery.Deferred){Reveal(c,c.Session,now);return result;}
            }
            else result=c.SendPause();
            if(result==Delivery.Sent)
            {
                // Preserve the same exit proof for visible and masked windows.
                if(games!=null)
                {
                    proof=new PauseProof(c.Session,original,now+timer.ElapsedMilliseconds);
                    exitGames=games;
                }
                clicked=c;InvalidateCapture();
                if(!covered)ReleaseLift();
            }
            return result;
        }
        public Delivery VerifyExitPause(long now,Client c,Reading frame,Watch watch)
        {
            if(!watch.Verifying || proof==null || clicked==null)return Delivery.Deferred;
            var timer=Stopwatch.StartNew();
            bool clear=exitGames.Enabled && exitGames.Running()=="" && Client.Interactive();
            if(!reopened && clear && c==null && clicked.Minimized && !Client.Busy &&
                clicked.Original(clicked.Session) && (recover==null || now-recoverAt>=900))
            {
                // Some clients minimize again after disconnecting. Reopen
                // the same window once to read the membership button.
                reopened=true;
                if(recover==null)Reveal(clicked,clicked.Session,now);
                else
                {
                    ReleaseLift();raised=liftTried=false;recoverAt=now;
                    minimized=true;
                    if(quiet==null)quiet=Client.QuietWindow.Open(clicked.Handle);
                    else quiet.Reopen();
                }
            }
            if(proof.Disarmed)return Delivery.Deferred;
            bool exposed=c!=null && c.Exposed;
            bool covered=FromBackground && !exposed;
            var live=c==null?null:covered?Fresh(c,now):exposed && !FromBackground?frame:null;
            bool silent=quiet!=null && c!=null && c.Protected;
            if(!proof.Observe(now,c==null?null:c.Session,live,clear,Client.Busy,covered,silent))
            {
                if(proof.Disarmed)ReleaseLift();
                if(proof.CanExpose(now) && !exposed && (c==null || c.Session==clicked.Session))
                    Reveal(clicked,clicked.Session,now);
                return Delivery.Deferred;
            }
            // Check the exact state that earned the retry again. In particular
            // an Idle -> Active change now means a new acceleration session.
            var latest=covered?Fresh(c,now+timer.ElapsedMilliseconds):c.Read();
            Label game,time;
            new Profile().Identify(latest,out game,out time);
            if(time!=Label.Active || game!=(Stopped?Label.Idle:Label.Active) ||
                !watch.SameGame(latest.Title) || c.Session!=clicked.Session)
                return Delivery.Deferred;
            Func<bool> valid=delegate {
                return exitGames.Enabled && exitGames.Running()=="" && !Client.Busy &&
                    Client.Interactive() && c.CurrentLayout && timer.ElapsedMilliseconds<350 &&
                    (covered?Fresh(c,now+timer.ElapsedMilliseconds)==latest:c.Exposed);
            };
            Delivery result=Delivery.Deferred;
            if(Stopped || silent)result=HeaderRequest(c,valid);
            if(!covered && result==Delivery.Deferred && valid())result=c.SendPause();
            if(result==Delivery.Sent)
            {
                watch.VerifyFallback(now);
                InvalidateCapture();
            }
            ReleaseLift();
            return result;
        }
        public void Clear()
        {
            ReleaseLift();InvalidateCapture();
            if(quiet!=null){quiet.Dispose();quiet=null;}
            recover=clicked=null;proof=null;exitGames=null;
            minimized=raised=liftTried=reopened=Invoked=Directed=false;
        }
    }
}
