using System;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PauseHelper
{
    internal sealed class App : Dashboard
    {
        private readonly Stopwatch clock=Stopwatch.StartNew();
        private readonly Watch watch=new Watch();
        private readonly GameExit exit=new GameExit();
        private readonly Background background=new Background();
        private readonly StartMonitor launch;
        private Client stopClient;
        private Task<Catalog> scanning;
        private Task<string> heading;
        private string expectedGame,headingSession;
        private Patch headingPage;
        private long nextHeading;
        private bool mismatch;
        private Games scanFor;
        private long nextCatalog,unreadableSince=-1,stopPressed=-1;
        private Games games;
        private Client exitClient;
        private long nextGamePoll;
        private GameSettings editor;
        private bool exitScanFailed;
        private ToolStripItem cancelItem;
        private readonly System.Windows.Forms.Timer tick=new System.Windows.Forms.Timer();
        private readonly NotifyIcon tray=new NotifyIcon();
        private readonly Profile profile=new Profile();
        private readonly EventWaitHandle showRequest;
        private readonly ContextMenuStrip menu=new ContextMenuStrip();
        private bool readyNotice,initialTray;
        private string lastDisplaySession;
        private long lastDisplayAt=-4000;
        private string status;
        private readonly bool diagnostics=Array.IndexOf(Environment.GetCommandLineArgs(),"--diagnose")>=0;
        private long lastReport=-5000;
        private int records;
        private string reportPath;
        private void Report(string eventName)
        {
            if(!diagnostics || records>=1800)return;
            try
            {
                if(reportPath==null)
                {
                    using(var me=Process.GetCurrentProcess())
                        reportPath=System.IO.Path.Combine(System.IO.Path.GetDirectoryName(Games.FileName),"diagnostic-3.9-"+me.Id+".txt");
                }
                System.IO.File.AppendAllText(reportPath,DateTime.Now.ToString("HH:mm:ss.fff")+" "+eventName+Environment.NewLine);
                records++;
            }
            catch{}
        }
        public App(bool trayOnly,EventWaitHandle request)
        {
            showRequest=request;
            initialTray=trayOnly;
            launch=new StartMonitor(Info);
            automatic.Checked=true;
#if LOCAL_WINDOW_TEST
            games=new Games {Enabled=false,AutoStart=false,Smart=false};
#else
            try {games=Games.Load(Games.FileName);}
            catch {games=Games.DefaultGames();games.Enabled=games.AutoStart=false;history.Text="游戏配置读取失败，请在管理游戏中重新保存。";}
#endif
            startMode.Checked=games.AutoStart;
            startMode.Click+=delegate {
                games.AutoStart=startMode.Checked;launch.Cancel();UpdateMode();
                try{
                    games.Save(Games.FileName);
                    Info(games.AutoStart?"已开启。下次启动名单中的游戏时自动请求加速。":"已关闭启动游戏时自动加速，退出暂停设置不变。",false,false);
                }catch{Info("无法保存。更改仅在本次运行生效。",true,false);}
            };
            exitMode.Checked=games.Enabled;
            UpdateMode();
            tray.Icon=SystemIcons.Information;
            menu.Items.Add("打开停表助手",null,delegate {RestoreDashboard();});
            var hideItem=menu.Items.Add("隐藏到托盘",null,delegate {if(editor==null)Hide();});
            menu.Opening+=delegate {hideItem.Enabled=editor==null && Visible;};
            menu.Items.Add("管理游戏",null,delegate {RestoreDashboard();EditGames();});
            cancelItem=menu.Items.Add("取消本次退出倒计时",null,delegate {CancelExit();});
            cancelItem.Enabled=false;
            manage.Click+=delegate {EditGames();};
            cancelExit.Click+=delegate {CancelExit();};
            exitMode.Click+=delegate {
                if(exitMode.Checked && games.Count==0 && !games.Smart)
                {
                    exitMode.Checked=false;
                    Info("请先在管理游戏中添加游戏主程序。",true,false);
                    return;
                }
                games.Enabled=exitMode.Checked;
                ResetExit();UpdateMode();
                if(!watch.Verifying && !watch.Waiting)background.Clear();
                try {games.Save(Games.FileName);Info(games.Enabled?"已启用退出游戏后自动暂停。":"已关闭游戏退出检测。停止加速选项独立生效。",false,false);}
                catch {Info("更改仅在本次生效，无法保存游戏设置。",true,false);}
            };
            menu.Items.Add("退出停表助手",null,delegate {Close();});
            tray.ContextMenuStrip=menu;
            tray.Visible=true;
            tray.MouseClick+=delegate(object sender,MouseEventArgs e) {
                if(e.Button==MouseButtons.Left)RestoreDashboard();
            };
            RefreshLogin();
            login.Click+=delegate {
                try
                {
                    LoginLink.Set(login.Checked);
                    Info(login.Checked?"已设置登录后在系统托盘启动。":"已关闭登录自启动。当前助手仍会运行。",false,false);
                }
                catch(Exception ex) {Info("无法更新登录启动项。"+ex.Message,true,false);}
                RefreshLogin();
            };
            automatic.Click+=delegate {
                if(!watch.Verifying)ResetWatch();
                UpdateMode();
                Info(automatic.Checked?"已启用停止加速后自动暂停。":"手动停止加速时只提醒。退出游戏选项独立生效。",false,false);
            };
            tick.Interval=80;
            tick.Tick+=delegate {
                if(showRequest.WaitOne(0))RestoreDashboard();
                if(editor!=null)return;
                try {Poll(clock.ElapsedMilliseconds);}
                catch
                {
                    bool alert=watch.Waiting || watch.Verifying || automatic.Checked || exitMode.Checked;
                    Disable(); Display(Label.Unknown,Label.Unknown);
                    Status("读取失败，请检查雷神窗口。");
                    Info("已回到只提醒模式。请手动核对雷神的时长状态。",true,alert);
                    tick.Interval=1000;
                }
            };
            FormClosed+=delegate { launch.Cancel();tick.Stop();background.Clear();tick.Dispose();tray.Visible=false;tray.Dispose();menu.Dispose(); };
            tick.Start();
        }
        // On logon the form owns the message loop but starts out of the taskbar.
        protected override void SetVisibleCore(bool value)
        {
            if(initialTray && value)
            {
                initialTray=false;
                if(!IsHandleCreated)CreateHandle();
                base.SetVisibleCore(false);
                return;
            }
            base.SetVisibleCore(value);
        }
        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr window);
        [DllImport("user32.dll")]
        private static extern bool IsIconic(IntPtr window);
        [DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr window,int mode);
        private const int SW_RESTORE=9;
        private static void Reveal(Form form)
        {
            // A hidden HWND can still be iconic. Show the form first, then check
            // both native flags. SW_RESTORE also preserves a maximized placement.
            if(!form.Visible)form.Show();
            if(IsIconic(form.Handle) || !IsWindowVisible(form.Handle))
                ShowWindow(form.Handle,SW_RESTORE);
            EnsureReachable(form);
        }
        private void RestoreDashboard()
        {
            if(IsDisposed || Disposing)return;
            initialTray=false;
            Reveal(this);
            if(editor!=null)
            {
                if(editor.Visible && !editor.Disposing)
                {
                    Reveal(editor);
                    editor.Activate();
                }
                return;
            }
            Activate();
            RefreshLogin();
        }
        private void RefreshLogin()
        {
            try {login.Checked=LoginLink.Enabled();login.Enabled=true;}
            catch {login.Enabled=false;Info("启动项不可用。自动暂停仍可独立工作。",true,false);}
        }
        private void ResetWatch()
        {
            watch.Reset();
            background.Clear();stopClient=null;unreadableSince=stopPressed=-1;
            tick.Interval=160;
        }
        private void UpdateMode()
        {
            readyNotice=false;
            bool pause=automatic.Checked||exitMode.Checked;
            bool active=pause||startMode.Checked;
            mode.Text=startMode.Checked?(pause?"自动启停":"自动加速"):pause?"自动暂停":"只提醒";
            mode.BackColor=active?warn:accent;
            tray.Text="停表助手 3.9.1 · "+mode.Text;status=null;
        }
        private void Disable() { launch.Cancel();automatic.Checked=exitMode.Checked=startMode.Checked=false;ResetExit();ResetWatch();UpdateMode(); }
        private void Status(string s)
        {
            if(status==s)return;
            status=s;summary.Text=s;
            string msg="停表助手 3.9.1 · "+mode.Text+" | "+s;
            tray.Text=msg.Substring(0,Math.Min(msg.Length,62));
        }
        private void Info(string s,bool caution,bool bubble)
        {
            history.ForeColor=caution?warn:muted;
            history.Text=DateTime.Now.ToString("HH:mm:ss")+"   "+s;
            if(bubble)tray.ShowBalloonTip(8000,"停表助手",s,caution?ToolTipIcon.Warning:ToolTipIcon.Info);
        }
        private void Respond(Signal s,Client c)
        {
            if(s!=Signal.None)Report("watch "+s);
            if(s==Signal.Missed && exitMode.Checked && exit.Tracked)return;
            bool stopped=background.Stopped;
            if(s!=Signal.None && s!=Signal.CheckAgain && s!=Signal.Missed)
            {
                background.Clear();stopClient=null;unreadableSince=stopPressed=-1;
            }
            if(s!=Signal.None && s!=Signal.Missed && s!=Signal.Remind)ResetExit();
            switch(s)
            {
                case Signal.CheckAgain:
                    var result=automatic.Checked && c!=null ? c.TryPause(profile,watch,background,clock.ElapsedMilliseconds):Delivery.Deferred;
                    if(result==Delivery.Deferred) {watch.Deferred();break;}
                    if(result==Delivery.Blocked)
                    {
                        Disable();
                        Info("系统未能发出完整点击。已关闭自动模式，请手动核对时长。",true,true);
                    }
                    else Info(background.BackgroundSent?"已在后台请求暂停，正在核对时长。":"已点击一次，正在等右上角变为「开启时长」。",false,false);
                    break;
                case Signal.Remind:Info("已停止加速，请手动点击右上角的「暂停时长」。",true,true);break;
                case Signal.Missed:Info("时长可能仍在消耗。未看到此前加速过程，请手动暂停。",true,true);break;
                case Signal.Paused:Info("已确认暂停 · 右上角已显示「开启时长」。",false,true);break;
                case Signal.Restarted:Info("已重新加速，撤销本次等待。",false,false);break;
                case Signal.Changed:Info("游戏或客户端已切换。请核对当前时长。",true,false);break;
                case Signal.Lost:Info("长时间无法确认停止状态。请手动暂停时长。",true,true);break;
                case Signal.Failed:
                    Disable();Info(stopped?"加速已停止，时长暂停未确认。已关闭自动模式，请立即核对雷神右上角。":
                        "点击后未确认暂停。已关闭自动模式，请核对时长或弹窗，不会重试。",true,true);break;
            }
            if(s!=Signal.None && s!=Signal.CheckAgain)readyNotice=false;
        }

        private void ResetExit()
        {
            expectedGame=headingSession=null;headingPage=null;mismatch=false;nextHeading=0;
            exit.Reset();exitClient=null;nextGamePoll=0;exitScanFailed=false;
            cancelExit.Visible=false;cancelItem.Enabled=false;
        }
        private void CancelExit()
        {
            if(!exit.Counting)return;
            ResetExit();background.Clear();
            Info("已取消本次游戏退出倒计时。请留意时长是否仍在消耗。",true,false);
        }
        private void EditGames()
        {
            if(editor!=null)return;
            if(watch.Verifying || watch.Waiting || exit.Counting || launch.Busy)
            {Info("正在核对雷神状态，请稍后管理游戏。",false,false);return;}
            try
            {
                using(var form=new GameSettings(games))
                {
                    editor=form;
                    if(form.ShowDialog(this)==DialogResult.OK)
                    {
                        games=form.Result;exitMode.Checked=games.Enabled;
                        ResetExit();UpdateMode();
                        nextCatalog=0;
                        Info("已保存 "+games.Count+" 个游戏进程。请回到雷神游戏详情页。",false,false);
                    }
                }
            }
            finally {launch.Cancel();editor=null;}
        }
        private void MatchPage(long now,Client client)
        {
            if(!games.Smart || !exit.Anchored)return;
            if(heading!=null && heading.IsCompleted)
            {
                if(exit.SameGame(headingSession,headingPage))
                    expectedGame=games.IdentifyTitle(heading.Result);
                heading=null;
            }
            if(heading==null && client!=null && client.Session==exit.ClientId && expectedGame==null &&
                now>=nextHeading && !exit.Counting && !exit.Tracked)
            {
                headingSession=client.Session;headingPage=exit.Page;nextHeading=now+45000;
                heading=Task.Run<string>(delegate{try{return Accessible.Heading(client);}catch{return null;}});
            }
        }
        private void ExitPoll(long now,Client client,Reading frame,Label game,Label time)
        {
            if(!exitMode.Checked || !games.Enabled)
            {
                exitState.Text="已关闭 · 可随时重新启用";return;
            }
            if(watch.Verifying)
            {
                exitState.Text="已发出暂停操作，等待雷神确认。";return;
            }
            MatchPage(now,client);
            if(exit.Anchored && now>=nextGamePoll)
            {
                nextGamePoll=now+800;
                var running=games.Running();exitScanFailed=running==null;
                string candidate=String.IsNullOrEmpty(running)?exit.Name:running;
                mismatch=expectedGame!=null && candidate!=null && candidate!=Games.Several && !Games.SameFamily(expectedGame,candidate);
                if(mismatch)running=Games.Several;
                var action=exit.Sample(now,running,games.Seconds);
                if(action!=ExitAction.None)Report("exit "+action);
                if(action==ExitAction.Countdown)
                    Info(games.Title(exit.Name)+" 已退出，"+games.Seconds+" 秒后检查时长。可在托盘菜单取消。",false,true);
                if(action==ExitAction.Started)
                    Info("正在监测 "+games.Title(exit.Name)+"，退出后将等待 "+games.Seconds+" 秒。",false,false);
                if(action==ExitAction.Restarted)Info("游戏已重新启动，取消本次倒计时。",false,false);
                if(action==ExitAction.Conflict)Info(mismatch?"运行的游戏与雷神标题不符，已跳过自动暂停。":"检测到多个游戏或游戏切换，已取消退出暂停。",true,false);
            }
            var e=exit.View(now,client==null?null:client.Session,frame==null?null:frame.Title,
                game,time,watch.Armed,Client.Busy);
            if(exit.Anchored && client!=null && client.Session==exit.ClientId)exitClient=client;
            if((e==ExitAction.Reveal || (exit.Counting && exit.Left(now)==0 && frame==null && !background.Recovering)) &&
                exitClient!=null && !exitScanFailed && games.Running()=="")
                background.Reveal(exitClient,exit.ClientId,now);
            if(!exit.Counting && !watch.Waiting && !watch.Verifying && background.Recovering && stopPressed<0)
                background.Clear();
            if(e==ExitAction.Expired)Info("未能核实雷神原游戏页面，请手动检查时长。",true,true);
            if(e==ExitAction.Switched)Info("检测到游戏页面或雷神窗口变化，跳过本次退出暂停。",true,false);
            if(!exit.Anchored){expectedGame=headingSession=null;headingPage=null;nextHeading=0;mismatch=false;}
            if(e==ExitAction.Pause && client!=null)
            {
                if(expectedGame!=null && !Games.SameFamily(expectedGame,exit.Name)){ResetExit();background.Clear();Info("游戏与雷神标题不符，已跳过。",true,true);return;}
                var sent=client.TryExitPause(profile,exit,games,background,clock.ElapsedMilliseconds);
                Report("pause "+sent+" via "+(background.Directed?"window":background.Invoked?"control":"visible"));
                if(sent==Delivery.Sent)
                {
                    watch.VerifyExit(now,exit.ClientId,exit.Page);
                    ResetExit(); Info(background.BackgroundSent?"游戏已退出，已在后台请求暂停，正在核对。":"游戏已退出。已点击一次「暂停时长」，正在核对。",false,false);
                }
                else if(sent==Delivery.Blocked)
                {
                    Disable();Info("系统未能发出完整点击。请手动核对时长。",true,true);return;
                }
                else nextGamePoll=0;
            }
            bool pending=exit.Counting;
            cancelExit.Visible=pending;cancelItem.Enabled=pending;
            exitState.ForeColor=exit.Tracked?accent:muted;
            if(watch.Verifying)exitState.Text="已发出暂停操作，等待雷神确认。";
            else if(mismatch)exitState.Text="进程与雷神游戏标题不符 · 跳过自动暂停";
            else if(exit.Conflict)exitState.Text="多个游戏或游戏切换 · 跳过本次自动暂停";
            else if(exitScanFailed && exit.Anchored)exitState.Text="进程状态暂不可用，暂停倒计时。";
            else if(pending)exitState.Text=games.Title(exit.Name)+" 已退出 · "+(exit.Left(now)>0?"剩余 "+exit.Left(now)+" 秒":"等待雷神页面");
            else if(exit.Tracked)exitState.Text="正在监测 "+games.Title(exit.Name)+" · 退出后等待 "+games.Seconds+" 秒";
            else if(exit.Name!=null)exitState.Text="正在确认 "+games.Title(exit.Name)+" 已启动";
            else if(expectedGame!=null)exitState.Text="雷神页面已匹配 · 等待 "+games.Title(expectedGame)+" 启动";
            else exitState.Text="监测 "+games.Count+" 个进程 · 等待 "+games.Seconds+" 秒 · "+(exit.Anchored?"等待游戏启动":"等待开始加速");
        }
        private void RefreshGames(long now)
        {
            if(scanning!=null && scanning.IsCompleted && !exit.Tracked && !exit.Counting && !watch.Verifying)
            {
                if(scanFor==games && scanning.Status==TaskStatus.RanToCompletion)
                    games.Library=scanning.Result;
                else if(scanning.IsFaulted && scanFor==games)
                    Info("游戏库扫描失败，仍会使用原有名单。",true,false);
                scanning=null;
            }
            if(games.Smart && scanning==null && now>=nextCatalog && !exit.Tracked && !watch.Verifying)
            {
                scanFor=games;nextCatalog=now+900000;
                scanning=Task.Run(()=>Catalog.Scan());
            }
            library.Text=!games.Smart?"智能识别已关闭，使用手动和预设名单":scanning!=null?"正在检查本机游戏库…":
                "本机识别到 "+games.Library.Items.Count+" 个游戏进程"+(games.Library.Errors==0?"":" · 部分目录无法访问");
        }
        private void CheckBackground(long now,Client c,Reading frame,bool verifyingBeforeRead)
        {
            if(watch.Armed && c!=null && frame!=null)
            {
                stopClient=c;
                if(c.OverStop() && Client.MouseDown)stopPressed=now;
            }
            if(stopPressed>=0 && now-stopPressed>3500)stopPressed=-1;
            if(frame==null)
            {
                if(unreadableSince<0)unreadableSince=now;
                if(automatic.Checked && (watch.Waiting || (watch.Armed && stopPressed>=0)) &&
                    stopClient!=null && now-unreadableSince>=500 && (c==null || c.Session==stopClient.Session))
                    background.Reveal(stopClient,stopClient.Session,now);
            }
            else unreadableSince=-1;
            if(verifyingBeforeRead && watch.Verifying && background.ExitSent)
            {
                bool stopped=background.Stopped;
                var retry=background.VerifyExitPause(clock.ElapsedMilliseconds,c,frame,watch);
                if(!stopped && background.Stopped)Report("acceleration stopped, checking membership");
                if(retry!=Delivery.Deferred)Report("verified fallback "+retry);
                if(retry==Delivery.Sent)Info("已确认雷神仍显示「暂停时长」，已补点一次，正在核对结果。",false,false);
                else if(retry==Delivery.Blocked)Info("系统未能完成暂停操作，请手动核对。",true,true);
            }
            if(watch.Verifying && !background.ExitSent && frame==null && stopClient!=null && now-unreadableSince>700 && (c==null || c.Session==stopClient.Session))
                background.Reveal(stopClient,stopClient.Session,now);
            // A verification pass can reopen the client later in this tick.
            if(background.Recovering)background.Maintain(clock.ElapsedMilliseconds,watch.Verifying);
        }
        private void Poll(long now)
        {
            RefreshGames(now);
            Client c=Client.Current() ?? Client.ForPreview();
            bool urgent=launch.Busy || watch.Waiting || watch.Verifying || exit.Counting || background.Recovering;
            var frame=background.Read(c,now,urgent,exit.Tracked);
            // Keep a recent label on screen between throttled background reads.
            // Never feed that display cache back into either state machine.
            bool betweenReads=frame==null && background.FromBackground && c!=null &&
                c.Session==lastDisplaySession && now-lastDisplayAt<2700 && !urgent;
            channel.Text=background.QuietUnavailable?"无法静默读取雷神，请检查时长":
                background.Restored || (c!=null && c.Protected)?"正在后台核对 · 保持雷神隐藏":
                background.Recovering?"正在核对雷神按钮":background.FromBackground?
                (frame!=null?"后台识别 · 雷神被遮挡":betweenReads?"后台监测 · 显示最近识别结果":"后台等待 · 暂时无法读取雷神"):
                (frame!=null?"正在识别雷神详情页":exit.Anchored?"后台监测 · 已记住当前页面":"等待雷神游戏详情页");
            Label game,time;
            profile.Identify(frame,out game,out time);
            if(diagnostics && now-lastReport>=800)
            {
                lastReport=now;
                Report((c==null?"hidden":background.FromBackground?"covered":"visible")+" game="+game+" time="+time+
                    " tracked="+exit.Tracked+" verifying="+watch.Verifying+" launching="+launch.Busy+
                    " latest="+background.LastCapture);
            }
            if(frame!=null && watch.Armed && game==Label.Unknown && time==Label.Active &&
                frame.Game.Red && c.OverStop()) game=Label.Active;
            if(frame!=null){lastDisplayAt=now;lastDisplaySession=c.Session;}
            if(!betweenReads)Display(game,time);
            // The exit countdown owns this session. A disconnect during the
            // countdown must not take the separate manual-stop route, discard
            // the tracked game, or bypass the remaining grace period.
            bool verifyingBeforeRead=watch.Verifying;
            var signal=watch.ObserveClient(now,c==null?null:c.Session,frame==null?null:frame.Title,
                game,time,automatic.Checked,Client.Busy,exit.Counting);
            Respond(signal,c);
            ExitPoll(now,c,frame,game,time);
            CheckBackground(now,c,frame,verifyingBeforeRead);
            launch.Poll(now,games,c,frame,watch,exit,!startMode.Checked || background.Recovering);
            startState.Text=launch.Busy?launch.Step:!startMode.Checked?"已关闭 · 可以手动开始加速":"等待新游戏 · 5 秒内匹配并请求加速，可能消耗会员时长";
            int period=launch.Busy?110:watch.Waiting||watch.Verifying?140:background.FromBackground?320:frame!=null?180:300;
            if(tick.Interval!=period)tick.Interval=period;
            if(launch.Busy)Status(launch.Step);
            else if(watch.Verifying)Status(background.Stopped?"加速已停止 · 正在确认时长是否已暂停。":
                "正在核对是否已停止加速，并确认右上角显示「开启时长」。");
            else if(exit.Counting)
            {
                int left=exit.Left(now);
                Status(left>0?"游戏已退出 · "+left+" 秒后自动检查时长。":"游戏已退出 · 正在复核雷神页面和进程。");
            }
            else if(frame==null)
            {
                if(exit.Tracked)Status("正在后台监测，退出后会自动核对时长。");
                else if(exit.Anchored)Status("已记录本次加速，正在后台等待游戏启动。");
                else if(betweenReads)Status("雷神窗口被遮挡，正在后台核对。");
                else if(watch.Waiting || watch.Armed)Status("暂时看不清，已保留进度。请尽快切回雷神详情页。");
                else if(c==null && Client.StartHandle()!=IntPtr.Zero)Status("雷神在后台 · 游戏启动后会自动核对。");
                else Status(c==null?"请打开雷神游戏详情页，保持默认大小。":"请让游戏名、加速按钮和时长按钮都可见。");
            }
            else if(watch.Waiting)
            {
                int ms=watch.Remaining(now);
                if(ms<0)Status("已检测到停止，正在重新核对时长按钮。");
                else if(ms==0)Status("正在等待鼠标松开与窗口稳定。");
                else Status("已停止加速 · "+(ms/1000.0).ToString("0.0")+" 秒后"+(automatic.Checked?"自动暂停。":"提醒手动暂停。"));
            }
            else if(watch.Armed)
            {
                Status("已就绪 · 正在跟踪本次加速，停止后将检查时长。");
                if(!readyNotice)
                {
                    readyNotice=true;
                    if(!startMode.Checked)Info("已识别加速计时器和「暂停时长」。当前模式为「"+mode.Text+"」。",false,false);
                }
            }
            else if(game==Label.Idle && time==Label.Idle)Status("界面显示时长已暂停。无需操作。");
            else if(game==Label.Idle && time==Label.Active)Status("未加速，时长可能仍在消耗。请检查右上角。");
            else if(game==Label.Active && time==Label.Active)Status("正在核对加速状态。");
            else if(game==Label.Unknown && time==Label.Active && c.OverStop())
                Status("请将鼠标移出计时按钮，等助手显示「已就绪」。");
            else Status("未识别全部按钮。请检查详情页和窗口缩放。");
        }
    }
    internal static class Program
    {
        [DllImport("user32.dll")]
        private static extern bool AllowSetForegroundWindow(int processId);
        private static void AllowExistingForeground()
        {
            // Only the same executable in this session can receive foreground permission.
            using(var me=Process.GetCurrentProcess())
            foreach(var other in Process.GetProcessesByName(me.ProcessName))
            using(other)
            {
                try
                {
                    if(other.Id!=me.Id && other.SessionId==me.SessionId &&
                        String.Equals(other.MainModule.FileName,Application.ExecutablePath,StringComparison.OrdinalIgnoreCase))
                        AllowSetForegroundWindow(other.Id);
                }
                catch(InvalidOperationException) {} // The process may have exited.
                catch(System.ComponentModel.Win32Exception) {} // Different privileges.
            }
        }
        private static void RequestDisplay(string eventName)
        {
            // The first process can still be initializing WinForms after taking the mutex.
            EventWaitHandle existing;
            for(int attempt=0;attempt<20;attempt++)
            {
                if(EventWaitHandle.TryOpenExisting(eventName,out existing))
                {
                    using(existing)
                    {
                        try {AllowExistingForeground();}
                        catch(InvalidOperationException) {} // The display request still matters.
                        existing.Set();
                    }
                    return;
                }
                Thread.Sleep(40);
            }
            MessageBox.Show("已有助手正在启动或运行。请稍后重试，或从托盘退出旧版。","停表助手");
        }
        [STAThread]
        public static void Main(string[] args)
        {
            if(args.Length>0 && args[0]=="--window-guard")
            {Client.QuietWindow.Guard(args);return;}
            if((args.Length==1 || args.Length==2) && args[0]=="--check-background")
            {
                var dir=System.IO.Path.GetDirectoryName(Games.FileName);
                System.IO.Directory.CreateDirectory(dir);
                var output=System.IO.Path.Combine(dir,"check-3.9-"+Process.GetCurrentProcess().Id+".txt");
                try{System.IO.File.WriteAllText(output,Client.QuietCheck(args.Length==2?args[1]:null));}catch{}
                return;
            }
            bool trayOnly=Array.Exists(args, item=>String.Equals(item,"--tray",StringComparison.OrdinalIgnoreCase));
            const string eventName=@"Local\PauseHelper3.Display.42f276775e";
            bool first;
            using(var mutex=new Mutex(true,@"Local\PauseHelper3.42f276775e",out first))
            {
                if(!first)
                {
                    if(!trayOnly)RequestDisplay(eventName);
                    return;
                }
                using(var request=new EventWaitHandle(false,EventResetMode.AutoReset,eventName))
                {
                    Application.EnableVisualStyles();
                    Application.SetCompatibleTextRenderingDefault(false);
                    try{Application.Run(new App(trayOnly,request));}
                    finally{Client.QuietWindow.CloseCurrent();}
                }
                GC.KeepAlive(mutex);
            }
        }
    }
}
