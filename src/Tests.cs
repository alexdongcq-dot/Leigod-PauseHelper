using System;
using System.IO;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Text;

namespace PauseHelper
{
    // Offline fixtures only. This test assembly does not include Client.cs or desktop input.
    public static class Tests
    {
        static int count;
        static void Check(string name, bool ok)
        {
            if(!ok) throw new Exception("FAIL "+name);
            Console.WriteLine("PASS "+name); count++;
        }

        static Patch Draw(Rectangle box,string s,bool red)
        {
            using(var b=new Bitmap(box.Width,box.Height,PixelFormat.Format32bppArgb))
            using(var g=Graphics.FromImage(b))
            using(var f=new Font("Microsoft YaHei UI",box==Reading.TimeBox?13f:box==Reading.SecondsBox?15f:18f,GraphicsUnit.Pixel))
            using(var fmt=new StringFormat{Alignment=StringAlignment.Center,LineAlignment=StringAlignment.Center})
            {
                g.Clear(red?Color.FromArgb(218,54,57):Color.FromArgb(232,232,232));
                g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
                g.DrawString(s,f,red?Brushes.White:Brushes.Black,new RectangleF(0,0,b.Width,b.Height),fmt);
                return Patch.Make(b);
            }
        }
        private static Reading Active()
        {
            return new Reading {Game=Patch.Decode(Reading.GameBox,Glyphs.ClockFixture,true),Time=Patch.Decode(Reading.TimeBox,Glyphs.Pause,true)};
        }
        private static Reading Idle()
        {
            return new Reading {Game=Patch.Decode(Reading.GameBox,Glyphs.Start,false),Time=Patch.Decode(Reading.TimeBox,Glyphs.Resume,false)};
        }
        static readonly Patch title=Draw(Reading.TitleBox,"game 1",false);
        static readonly Patch other=Draw(Reading.TitleBox,"another game",false);
        static void CheckCoveredFallback()
        {
            var a=Active();a.Title=title;
            var b=Active();b.Title=title;
            for(int y=12;y<21;y++)for(int col=93;col<99;col++)
                b.Game.Mask[y*b.Game.W+col]^=1;
            var idle=Idle();idle.Title=title;
            var stopped=new Reading{Game=idle.Game,Time=a.Time,Title=title};
            var partial=new PauseProof("old",a,0);
            bool retry=false;
            for(int t=200;t<=6000;t+=200)
                retry|=partial.Observe(t,"old",t<1600?a:stopped,true,false);
            Check("Stopped acceleration with billing still active requires a separate pause",retry);
            Check("No third click after partial stop",!partial.Observe(6200,"old",stopped,true,false));
            partial=new PauseProof("old",a,0);
            bool early=false;
            for(int t=100;t<=4000;t+=100)
                early|=partial.Observe(t,"old",t<900?a:stopped,true,false);
            Check("No retry while a normal pause settles",!early && partial.Stopped);
            Check("Delayed pause cancels retry even under cover",!partial.Observe(4100,"old",idle,true,true,true)
                && partial.Disarmed && !partial.Observe(4900,"old",stopped,true,false));
            partial=new PauseProof("old",a,0);
            partial.Observe(800,"old",stopped,true,false);
            Check("Accelerating after a partial stop vetoes retry",!partial.Observe(1000,"old",a,true,false)
                && partial.Disarmed);
            partial=new PauseProof("old",a,0);
            partial.Observe(800,"old",stopped,true,false);
            Check("Uncertain process list vetoes partial retry",!partial.Observe(4200,"old",stopped,false,false)
                && partial.Disarmed);
            partial=new PauseProof("old",a,0);
            for(int t=2400;t<=4400;t+=200)partial.Observe(t,"old",stopped,true,false);
            Check("Changing page during verification vetoes retry",
                !partial.Observe(4600,"old",new Reading{Title=other,Game=idle.Game,Time=a.Time},true,false)
                && partial.Disarmed);
            partial=new PauseProof("old",a,0);
            for(int t=2400;t<=4400;t+=200)partial.Observe(t,"old",stopped,true,false);
            Check("Hidden frame breaks stable interval",!partial.Observe(4500,null,null,true,false) &&
                !partial.Observe(4700,"old",stopped,true,false));
            Check("No idle click from a stale frame",!partial.Observe(7100,"old",stopped,true,false));
            retry=false;
            for(int t=7300;t<=9500;t+=200)retry|=partial.Observe(t,"old",stopped,true,false);
            Check("Delayed restoration can still finish the pause",retry);
            var seconds=Draw(Reading.SecondsBox,"08",false);
            var tick=Draw(Reading.SecondsBox,"07",false);
            Check("Seconds detect movement but reject blank frames",seconds.ChangedDigits(tick) &&
                !seconds.ChangedDigits(seconds) && !seconds.ChangedDigits(Draw(Reading.SecondsBox,"",false)));
            stopped.Seconds=seconds;
            partial=new PauseProof("old",a,0);
            retry=false;
            for(int t=200;t<=5800;t+=200)retry|=partial.Observe(t,"old",stopped,true,false,true);
            Check("No background retry on frozen billing clock",!retry);
            stopped.Seconds=tick;
            Check("Live membership clock allows one covered retry",partial.Observe(6000,"old",stopped,true,false,true)
                && !partial.Observe(6200,"old",stopped,true,false,true));
            var w=Armed();
            bool manual=false;
            for(int t=400;t<=61000;t+=200)
                manual|=w.ObserveClient(t,"app",title,Label.Idle,Label.Active,true,false,true)!=Signal.None;
            Check("Manual stop cannot preempt the exit countdown",!manual && !w.Waiting && !w.Verifying);
            w.VerifyExit(61000,"app",title);
            Check("Slow exit verification keeps tracking",w.Observe(71000,"app",title,Label.Idle,Label.Active,true)==Signal.None
                && w.Verifying);
            w.VerifyFallback(72000);
            Check("Retry still requires both paused labels",w.Observe(72800,"app",title,Label.Idle,Label.Active,true)==Signal.None
                && w.Observe(73000,"app",title,Label.Idle,Label.Idle,true)==Signal.None
                && w.Observe(73400,"app",title,Label.Idle,Label.Idle,true)==Signal.Paused);
            w.VerifyExit(0,"app",title);
            Check("Persistent partial result times out without success",w.Observe(16000,"app",title,Label.Idle,
                Label.Active,true)==Signal.Failed && !w.Verifying);
            Check("Moving clock fixture",a.Game.Timer() && b.Game.Timer() && a.Game.Match(b.Game)<.99);
            var proof=new PauseProof("old",a,0);
            Check("No second request on hidden page",!proof.Observe(3300,"old",null,true,false));
            Check("Same frame alone is insufficient",!proof.Observe(3500,"old",a,true,false) &&
                !proof.Observe(3950,"old",a,true,false) && !proof.Observe(4400,"old",a,true,false));
            Check("One visible retry after live timer confirmed",proof.Observe(4650,"old",b,true,false)&&
                !proof.Observe(4850,"old",b,true,false));
            proof=new PauseProof("old",a,0);
            Check("Quiet mode refuses a frozen acceleration timer",
                !proof.Observe(3400,"old",a,true,false,true,true) &&
                !proof.Observe(3900,"old",a,true,false,true,true) &&
                !proof.Observe(4400,"old",a,true,false,true,true));
            Check("Quiet retry requires a live clock and remains bounded",
                proof.Observe(4700,"old",b,true,false,true,true) &&
                !proof.Observe(4900,"old",a,true,false,true,true));
            proof=new PauseProof("old",a,0);
            Check("Ordinary covered page cannot use hidden window exception",
                !proof.Observe(3400,"old",a,true,false,true) &&
                !proof.Observe(3900,"old",a,true,false,true) &&
                !proof.Observe(4400,"old",b,true,false,true));
            proof=new PauseProof("old",a,0);
            Check("Restart vetoes fallback",!proof.Observe(3100,"old",a,false,false) && proof.Disarmed);
            proof=new PauseProof("old",a,0);
            Check("Client replacement vetoes fallback",!proof.Observe(3100,"new",a,true,false)&&proof.Disarmed);
            proof=new PauseProof("old",a,0);
            Check("Paused header vetoes fallback",!proof.Observe(3100,"old",idle,true,false)&&proof.Disarmed);
            proof=new PauseProof("old",a,0);
            Check("Expired proof rejected",!proof.Observe(PauseProof.RetryLimit+1,"old",a,true,false)&&proof.Disarmed);
            proof=new PauseProof("old",a,0);
            Check("Busy pointer requires stable evidence again",!proof.Observe(3000,"old",a,true,false)&&
                !proof.Observe(3400,"old",a,true,false)&&!proof.Observe(3800,"old",a,true,true)&&
                !proof.Observe(4050,"old",b,true,false));
            b.Title=other;
            Check("Different game vetoes fallback",!proof.Observe(4250,"old",b,true,false)&&proof.Disarmed);
            var x=Playing();
            Check("Early exit cannot bind a different game",!x.AdoptExit(3900,3000,10,"ForzaHorizon5") && !x.Counting);
            Check("Stale early exit ignored",!x.AdoptExit(45100,2000,10,"HITMAN3"));
            Check("Valid absence credited once",x.AdoptExit(4000,3050,10,"HITMAN3") && !x.AdoptExit(4200,1000,10,"HITMAN3"));
            Check("Restart cancels credited wait",x.Sample(4600,"HITMAN3",10)==ExitAction.Restarted && !x.Counting);
        }
        static Watch Armed()
        {
            var w=new Watch();
            w.Observe(0,"app",title,Label.Active,Label.Active,true);
            w.Observe(200,"app",title,Label.Active,Label.Active,true);
            return w;
        }
        static Signal Stable(Watch w,bool auto)
        {
            Signal s=Signal.None;
            for(int t=400;t<=1600;t+=200)
            {
                s=w.Observe(t,"app",title,Label.Idle,Label.Active,auto);
                if(s!=Signal.None && t<1600) throw new Exception("Early request");
            }
            return s;
        }
        static Patch Get(Bitmap image,Point origin,Rectangle rect)
        {
            rect.Offset(origin);
            using(var b=image.Clone(rect,PixelFormat.Format32bppArgb))return Patch.Make(b);
        }
        static Reading Screen(string path,int left,int top)
        {
            using(var img=new Bitmap(path))
            {
                var o=new Point(left,top);
                return new Reading{Game=Get(img,o,Reading.GameBox),Time=Get(img,o,Reading.TimeBox),
                    LowerTime=Get(img,o,Reading.LowerTimeBox),Title=Get(img,o,Reading.TitleBox)};
            }
        }
        static Patch Tint(Patch source,Color bg,int remove)
        {
            using(var bitmap=new Bitmap(source.W,source.H,PixelFormat.Format32bppArgb))
            {
                int n=0;
                for(int k=0;k<source.Mask.Length;k++)
                {
                    bool ink=source.Mask[k]!=0 && (++n%100)>=remove;
                    bitmap.SetPixel(k%source.W,k/source.W,ink?Color.FromArgb(23,35,46):bg);
                }
                return Patch.Make(bitmap);
            }
        }
        static Patch HoverTimer(Patch source,int cursorX)
        {
            using(var image=new Bitmap(source.W,source.H,PixelFormat.Format32bppArgb))
            {
                for(int y=0;y<source.H;y++)for(int x=0;x<source.W;x++)
                {
                    int dx=x-cursorX,dy=y-17;
                    int halo=(int)(100*Math.Exp(-(dx*dx+dy*dy)/1170.0));
                    var bg=Color.FromArgb(52,52+halo/2,52+halo);
                    image.SetPixel(x,y,source.Mask[y*source.W+x]!=0?Color.FromArgb(213,232,255):bg);
                }
                return Patch.Make(image);
            }
        }
        static Signal Replay(Watch w,long t,Reading r)
        {
            Label game,time;
            new Profile().Identify(r,out game,out time);
            return w.Observe(t,"leigod",r==null?null:r.Title,game,time,true);
        }
        static GameExit Playing()
        {
            var x=new GameExit();
            x.View(0,"a",title,Label.Active,Label.Active,true,false);
            x.Sample(100,"HITMAN3",10);
            x.Sample(1000,"HITMAN3",10);
            x.Sample(2200,"HITMAN3",10);
            return x;
        }
        static GameExit LeftGame()
        {
            var x=Playing();
            for(int t=3000;t<=13000;t+=1000)x.Sample(t,"",10);
            return x;
        }
        static void ExitTests(bool localTrial)
        {
            var g=Games.DefaultGames();
            Check("Defaults",g.Enabled && g.Seconds==10 && g.Names.Contains("HITMAN3") &&
                g.Names.Contains("ForzaHorizon5") && g.Names.Contains("GTA5_Enhanced") &&
                g.Names.Contains("DeltaForceClient-Win64-Shipping"));
            Check("Launchers excluded",!Games.Allowed("Launcher") && !Games.Allowed("steam") &&
                !Games.Allowed("GTA5_Enhanced_BE") && !Games.Allowed("DeltaForceClient"));
            string file=Path.Combine(Path.GetTempPath(),"PauseHelper-test-"+Guid.NewGuid().ToString("N")+".conf");
            try {
                g.Names.Add("SampleGame");g.Seconds=15;g.Enabled=false;g.Save(file);
                var loaded=Games.Load(file);
                Check("Local settings",!loaded.Enabled && loaded.Seconds==15 && loaded.Names.Contains("samplegame"));
                loaded.Names.Remove("SampleGame");loaded.Save(file);
                Check("Removed entry",!Games.Load(file).Names.Contains("SampleGame"));
            }finally{if(File.Exists(file))File.Delete(file);}
            var x=new GameExit();
            x.Sample(200,"HITMAN3",10);x.Sample(2400,"HITMAN3",10);
            Check("No acceleration, no exit monitoring",x.Sample(3000,"",10)==ExitAction.None&&!x.Counting);
            x.View(0,"a",title,Label.Active,Label.Active,true,false);
            x.Sample(100,"HITMAN3",10);x.Sample(900,"",10);
            Check("Transient process ignored",!x.Tracked&&!x.Counting);
            x=Playing();Check("Game detected",x.Tracked&&!x.Counting);
            Check("Exit begins countdown",x.Sample(3000,"",10)==ExitAction.Countdown && x.Left(3001)==10);
            Check("Restart cancels",x.Sample(3800,"HITMAN3",10)==ExitAction.Restarted&&!x.Counting);
            x=Playing();x.Sample(3000,"",10);
            Check("Game switch cancels",x.Sample(3900,"ForzaHorizon5",10)==ExitAction.Conflict&&!x.Counting);
            x=Playing();
            Check("Two games cannot trigger",x.Sample(3200,Games.Several,10)==ExitAction.Conflict&&!x.Tracked);
            x=Playing();x.Sample(3000,"",10);x.Sample(4000,null,10);
            Check("Read failure stops timer",!x.Counting);
            x=LeftGame();
            Check("Page change cancels",x.View(13000,"a",other,Label.Active,Label.Active,true,false)==ExitAction.Switched);
            x=LeftGame();
            Check("Different window cancels",x.View(13000,"b",title,Label.Active,Label.Active,true,false)==ExitAction.Switched);
            x=LeftGame();
            Check("Already paused",x.View(13000,"a",title,Label.Idle,Label.Idle,false,false)==ExitAction.Cancelled);
            x=LeftGame();
            Check("Restore the same client once",x.View(13000,null,null,Label.Unknown,Label.Unknown,false,false)==ExitAction.Reveal &&
                x.View(13300,null,null,Label.Unknown,Label.Unknown,false,false)==ExitAction.None);
            Check("No click on hidden timeout",x.View(39000,null,null,Label.Unknown,Label.Unknown,false,false)==ExitAction.Expired);
            x=LeftGame();
            Check("Busy mouse prevents click",x.View(13000,"a",title,Label.Active,Label.Active,true,true)==ExitAction.None && !x.Ready);
            x.View(13100,"a",title,Label.Active,Label.Active,true,false);
            Check("Active timer can be paused after exit",x.View(13500,"a",title,Label.Active,Label.Active,true,false)==ExitAction.Pause && x.Ready);
            x.Reset();Check("Cancel drops session",!x.Ready&&!x.Tracked&&!x.Anchored);
            x=Playing();for(int t=3000;t<=7200000;t+=1000)
            {
                x.Sample(t,"HITMAN3",10);
                x.View(t,null,null,Label.Unknown,Label.Unknown,false,false);
            }
            Check("Two-hour fullscreen session",x.Tracked && x.Sample(7201000,"",10)==ExitAction.Countdown);
            for(int t=7202000;t<=7211000;t+=1000)x.Sample(t,"",10);
            Check("Restore after a long fullscreen game",x.View(7211000,null,null,Label.Unknown,Label.Unknown,false,false)==ExitAction.Reveal);
            x.View(7211200,"a",title,Label.Active,Label.Active,false,false);
            Check("Restored page needs stable evidence",!x.Ready &&
                x.View(7211400,"a",title,Label.Active,Label.Active,false,false)==ExitAction.None);
            Check("Pause once the restored page is stable",x.View(7211600,"a",title,Label.Active,Label.Active,true,false)==ExitAction.Pause);
            Check("Restart just before dispatch disarms",x.Sample(7211800,"HITMAN3",10)==ExitAction.Restarted && !x.Ready);
            x=Playing();x.Sample(3000,"",10);
            Check("Sleep cancels exit detection",x.Sample(90000,"",10)==ExitAction.Cancelled && !x.Anchored);
            x=LeftGame();x.View(13000,"a",title,Label.Active,Label.Active,true,false);
            Check("A failed process scan cancels pending input",x.Sample(13300,null,10)==ExitAction.None &&
                x.View(13500,"a",title,Label.Active,Label.Active,true,false)==ExitAction.None && !x.Ready);
            x=LeftGame();x.Sample(14000,"",10);
            Check("Unknown label cannot authorise click",x.View(14000,"a",title,Label.Active,Label.Unknown,true,false)==ExitAction.None&&!x.Ready);
            var watch=new Watch();watch.VerifyExit(14000,"a",title);
            watch.Observe(14300,"a",title,Label.Idle,Label.Idle,true);
            Check("Exit result confirmed",watch.Observe(14800,"a",title,Label.Idle,Label.Idle,true)==Signal.Paused);
            if(localTrial)
            {
                string path=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"GameExitTrial.exe");
                var selected=new Games();selected.Names.Add("GameExitTrial");
                var detected=new Games();
                var game=new Catalog.Entry{Name="GameExitTrial",Title="Trial",Source="Fixture"};
                game.Paths.Add(path);detected.Library.Items.Add(game.Name,game);
                using(var process=System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(path,"2000"){UseShellExecute=false,CreateNoWindow=true}))
                {
                    System.Threading.Thread.Sleep(200);
                    Check("Local process presence",selected.Running()=="GameExitTrial");
                    Check("Smart path matches a real process",detected.Running()=="GameExitTrial");
                    game.Paths.Clear();game.Paths.Add(Path.Combine(Path.GetTempPath(),"not-the-same-game","GameExitTrial.exe"));
                    Check("Smart path rejects a different file with the same name",detected.Running()=="");
                    game.Paths.Clear();game.Paths.Add(path);
                    Check("Local process exit",process.WaitForExit(5000)&&selected.Running()=="");
                    Check("Smart process exit",detected.Running()=="");
                }
            }
        }
        public static int Main(string[] args)
        {
            try
            {
                bool localTrial=args.Length==1 && args[0]=="--local-trial";
                if(localTrial)args=new string[0];
                var i=Idle();var a=Active();
                var s=new Reading{Game=i.Game,Time=a.Time};
                var p=new Profile();Label game,time;
                p.Identify(i,out game,out time);
                Check("Idle labels from prior preview",game==Label.Idle && time==Label.Idle);
                p.Identify(a,out game,out time);
                Check("Red timer and pause button",game==Label.Active && time==Label.Active);
                p.Identify(s,out game,out time);
                Check("Disconnected, still billing",game==Label.Idle && time==Label.Active);
                if(args.Length!=0)
                {
                    using(var img=new Bitmap(args[0]))
                    using(var b=img.Clone(new Rectangle(356,421,122,34),PixelFormat.Format32bppArgb))
                    using(var t=img.Clone(new Rectangle(998,45,70,24),PixelFormat.Format32bppArgb))
                    {
                        var frame=new Reading{Game=Patch.Make(b),Time=Patch.Make(t)};
                        p.Identify(frame,out game,out time);
                        Check("Raw client capture, two crops",game==Label.Active && time==Label.Active);
                        Check("Pause glyph alignment",frame.Time.Match(a.Time)>.99);
                        Check("Timer alignment",frame.Game.Match(a.Game)>.99);
                    }
                }
                foreach(var clockText in new[]{"00:00:01","00:22:48","01:59:59","08:43:21","12:30:47","23:11:11"})
                {
                    var frame=Active();
                    var mask=frame.Game.Mask;
                    for(int y=10;y<=24;y++)for(int x=0;x<122;x++)
                    {
                        if((x>=44 && x<50) || (x>=72 && x<78)) continue;
                        mask[y*122+x]=0;
                    }
                    for(int j=0;j<8;j++)
                    {
                        int[] left={22,34,0,50,62,0,79,90};
                        if(clockText[j]==':') continue;
                        string digit=clockText[j].ToString();
                        var pix=Draw(Reading.GameBox,digit,true);
                        for(int y=10;y<=24;y++) for(int x=0;x<10;x++)
                            mask[y*122+left[j]+x]=pix.Mask[y*122+x+56];
                    }
                    Check("Changing timer "+clockText,frame.Game.Timer());
                }
                foreach(int cursor in new[]{-4,31,58,86,125})
                {
                    var grey=new Reading{Game=HoverTimer(a.Game,cursor),Time=a.Time};
                    p.Identify(grey,out game,out time);
                    Check("Clock under pointer "+cursor,game==Label.Active && time==Label.Active);
                }
                Check("Blue halo on start text rejected",!HoverTimer(i.Game,58).Timer());
                var blank=Draw(Reading.GameBox,"",true);
                Check("Blue halo on empty control rejected",!HoverTimer(blank,58).Timer());
                Check("Empty red button rejected",!blank.Timer());
                Check("Wrong timer background rejected",!Patch.Decode(Reading.GameBox,Glyphs.ClockFixture,false).Timer());
                p.Identify(new Reading{Game=blank,Time=Patch.Decode(Reading.TimeBox,Glyphs.Resume,true)},out game,out time);
                Check("Red resume text rejected",time==Label.Unknown);
                p.Identify(new Reading{Game=blank,Time=Patch.Decode(Reading.TimeBox,Glyphs.Pause,false)},out game,out time);
                Check("Light pause text rejected",time==Label.Unknown);
                p.Identify(new Reading{Game=Draw(Reading.GameBox,"一键加速",false),Time=Draw(Reading.TimeBox,"立即充值",true)},out game,out time);
                Check("Unrelated buttons rejected",game==Label.Unknown && time==Label.Unknown);
                p.Identify(new Reading{Game=i.Game,Time=Draw(Reading.TimeBox,"不可暂停",true)},out game,out time);
                Check("Non-pausable label rejected",time==Label.Unknown);
                p.Identify(null,out game,out time);
                Check("No window",game==Label.Unknown && time==Label.Unknown);
                if(args.Length>1)
                {
                    var before=Screen(args[0],59,32);
                    var after=Screen(args[1],562,46);
                    p.Identify(after,out game,out time);
                    Check("Second screenshot: stopped, still billing",game==Label.Idle && time==Label.Active);
                    Console.WriteLine("Same game score "+before.Title.Match(after.Title));
                    Check("Same game after moving client",before.Title.Match(after.Title)>=.83);
                    var replay=new Watch();
                    Replay(replay,0,before);Replay(replay,200,before);
                    Check("Armed from raw timer",replay.Armed);
                    Replay(replay,400,null);Replay(replay,2000,null);
                    int clicks=0;
                    for(int t=2100;t<=5000;t+=100)if(Replay(replay,t,after)==Signal.CheckAgain) clicks++;
                    Check("Full screenshot replay requests exactly one click after interruption",clicks==1);
                    var done=Idle();done.Title=after.Title;
                    Replay(replay,5200,done);
                    Check("Final paused state confirmed",Replay(replay,5600,done)==Signal.Paused);
                }
                var w=new Watch();
                Check("No click on idle start",Stable(w,true)==Signal.None);
                w=new Watch();w.Observe(0,"app",title,Label.Active,Label.Active,true);
                Check("Single active frame cannot arm",Stable(w,true)==Signal.None);
                w=Armed();
                Check("No mouse edge needed",Stable(w,true)==Signal.CheckAgain && w.Verifying);
                Check("Debounced paused readback",w.Observe(1800,"app",title,Label.Idle,Label.Idle,true)==Signal.None &&
                    w.Observe(2200,"app",title,Label.Idle,Label.Idle,true)==Signal.Paused);
                w=Armed();Check("Reminder never sends click",Stable(w,false)==Signal.Remind && !w.Verifying);
                w=Armed();w.Observe(400,"app",title,Label.Idle,Label.Active,true);
                Check("Manual pause",w.Observe(800,"app",title,Label.Idle,Label.Idle,true)==Signal.Paused && !w.Waiting);
                w=Armed();w.Observe(400,"app",title,Label.Idle,Label.Active,true);
                Check("Restart cancels",w.Observe(600,"app",title,Label.Active,Label.Active,true)==Signal.Restarted);
                w=Armed();Check("Game switch cancels",w.Observe(400,"app",other,Label.Idle,Label.Active,true)==Signal.Changed);
                w=Armed();Check("Client change cancels",w.Observe(400,"new",title,Label.Idle,Label.Active,true)==Signal.Changed);
                w=Armed();w.Observe(400,"app",title,Label.Idle,Label.Active,true);
                w.Observe(600,null,null,Label.Unknown,Label.Unknown,true);
                Check("Temporary focus loss keeps pending",w.Waiting && w.Remaining(800)==-1);
                w.Observe(3000,"app",title,Label.Idle,Label.Active,true);
                w.Observe(3500,"app",title,Label.Idle,Label.Active,true);
                w.Observe(4000,"app",title,Label.Idle,Label.Active,true);
                Check("Resumes after full stable interval",w.Observe(4200,"app",title,Label.Idle,Label.Active,true)==Signal.CheckAgain);
                w=Armed();
                for(int t=400;t<=1800;t+=200)w.Observe(t,"app",title,Label.Idle,Label.Active,true,true);
                Check("No dispatch during other input",w.Waiting);
                Check("After release",w.Observe(2000,"app",title,Label.Idle,Label.Active,true)==Signal.CheckAgain);
                w.Deferred();Check("No dispatch if final check fails",w.Waiting && w.Remaining(2000)==-1);
                w=Armed();w.Observe(400,"app",title,Label.Idle,Label.Active,true);
                Check("Expiry on prolonged loss",w.Observe(31000,null,null,Label.Unknown,Label.Unknown,true)==Signal.Lost);
                w=Armed();Stable(w,true);int failures=0,retries=0;
                for(int t=1800;t<15000;t+=200)
                {
                    var result=w.Observe(t,"app",title,Label.Idle,Label.Active,true);
                    if(result==Signal.Failed) failures++;
                    if(result==Signal.CheckAgain) retries++;
                }
                Check("No retry on timeout",failures==1 && retries==0);
                w=Armed();Stable(w,true);w.Observe(1850,null,null,Label.Unknown,Label.Unknown,true);
                Check("Brief occlusion while verifying",w.Verifying);
                w=Armed();w.Observe(400,"app",title,Label.Idle,Label.Active,true);
                Check("Sleep clears stale evidence",w.Observe(55555,"app",title,Label.Idle,Label.Active,true)==Signal.Lost && !w.Waiting);
                var hover=Idle();hover.LowerTime=hover.Time;hover.Time=blank;
                p.Identify(hover,out game,out time);
                Check("Shifted header",time==Label.Idle);
                var blue=Color.FromArgb(179,211,241);
                var lit=new Reading{Game=i.Game,Time=Tint(i.Time,blue,0)};
                p.Identify(lit,out game,out time);
                Check("Blue hover on resume is safe to read",time==Label.Idle && !lit.Time.Light);
                lit.Time=Tint(a.Time,blue,0);p.Identify(lit,out game,out time);
                Check("Light blue pause glyph never authorises a click",time==Label.Unknown);
                lit.Time=Draw(Reading.TimeBox,"立即充值",false);p.Identify(lit,out game,out time);
                Check("Pale non-resume text ignored",time==Label.Unknown);
                w=Armed();
                w.Observe(520,"app",other,Label.Unknown,Label.Unknown,true,true);
                w.Observe(3500,"app",other,Label.Unknown,Label.Unknown,true,false);
                w.Observe(4600,"app",other,Label.Unknown,Label.Unknown,true,true);
                Check("Confirmation popup and second press retain session",w.Armed);
                w.Observe(4800,"app",title,Label.Idle,Label.Active,true);
                w.Observe(5300,"app",title,Label.Idle,Label.Active,true);
                w.Observe(5800,"app",title,Label.Idle,Label.Active,true);
                Check("Confirmed stop issues one request",w.Observe(6100,"app",title,Label.Idle,Label.Active,true)==Signal.CheckAgain);
                lit.Time=Tint(i.Time,blue,0);p.Identify(lit,out game,out time);
                w.Observe(6600,"app",title,game,time,true);
                Check("Hover confirms success without a retry",w.Observe(7000,"app",title,game,time,true)==Signal.Paused);
                ExitTests(localTrial);
                DiscoveryTests.Run(Check);
                LaunchTests.Run(Check);
                CheckCoveredFallback();
                Console.WriteLine("Passed "+count+" tests.");
                return 0;
            }
            catch(Exception ex){Console.WriteLine(ex.Message);return 1;}
        }
    }
}
