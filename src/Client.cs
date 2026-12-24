using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace PauseHelper
{
    internal sealed partial class Client
    {
        [StructLayout(LayoutKind.Sequential)] private struct Rect { public int Left,Top,Right,Bottom; }
        [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll", CharSet=CharSet.Unicode)] private static extern IntPtr FindWindow(string cls,string title);
        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] private static extern int GetWindowText(IntPtr h, StringBuilder text, int max);
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll")] private static extern bool GetClientRect(IntPtr h, out Rect rect);
        [DllImport("user32.dll")] private static extern bool ClientToScreen(IntPtr h,ref Point point);
        [DllImport("user32.dll")] private static extern IntPtr WindowFromPoint(Point pt);
        [DllImport("user32.dll")] private static extern IntPtr GetAncestor(IntPtr h,uint flag);
        [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] private static extern bool ShowWindowAsync(IntPtr h,int command);
        [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] private static extern bool IsWindowEnabled(IntPtr h);
        [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int code);
        [DllImport("user32.dll")] private static extern bool GetCursorPos(out Point pt);
        [DllImport("user32.dll")] private static extern int GetSystemMetrics(int index);
        [DllImport("user32.dll",SetLastError=true)] private static extern uint SendInput(uint count,Input[] inputs,int size);
        [DllImport("user32.dll")] private static extern bool SetCursorPos(int x,int y);
        [StructLayout(LayoutKind.Sequential)] private struct Mouse
        {
            public int x,y;
            public uint data,flags,time;
            public UIntPtr extra;
        }
        [StructLayout(LayoutKind.Sequential)] private struct Input { public uint type; public Mouse mouse; }
        [DllImport("kernel32.dll")] private static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
        [DllImport("kernel32.dll", CharSet=CharSet.Unicode)] private static extern bool QueryFullProcessImageName(IntPtr h,uint flags,StringBuilder name,ref int len);
        [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr h);

        private readonly IntPtr window;
        private readonly Point origin;
        private readonly int width, height;
        private readonly Rectangle game, time, lower, titleBox;
        public readonly string Key;
        private Client(IntPtr hwnd, Point pos, int w,int h,string key)
        {
            window=hwnd; origin=pos; width=w; height=h; Key=key;
            game=Map(Reading.GameBox); time=Map(Reading.TimeBox); lower=Map(Reading.LowerTimeBox); titleBox=Map(Reading.TitleBox);
        }
        private Rectangle Map(Rectangle r)
        {
            return new Rectangle(origin.X+(int)Math.Round(width*r.X/1200.0),origin.Y+(int)Math.Round(height*r.Y/750.0),
                (int)Math.Round(width*r.Width/1200.0),(int)Math.Round(height*r.Height/750.0));
        }

        private static string Stamp(IntPtr hwnd)
        {
#if LOCAL_WINDOW_TEST
            // Test binaries can only address the test form in this process.
            return hwnd==WindowTests.Target ? "test-surface":null;
#else
            uint pid;
            if (GetWindowThreadProcessId(hwnd,out pid)==0) return null;
            IntPtr h = OpenProcess(0x1000,false,pid); // query limited information only
            if(h==IntPtr.Zero) return null;
            try
            {
                int length=1024;
                var path=new StringBuilder(length);
                if(!QueryFullProcessImageName(h,0,path,ref length)) return null;
                string exe=path.ToString();
                if(!String.Equals(Path.GetFileName(exe),"leigod.exe",StringComparison.OrdinalIgnoreCase)) return null;
                var id=pid+"|"+exe.ToUpperInvariant()+"|"+File.GetLastWriteTimeUtc(exe).Ticks;
                using(var sha=SHA256.Create()) return Convert.ToBase64String(sha.ComputeHash(Encoding.UTF8.GetBytes(id)));
            }
            finally { CloseHandle(h); }
#endif
        }
        public static Client Current()
        {
            return Inspect(GetForegroundWindow());
        }
        public static Client ForPreview()
        {
#if LOCAL_WINDOW_TEST
            return Inspect(WindowTests.Target);
#else
            return Inspect(FindWindow(null,"雷神加速器"));
#endif
        }
        private static Client Inspect(IntPtr hwnd)
        {
            if(hwnd==IntPtr.Zero || !IsWindowVisible(hwnd) || IsIconic(hwnd) || !IsWindowEnabled(hwnd)) return null;
            var title=new StringBuilder(64);
            if(GetWindowText(hwnd,title,64)==0 || !title.ToString().Contains("雷神加速器")) return null;
            Rect r;
            var pt=Point.Empty;
            if(!GetClientRect(hwnd,out r) || !ClientToScreen(hwnd,ref pt)) return null;
            if(r.Right<960 || r.Right>3600 || Math.Abs(r.Bottom-r.Right*.625)>2) return null;
            string id=Stamp(hwnd);
            if(id==null) return null;
            return new Client(hwnd,pt,r.Right,r.Bottom,id+"|"+r.Right+"x"+r.Bottom);
        }
        public bool Same(Client b)
        {
            return b!=null && window==b.window && origin==b.origin && Key==b.Key;
        }
        public Rectangle Bounds { get { return new Rectangle(origin,new Size(width,height)); } }
        public bool WouldCoverButtons(Rectangle other)
        {
            other.Inflate(12,12);
            return other.IntersectsWith(game) || other.IntersectsWith(time) || other.IntersectsWith(titleBox);
        }
        public string Session { get {return Key+"|"+window.ToInt64();} }
        public bool Foreground { get { return window==GetForegroundWindow(); } }
        internal bool Original(string session)
        {
            if(session!=Session || !IsWindowEnabled(window) ||
               Stamp(window)+"|"+width+"x"+height!=Key) return false;
            var title=new StringBuilder(64);
            if(GetWindowText(window,title,64)==0 || !title.ToString().Contains("雷神加速器"))return false;
            return true;
        }
        public static bool MouseDown { get { return GetAsyncKeyState(1)<0; } }
        public bool OverStop()
        {
            Point p;
            return Foreground && GetCursorPos(out p) && Map(new Rectangle(257,382,202,48)).Contains(p) && Owns(p);
        }
        private bool Owns(Point p) { return GetAncestor(WindowFromPoint(p),2)==window; }
        private bool Visible(Rectangle rect)
        {
            foreach(int x in new[]{rect.Left,rect.Left+rect.Width/2,rect.Right-1})
                foreach(int y in new[]{rect.Top,rect.Top+rect.Height/2,rect.Bottom-1})
                    if(!Owns(new Point(x,y))) return false;
            return true;
        }
        private static Patch Capture(Rectangle r,Size target)
        {
            using(var bitmap=new Bitmap(r.Width,r.Height,PixelFormat.Format32bppArgb))
            {
                using(var g=Graphics.FromImage(bitmap)) g.CopyFromScreen(r.Location,Point.Empty,r.Size);
                if(r.Size==target) return Patch.Make(bitmap);
                using(var norm=new Bitmap(target.Width,target.Height,PixelFormat.Format32bppArgb))
                {
                    using(var g=Graphics.FromImage(norm))
                    {
                        g.InterpolationMode=InterpolationMode.HighQualityBilinear;
                        g.DrawImage(bitmap,new Rectangle(Point.Empty,target));
                    }
                    return Patch.Make(norm);
                }
            }
        }
        private bool AllVisible() {return !Protected && !Minimized && Visible(game) && Visible(time) && Visible(lower) && Visible(titleBox);}
        public Reading Read()
        {
            if(!AllVisible()) return null;
#if LOCAL_WINDOW_TEST
            // The fixture is nearly transparent. Read its own painting only,
            // keeping the real visibility and window ownership checks.
            return Offscreen();
#else
            var result=new Reading {Game=Capture(game,Reading.GameBox.Size),
                 Time=Capture(time,Reading.TimeBox.Size),LowerTime=Capture(lower,Reading.TimeBox.Size),
                 Title=Capture(titleBox,Reading.TitleBox.Size)};
            return Same(Inspect(window)) && AllVisible() ? result : null;
#endif
        }
        public static bool Busy
        {
            get {return MouseDown || GetAsyncKeyState(2)<0 || GetAsyncKeyState(4)<0 ||
                GetAsyncKeyState(16)<0 || GetAsyncKeyState(17)<0 || GetAsyncKeyState(18)<0;}
        }
        static Input Move(Point p)
        {
            int x0=GetSystemMetrics(76),y0=GetSystemMetrics(77);
            int w=GetSystemMetrics(78),h=GetSystemMetrics(79);
            return new Input{ mouse=new Mouse{ x=(int)(((p.X-x0)+.5)*65536.0/w),
                y=(int)(((p.Y-y0)+.5)*65536.0/h),flags=0xC001 }};
        }
        // Dispatch only while the exact recognised surface is visible at the destination.
        public Delivery TryPause(Profile profile,Watch watch,Background background,long now)
        {
            if(!watch.Verifying || !Same(Inspect(window)) || Busy) return Delivery.Deferred;
            var seen=Read();Label a,t;
            bool covered=seen==null;
            if(covered)seen=background.Fresh(this,now);
            profile.Identify(seen,out a,out t);
            if(a!=Label.Idle || t!=Label.Active || !watch.SameGame(seen.Title)) return Delivery.Deferred;
            return background.Dispatch(this,covered,now,null,seen);
        }
        public Delivery TryExitPause(Profile profile,GameExit exit,Games games,Background background,long now)
        {
            if(!exit.Ready || !games.Enabled || !Same(Inspect(window)) || Busy ||
                games.Running()!="")return Delivery.Deferred;
            var seen=Read();Label a,t;
            bool covered=seen==null;
            if(covered)seen=background.Fresh(this,now);
            profile.Identify(seen,out a,out t);
            if(t!=Label.Active || a==Label.Unknown || !exit.SameGame(Session,seen.Title))
                return Delivery.Deferred;
            return background.Dispatch(this,covered,now,games,seen);
        }
        internal Delivery SendPause()
        {
            if(Protected || Minimized)return Delivery.Deferred;
#if LOCAL_WINDOW_TEST
            // Never issue desktop input. Deliver only to the verified test form.
            if(window!=WindowTests.Target || !Exposed)throw new InvalidOperationException("Not the test target");
            return SendToClient(new Point(974,27),()=>window==WindowTests.Target && Exposed);
#else
            Point center=new Point(time.Left+time.Width/2,time.Top+time.Height/2+2);
            Point before;
            IntPtr dst=WindowFromPoint(center);
            if(dst==IntPtr.Zero || GetAncestor(dst,2)!=window || !IsWindowEnabled(dst)) return Delivery.Deferred;
            var input=new Input[]{Move(center),new Input{mouse=new Mouse{flags=2}},new Input{mouse=new Mouse{flags=4}}};
            if(!Interactive() || !Same(Inspect(window)) || !AllVisible() || Busy || !GetCursorPos(out before) ||
                WindowFromPoint(center)!=dst || !Owns(center)) return Delivery.Deferred;
            uint sent=SendInput((uint)input.Length,input,Marshal.SizeOf(typeof(Input)));
            if(sent==2) SendInput(1,new Input[]{input[2]},Marshal.SizeOf(typeof(Input)));
            if(sent!=0)
            {
                System.Threading.Thread.Sleep(80);
                Point now;
                if(GetCursorPos(out now) && time.Contains(now) && Math.Abs(now.X-center.X)<=9 &&
                    Math.Abs(now.Y-center.Y)<=7 && !Busy)
                    SetCursorPos(before.X,before.Y);
            }
            return sent==3?Delivery.Sent:Delivery.Blocked;
#endif
        }
    }
}
