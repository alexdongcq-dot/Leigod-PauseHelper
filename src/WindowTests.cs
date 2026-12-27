#if LOCAL_WINDOW_TEST
using System;
using System.Drawing;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Windows.Automation;

namespace PauseHelper
{
    // Self-contained foreground-independent WinForms fixture. It cannot send
    // desktop input and the test build only accepts its own target handle.
    internal sealed class WindowTests : Form
    {
        public static IntPtr Target;
        static int count;
        static bool passed;
        readonly Button pause=new Button();
        bool paused,paintHeader;
        bool visibleAction,focusTaken;
        bool split,disconnected,hideOnDisconnect;
        string seconds;
        int headerRequests;
        int calls;
        int selections,starts;
        bool scenario,selected;
        DateTime requested;
        static readonly Patch start=Patch.Decode(Reading.GameBox,Glyphs.Start,false);
        static readonly Patch timer=Patch.Decode(Reading.GameBox,Glyphs.ClockFixture,true);
        static readonly Patch resume=Patch.Decode(Reading.TimeBox,Glyphs.Resume,false);
        static readonly Patch stop=Patch.Decode(Reading.TimeBox,Glyphs.Pause,true);
        protected override bool ShowWithoutActivation {get{return true;}}
        protected override void OnActivated(EventArgs e)
        {
            if(Client.QuietWindow.Owns(Handle))focusTaken=true;
            base.OnActivated(e);
        }
        sealed class Cover:Form
        {
            protected override bool ShowWithoutActivation {get{return true;}}
            public int Presses;
            protected override void OnMouseDown(MouseEventArgs e){Presses++;base.OnMouseDown(e);}
        }
        static void Check(string name,bool condition)
        {
            if(!condition)throw new InvalidOperationException("FAIL "+name);
            Console.WriteLine("PASS "+name);count++;
        }
        static void Draw(Graphics g,Point origin,Patch patch)
        {
            using(var fill=new SolidBrush(patch.Red?Color.FromArgb(218,54,57):Color.FromArgb(232,232,232)))
                g.FillRectangle(fill,origin.X,origin.Y,patch.W,patch.H);
            for(int i=0;i<patch.Mask.Length;i++)if(patch.Mask[i]!=0)
                g.FillRectangle(patch.Red?Brushes.White:Brushes.Black,origin.X+i%patch.W,origin.Y+i/patch.W,1,1);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Draw(e.Graphics,Reading.GameBox.Location,paused || disconnected?start:timer);
            if(paintHeader)Draw(e.Graphics,Reading.TimeBox.Location,paused?resume:stop);
            if(seconds!=null)
            {
                using(var f=new Font("Microsoft YaHei UI",15f,GraphicsUnit.Pixel))
                using(var fmt=new StringFormat{Alignment=StringAlignment.Center,LineAlignment=StringAlignment.Center})
                    e.Graphics.DrawString(seconds,f,Brushes.White,Reading.SecondsBox,fmt);
            }
            if(!scenario)e.Graphics.DrawString("Test Arena",SystemFonts.DefaultFont,Brushes.White,400,95);
            else
            {
                using(var big=new Font("Microsoft YaHei UI",26f,FontStyle.Bold,GraphicsUnit.Pixel))
                using(var small=new Font("Microsoft YaHei UI",14f,FontStyle.Bold,GraphicsUnit.Pixel))
                {
                    e.Graphics.TextRenderingHint=System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
                    e.Graphics.DrawString(selected?"杀手暗杀世界":"极限竞速地平线5",big,Brushes.Gainsboro,391,87);
                    e.Graphics.DrawString("杀手暗杀世界",small,Brushes.LightGray,61,300);
                    e.Graphics.DrawString("全区服",small,Brushes.Gray,86,320);
                }
            }
        }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if(scenario && (!Client.IsQuiet(Target) || !Client.QuietWindow.Owns(Target)))visibleAction=true;
            if(paintHeader && Reading.TimeBox.Contains(e.Location))
            {
                headerRequests++;
                if(split && !disconnected)
                {
                    disconnected=true;
                    if(hideOnDisconnect)Client.ForPreview().MinimizeAgain();
                }
                else paused=!paused;
                Invalidate(true);return;
            }
            if(!scenario)return;
            if(new Rectangle(60,295,165,28).Contains(e.Location)){selections++;selected=true;}
            else if(Reading.GameBox.Contains(e.Location))
            {
                starts++;requested=DateTime.UtcNow;paused=false;pause.AccessibleName="暂停时长";
            }
            Invalidate(true);
        }
        async Task PaintedButton(Cover cover)
        {
            // No child control or invoke pattern, like a Chromium-rendered header.
            pause.Visible=false;paintHeader=true;paused=false;Invalidate(true);
            await Task.Delay(150);
            var c=Client.ForPreview();
            Check("Covered window without native button",!c.Exposed && await Task.Run(()=>Accessible.Find(Target,c.PauseRect))==null);
            var bg=new Background();var p=new Profile();var games=new Games();
            var x=new GameExit();var watch=new Watch();
            var before=await Task.Run(()=>c.Offscreen());
            SlowConnection(c,before);
            x.View(0,c.Session,before.Title,Label.Active,Label.Active,true,false);
            x.Sample(50,"Sample",5);x.Sample(2100,"Sample",5);
            for(int t=3000;t<=8000;t+=1000)x.Sample(t,"",5);
            var clock=Stopwatch.StartNew();
            bool issued=false,ok=false;
            while(clock.ElapsedMilliseconds<3000)
            {
                var now=8000+clock.ElapsedMilliseconds;
                var r=bg.Read(c,now,true,false);
                Label a,t;p.Identify(r,out a,out t);
                var page=r==null?null:r.Title;
                if(issued)
                {
                    if(watch.Observe(now,c.Session,page,a,t,true)==Signal.Paused){ok=true;break;}
                }
                else if(x.View(now,c.Session,page,a,t,true,false)==ExitAction.Pause)
                {
                    var sent=await Task.Run(()=>c.TryExitPause(p,x,games,bg,8000+clock.ElapsedMilliseconds));
                    Check("Painted header accepts pause while covered",sent==Delivery.Sent);
                    issued=true;watch.VerifyExit(now,c.Session,x.Page);
                }
                await Task.Delay(125);
            }
            Check("Read both paused labels under cover",ok && paused);
            Check("One pause only and no input to covering form",headerRequests==1 && cover.Presses==0 && !c.Exposed);
            bg.Clear();
            paintHeader=false;pause.Visible=true;Invalidate(true);
        }
        static void SlowConnection(Client c,Reading active)
        {
            var g=new Games{Seconds=10};
            var request=new StartResult{Key="TestTitle",Session=c.Session,Title=active.Title,Sent=true};
            var monitor=new StartMonitor((s,w,b)=>{});
            monitor.BeginVerification(request,100);
            var w1=new Watch();var exit=new GameExit();
            monitor.Poll(5100,g,c,null,w1,exit,false);
            monitor.Poll(10600,g,c,null,w1,exit,false);
            Check("Delayed connection retains exit after 10 seconds",monitor.Busy && !exit.Counting);
            for(int t=11300;t<=11600;t+=300)
            {
                w1.Observe(t,c.Session,active.Title,Label.Active,Label.Active,true);
                exit.View(t,c.Session,active.Title,Label.Active,Label.Active,w1.Armed,false);
                monitor.Poll(t,g,c,active,w1,exit,false);
            }
            Check("Late timer inherits elapsed exit delay",exit.Counting && exit.Tracked && !monitor.Busy && exit.Left(11600)==4);
            Check("Late timer still needs stable confirmation",exit.View(11610,c.Session,active.Title,Label.Active,Label.Active,true,false)==ExitAction.None);
            var noTimer=new StartMonitor((s,w,b)=>{});
            noTimer.BeginVerification(request,0);
            var empty=new GameExit();
            noTimer.Poll(31000,g,c,null,new Watch(),empty,false);
            Check("No unverified pause after activation timeout",!noTimer.Busy && !empty.Tracked && !empty.Counting);
        }
        async Task MinimizedExit(Client original,GameExit x,Games settings,long gone,bool covered,bool delayed)
        {
            string label=covered?"covered":delayed?"delayed":"restored";
            var watch=new Watch();var bg=new Background();var profile=new Profile();
            headerRequests=0;paintHeader=split=true;hideOnDisconnect=!covered && !delayed;
            paused=disconnected=false;pause.Visible=false;seconds="58";Invalidate(true);
            for(int n=1;n<=10;n++)x.Sample(gone+n*1000,"",10);
            long startAt=gone+10000;
            Check(label+" minimized at countdown expiry",original.Minimized &&
                x.View(startAt,null,null,Label.Unknown,Label.Unknown,false,false)==ExitAction.Reveal);
            bg.Reveal(original,x.ClientId,startAt);
            await Task.Delay(450);
            using(var cover=new Cover{FormBorderStyle=FormBorderStyle.None,ShowInTaskbar=false,
                StartPosition=FormStartPosition.Manual,Bounds=Bounds,Opacity=.04,BackColor=Color.Black})
            {
                if(covered){cover.Show(this);await Task.Delay(150);}
                bool verified=false,partial=false,hidden=false,visiblePath=false,exposed=false;
                long sent=-1;
                int extra=0;
                for(long now=startAt+500;now<startAt+19000;now+=200)
                {
                    if(sent>=0 && disconnected)
                    {
                        if(delayed && now-sent>=3800)paused=true;
                        seconds=(58-(now-sent)/1000).ToString("00");
                        Invalidate(true);
                    }
                    var c=Client.ForPreview();
                    if(c!=null && (!Client.IsQuiet(Target) || c.Exposed || c.Foreground))
                    {
                        if(!exposed)Console.WriteLine(label+" at "+(now-startAt)+" quiet="+Client.IsQuiet(Target)+
                            " owned="+Client.QuietWindow.Owns(Target)+" exposed="+c.Exposed+" focused="+c.Foreground+" activated="+focusTaken);
                        exposed=true;
                    }
                    var r=bg.Read(c,now,true,false);
                    Label a,t;profile.Identify(r,out a,out t);
                    string id=c==null?null:c.Session;
                    Patch page=r==null?null:r.Title;
                    var signal=watch.ObserveClient(now,id,page,a,t,true,false,x.Counting);
                    if(signal==Signal.Paused){verified=true;break;}
                    if(signal!=Signal.None)throw new Exception(label+" unexpected signal "+signal);
                    if(watch.Verifying)
                    {
                        if(c==null)hidden=true;
                        if(a==Label.Idle && t==Label.Active)partial=true;
                        var retry=bg.VerifyExitPause(now,c,r,watch);
                        if(retry==Delivery.Sent)extra++;
                    }
                    else
                    {
                        x.Sample(now,settings.Running(),10);
                        if(x.View(now,id,page,a,t,watch.Armed,false)==ExitAction.Pause)
                        {
                            var first=await Task.Run(()=>c.TryExitPause(profile,x,settings,bg,now));
                            Check(label+" first pause delivered",first==Delivery.Sent && bg.ExitSent);
                            visiblePath=!bg.BackgroundSent;sent=now;
                            Console.WriteLine(label+" initial route "+(visiblePath?"visible":"background")+" at "+(sent-startAt));
                            watch.VerifyExit(now,id,x.Page);x.Reset();
                        }
                    }
                    bg.Maintain(now,watch.Verifying);
                    await Task.Delay(100);
                }
                Check(label+" silent window delivery",!visiblePath && !visibleAction);
                Check(label+" no visible window or focus change (activated="+focusTaken+")",!exposed && !focusTaken);
                Check(label+" observed partial stop",partial && (!hideOnDisconnect || hidden));
                Check(label+" verified both labels",verified && paused);
                Check(label+" bounded requests",headerRequests==(delayed?1:2) && extra==(delayed?0:1));
                Check(label+" no input to cover",cover.Presses==0);
                bg.Clear();
                if(covered)cover.Close();
                await Task.Delay(300);
                Check(label+" minimized and style released",original.Minimized && !Client.IsQuiet(Target) &&
                    !Client.QuietWindow.Owns(Target));
            }
        }
        async Task StartScenario()
        {
            var info=new ProcessStartInfo(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"GameExitTrial.exe"),"5500"){
                CreateNoWindow=true,UseShellExecute=false};
            var settings=new Games();
            settings.Names.Add("GameExitTrial");settings.Links["GameExitTrial"]="杀手暗杀世界";
            var monitor=new StartMonitor((s,err,show)=>Console.WriteLine(s));
            var watch=new Watch();var exit=new GameExit();var profile=new Profile();
            var clock=Stopwatch.StartNew();
            scenario=true;selected=false;paused=true;Invalidate(true);
            if(Client.ForPreview()!=null)Client.ForPreview().MinimizeAgain();
            await Task.Delay(420);
            Check("Initially minimized",Client.ForPreview()==null);
            using(var p=Process.Start(info))
            {
                var birth=p.StartTime.ToUniversalTime();
                Client lastClient=null;
                bool received=false;
                while(clock.ElapsedMilliseconds<7300)
                {
                    var c=Client.ForPreview();
                    if(c!=null)lastClient=c;
                    var view=c==null?null:await Task.Run(()=>c.Offscreen());
                    Label a,t;profile.Identify(view,out a,out t);
                    var now=clock.ElapsedMilliseconds;
                    watch.Observe(now,c==null?null:c.Session,view==null?null:view.Title,a,t,true);
                    exit.View(now,c==null?null:c.Session,view==null?null:view.Title,a,t,watch.Armed,false);
                    monitor.Poll(now,settings,c,view,watch,exit,false);
                    if(!monitor.Busy && watch.Armed && exit.Tracked){received=true;break;}
                    await Task.Delay(monitor.Busy?110:300);
                }
                var ms=(requested-birth).TotalMilliseconds;
                Console.WriteLine("Process creation to simulated Start click (ms) "+ms.ToString("0"));
                Check("Exactly one navigation to the requested game",selected && selections==1);
                Check("Exactly one background request inside five seconds",starts==1 && ms>0 && ms<5000);
                Check("Silent navigation and acceleration without foreground input",!visibleAction && !focusTaken);
                Check("Timer verified and exit tracking handed over",received);
                await Task.Delay(375);
                Check("Original minimized state restored",Client.ForPreview()==null && !Client.IsQuiet(Target));
                await Task.Run(()=>p.WaitForExit(7000));
                var gone=clock.ElapsedMilliseconds;
                Check("Recognize simulated process exit",exit.Sample(gone,settings.Running(),10)==ExitAction.Countdown);
                var owner=lastClient;
                var page=exit.Page;
                var checking=new StartMonitor((s,w,b)=>{});
                checking.BeginVerification(new StartResult{Key="GameExitTrial",Source=owner,Session=owner.Session,
                    Title=page,Sent=true},0);
                checking.Poll(1500,settings,null,null,new Watch(),new GameExit(),false);
                await Task.Delay(350);
                Check("Timer verification is invisible",!owner.Minimized && Client.IsQuiet(Target) &&
                    Client.ForPreview().Session==owner.Session && starts==1 && !focusTaken);
                owner.MinimizeAgain();await Task.Delay(380);
                checking.Poll(2400,settings,null,null,new Watch(),new GameExit(),false);
                await Task.Delay(200);
                Check("Pending start cannot repeatedly restore or request acceleration",owner.Minimized && starts==1);
                checking.Cancel();
                Check("Cancellation cleans up the temporary window style",owner.Minimized && !Client.IsQuiet(Target));
                await MinimizedExit(owner,exit,settings,gone,false,false);
                for(int n=0;n<2;n++)
                {
                    var next=new GameExit();
                    next.View(0,owner.Session,page,Label.Active,Label.Active,true,false);
                    next.ConfirmStart(owner.Session,page,"GameExitTrial");
                    next.Sample(100,"",10);
                    await MinimizedExit(owner,next,settings,100,n==0,n==1);
                }
            }
        }
        WindowTests()
        {
            Text="停表助手测试画布 · 雷神加速器模拟界面";
            FormBorderStyle=FormBorderStyle.None;ShowInTaskbar=false;Opacity=.02;
            StartPosition=FormStartPosition.Manual;Location=new Point(12,12);
            AutoScaleMode=AutoScaleMode.None;ClientSize=new Size(1200,750);BackColor=Color.FromArgb(19,19,19);
            pause.Bounds=Reading.TimeBox;pause.FlatStyle=FlatStyle.Flat;pause.FlatAppearance.BorderSize=0;
            pause.AccessibleName="暂停时长";pause.TabStop=false;
            pause.Paint+=delegate(object s,PaintEventArgs e){Draw(e.Graphics,Point.Empty,paused?resume:stop);};
            pause.Click+=delegate{calls++;paused=true;pause.AccessibleName="开启时长";Invalidate(true);};
            Controls.Add(pause);
        }
        async Task Run(Form desktop)
        {
            Target=Handle;
            var library=Games.DefaultGames();
            using(var canvas=new Bitmap(1200,750))
            using(var d=Graphics.FromImage(canvas))
            using(var f=new Font("Microsoft YaHei UI",14f,FontStyle.Bold,GraphicsUnit.Pixel))
            {
                d.Clear(Color.FromArgb(20,20,20));
                d.TextRenderingHint=System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
                string[] labels={"杀手暗杀世界","极限竞速:地平线5","彩虹六号:围攻 X","GTA5","三角洲行动国服","绝地求生","Apex 英雄","Valorant"};
                for(int i=0;i<labels.Length;i++)
                {
                    d.DrawString(labels[i],f,Brushes.LightGray,61,300+i*58);
                    d.DrawString(i==0?"全区服":"中国港服",f,Brushes.Gray,86,320+i*58);
                }
                var deadline=new StartDeadline(DateTime.UtcNow);
                int[] rows={0,1,3,4,2,6};
                string[] keys={"HITMAN3","ForzaHorizon5","GTA5_Enhanced","DeltaForceClient-Win64-Shipping","RainbowSix","r5apex_dx12"};
                for(int i=0;i<keys.Length;i++)
                {
                    int y=GameText.Row(canvas,library,keys[i],deadline);
                    Console.WriteLine(keys[i]+" matched row "+y);
                    Check("Full sidebar "+keys[i],Math.Abs(y-(310+rows[i]*58))<=8);
                }
                Check("No approximate name fallback",GameText.Row(canvas,library,"unknown-title",deadline)==0);
            }
            var options=Games.DefaultGames();
            var listed=new Catalog.Entry{Name="SampleRacer",Title="Sample Racer",Source="Steam"};
            listed.Paths.Add(@"C:\Games\SampleRacer.exe");options.Library.Items.Add(listed.Name,listed);
            using(var form=new GameSettings(options))
            {
                var list=form.Controls.OfType<ListBox>().Single();
                Check("Settings include detected games",list.Items.Count==10 &&
                    list.GetItemText(list.Items[0]).Contains("Sample Racer"));
                form.Controls.OfType<CheckBox>().Single(b=>b.Text.StartsWith("智能识别")).Checked=false;
                Check("Settings preserve manual list",list.Items.Count==9 && options.Smart && options.Count==10);
            }
            var profile=new Profile();
            var screen=new Background();
            var clock=Stopwatch.StartNew();
            Check("Normal input desktop",Client.Interactive());
            Check("Cannot accept stale frames",!Background.FreshEnough(600,0)&&!Background.FreshEnough(1,2));
            Check("Button geometry",Accessible.Geometry("暂停时长",true,false,Reading.TimeBox,Reading.TimeBox));
            Check("Reject resume and disabled buttons",!Accessible.Geometry("开启时长",true,false,Reading.TimeBox,Reading.TimeBox)
                && !Accessible.Geometry("暂停时长",false,false,Reading.TimeBox,Reading.TimeBox));
            Check("Wrong region rejected",!Accessible.Geometry("暂停时长",true,false,Reading.TimeBox,Reading.GameBox));
            using(var cover=new Cover{FormBorderStyle=FormBorderStyle.None,ShowInTaskbar=false,StartPosition=FormStartPosition.Manual,
                Bounds=Bounds,Opacity=.04,BackColor=Color.Black})
            {
                cover.Show(this);
                await Task.Delay(150);
                Client c=Client.ForPreview();
                Check("Fixture identity",c!=null && c.Handle==Target && !c.Exposed);
                Check("Never mask a non-minimized client",Client.QuietWindow.Open(Target)==null && !Client.IsQuiet(Target));
                Reading frame=await Task.Run(()=>c.Offscreen());
                Label g,t;profile.Identify(frame,out g,out t);
                Console.WriteLine("covered game="+g+" time="+t);
                Check("Read an obscured timer and Pause",g==Label.Active && t==Label.Active);
                Check("Reject another client",!c.Original("other"));
                var btn=await Task.Run(()=>Accessible.Find(Target,c.PauseRect));
                Check("Find a single named background button",btn!=null);
                var refusal=await Task.Run(()=>Accessible.Invoke(btn,c.PauseRect,()=>false));
                Check("Veto on late game restart",refusal==Delivery.Deferred && calls==0);
                var x=new GameExit();
                x.View(0,c.Session,frame.Title,g,t,true,false);
                x.Sample(100,"Arena",5);x.Sample(2200,"Arena",5);
                for(int ms=3000;ms<=8000;ms+=1000)x.Sample(ms,"",5);
                x.View(8000,c.Session,frame.Title,g,t,true,false);
                Check("Ready for exit pause",x.View(8500,c.Session,frame.Title,g,t,true,false)==ExitAction.Pause);
                var demoGames=new Games();
                Reading current=null;
                for(int i=0;i<12;i++)
                {
                    current=screen.Read(c,clock.ElapsedMilliseconds,true,false);
                    await Task.Delay(85);
                    if(i>=4 && current!=null)break;
                }
                Check("Fresh covered frame available",current!=null && screen.FromBackground);
                Delivery result=await Task.Run(()=>c.TryExitPause(profile,x,demoGames,screen,clock.ElapsedMilliseconds));
                await Task.Delay(200);
                Check("Background invoke without input",result==Delivery.Sent && screen.Invoked && calls==1);
                var watch=new Watch();
                watch.VerifyExit(9000,c.Session,frame.Title);
                frame=await Task.Run(()=>c.Offscreen());profile.Identify(frame,out g,out t);
                Check("Read back stopped and resumed label",g==Label.Idle && t==Label.Idle);
                watch.Observe(9050,c.Session,frame.Title,g,t,true);
                Check("Confirmed once",watch.Observe(9450,c.Session,frame.Title,g,t,true)==Signal.Paused && calls==1);
                var stale=await Task.Run(()=>Accessible.Invoke(btn,c.PauseRect,()=>true));
                Check("Never toggle a changed label",stale==Delivery.Deferred && calls==1);
                screen.Clear();
                await PaintedButton(cover);
                cover.Close();
                // UI Automation can leave the simulated accelerator in the foreground.
                // Give it a separate, unowned test window before testing a silent restore.
                if(c.Foreground)
                {
                    desktop.Show();
                    desktop.Activate();
                    await Task.Delay(120);
                }
                c.MinimizeAgain();await Task.Delay(440);
                Check("Background scenario begins without focus",!c.Foreground);
                Check("No clicks on minimized surfaces",Client.ForPreview()==null && c.Minimized && calls==1);
                screen.Reveal(c,c.Session,10000);
                await Task.Delay(450);
                Check("Restore same window",screen.Restored && Client.ForPreview()!=null && !c.Minimized);
                Check("Invisible window rejects physical input",Client.IsQuiet(Target) && !c.Exposed &&
                    c.Read()==null && c.SendPause()==Delivery.Deferred);
                Check("Reject overlapping quiet operations",Client.QuietWindow.Open(Target)==null);
                c.Raise();
                Check("Silent operation cannot raise or lift",!c.Lift() && !c.Foreground && Client.IsQuiet(Target));
                Check("Restore does not click",calls==1);
                Check("No second dispatch on unsupported controls",Accessible.Invoke(null,c.PauseRect,()=>true)==Delivery.Deferred && calls==1);
                screen.Clear();
                Check("Cancelled pause minimizes before becoming opaque",c.Minimized && !Client.IsQuiet(Target));
                screen.Reveal(c,c.Session,20000);
                await Task.Delay(350);
                screen.Maintain(53000,false);
                Check("Timed out recovery is minimized and releases its mask",c.Minimized && !Client.IsQuiet(Target) &&
                    !screen.Recovering && !Client.QuietWindow.Owns(Target));
            }
            await StartScenario();
        }
        [STAThread]
        static int Main()
        {
            Application.EnableVisualStyles();
            using(var form=new WindowTests())
            using(var desktop=new Form {FormBorderStyle=FormBorderStyle.None,ShowInTaskbar=false,
                StartPosition=FormStartPosition.Manual,Bounds=new Rectangle(0,0,1,1),Opacity=.01})
            {
                var timeout=new Timer{Interval=48000};
                timeout.Tick+=delegate {Console.WriteLine("Window test timeout");form.Close();};
                timeout.Start();
                form.Shown+=async delegate {
                    try {await form.Run(desktop);Console.WriteLine("Passed "+count+" window tests.");passed=true;}
                    catch(Exception ex){Console.WriteLine(ex.ToString());}
                    finally{form.Close();}
                };
                Application.Run(form);timeout.Dispose();
            }
            return passed?0:1;
        }
    }
}
#endif
