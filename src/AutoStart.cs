using System;
using System.Drawing;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;

namespace PauseHelper
{
    internal sealed class StartResult
    {
        public string Key,Session,Message;
        public Client Source;
        public Patch Title;
        public Client.QuietWindow Quiet;
        public bool Sent,Notice;
        public long RequestMs;
        public void Release()
        {
            if(Quiet!=null)Quiet.Dispose();
            Quiet=null;
        }
    }

    internal sealed class StartWork
    {
        readonly Games games;
        readonly GameProcess game;
        internal readonly StartDeadline Deadline;
        readonly StartResult result;
        readonly Func<bool> stillRunning;
        volatile bool cancelled;
        public volatile string Step;
        internal StartWork(Games settings,GameProcess process,Func<bool> live)
        {
            games=settings;game=process;stillRunning=live;
            Deadline=new StartDeadline(process.Born);
            result=new StartResult{Key=game.Key};
            Step="正在核对雷神窗口";
        }
        internal void Cancel(){cancelled=true;}
        bool Valid()
        {
            return !cancelled && Deadline.InTime && Client.Interactive() && stillRunning() &&
                !cancelled && Deadline.InTime;
        }
        StartResult Stop(string text,bool notify)
        {
            result.Message=text;result.Notice=notify;return result;
        }
        internal StartResult Run()
        {
            try{return Execute();}
            catch{return Stop("未能核对雷神窗口，请手动确认加速状态。",true);}
            finally{if(!result.Sent || cancelled)result.Release();}
        }
        StartResult Execute()
        {
            bool triedOpen=false,navigated=false;
            IntPtr hwnd=IntPtr.Zero;
            Task<StartHints> hints=null;
            double hintsAt=0;
            string reason="没有找到已登录的雷神窗口";
            var key=game.Key;
            while(!cancelled && Deadline.InTime)
            {
                if(!Valid())return Stop("进程退出、出现其他游戏或未能核实进程，已取消。",false);
                IntPtr now=Client.StartHandle();
                if(hwnd!=IntPtr.Zero && now!=hwnd)return Stop("雷神窗口已变化，本次未自动加速。",true);
                if(now==IntPtr.Zero)
                {
                    if(!triedOpen)
                    {
                        triedOpen=true;
                        if(Client.LaunchInstalled(Valid))Step="正在等待雷神启动";
                    }
                    Thread.Sleep(90);continue;
                }
                hwnd=now;
                if(result.Quiet==null && Client.NeedsQuiet(hwnd))
                {
                    result.Quiet=Client.QuietWindow.Open(hwnd);
                    if(result.Quiet==null)
                    {reason="无法在后台读取雷神，已保留窗口状态";Thread.Sleep(180);continue;}
                    Thread.Sleep(165);continue;
                }
                Client c=Client.ForPreview();
                if(c==null || c.Handle!=hwnd || Client.Busy){Thread.Sleep(70);continue;}
                if(result.Quiet!=null && !Client.IsQuiet(hwnd))return Stop("雷神窗口状态已变化，已取消自动加速。",true);
                if(result.Session!=null && result.Session!=c.Session)return Stop("雷神窗口或尺寸已变化。",true);
                result.Session=c.Session;
                if(hints==null || (hints.IsCompleted && Deadline.Age-hintsAt>650))
                {
                    hints=Task.Run(()=>StartHints.Inspect(c,games,key));
                    hintsAt=Deadline.Age;
                }
                using(var first=StartSurface.Capture(c))
                {
                    if(first==null || first.Time==Label.Unknown)
                    {reason="无法确认雷神时长按钮";Thread.Sleep(105);continue;}
                    if(first.Game==Label.Active || first.Time==Label.Active)
                        return Stop("雷神正在加速或时长已开启，保留原状态。",false);
                    Step="正在匹配 "+games.Target(key);
                    bool correct=first.Game==Label.Idle && GameText.Heading(first.Image,games,key,Deadline);
                    var hint=hints.IsCompleted && hints.Status==TaskStatus.RanToCompletion?hints.Result:null;
                    if(hint!=null && (!c.Same(hint.Source) || Deadline.Age-hintsAt>900))hint=null;
                    if(!correct && first.Game==Label.Idle && hint!=null && hint.CorrectPage)
                    {
                        // Re-read accessibility on the same window before relying on it.
                        string label=Accessible.Heading(c);
                        correct=label!=null && games.TargetMatches(key,label);
                    }
                    int row=0;
                    if(!correct)
                    {
                        reason=navigated?"未能确认目标游戏详情页":"请把对应游戏加入雷神左侧「我的加速」";
                        if(navigated){Thread.Sleep(95);continue;}
                        row=GameText.Row(first.Image,games,key,Deadline);
                        if(row<0 || (hint!=null && (hint.Row<0 || (row>0 && hint.Row>0 && Math.Abs(row-hint.Row)>8))))
                            return Stop("雷神列表中有多个可能匹配的项目，已跳过。",true);
                        if(row==0 && hint!=null && hint.Row>0)row=hint.Row;
                        if(row<=0){Thread.Sleep(120);continue;}
                    }
                    if(!Deadline.InTime)break;
                    Thread.Sleep(65);
                    using(var second=StartSurface.Capture(c))
                    {
                        if(second==null || !second.Matches(first,row) || !c.CurrentLayout){Thread.Sleep(65);continue;}
                        var fresh=Stopwatch.StartNew();
                        Func<bool> ready=()=>fresh.ElapsedMilliseconds<360 && c.CurrentLayout && !Client.Busy &&
                            Valid() && fresh.ElapsedMilliseconds<360;
                        Delivery sent=Delivery.Deferred;
                        if(correct && hint!=null && !c.Protected)sent=hint.TryInvoke(c,ready);
                        if(sent==Delivery.Deferred)
                            sent=c.SendToClient(correct?new Point(358,406):new Point(94,row),ready);
                        if(sent==Delivery.Blocked)return Stop("雷神未接受完整操作，已停止重试。请核对客户端。",true);
                        if(sent!=Delivery.Sent){Thread.Sleep(60);continue;}
                        if(correct)
                        {
                            result.Sent=true;result.RequestMs=(long)Deadline.Age;
                            result.Title=second.Reading.Title;result.Source=c;
                            result.Message=games.Target(key)+" · 已请求加速，正在核对。";
                            return result;
                        }
                        navigated=true;hints=null;Step="正在确认目标游戏详情页";
                    }
                }
                Thread.Sleep(160);
            }
            return Stop(cancelled?"本次自动加速已取消。":"5 秒内未发出加速请求。"+reason+"。",!cancelled);
        }
    }

    internal sealed class StartMonitor
    {
        readonly StartGate gate=new StartGate(DateTime.UtcNow);
        readonly Action<string,bool,bool> notify;
        Task<StartResult> job;
        StartWork attempt;
        StartResult verifying;
        long checkUntil,next,absentSince=-1,nextCheck;
        bool statusReported,reopened;
        bool reported;
        public bool Busy {get{return job!=null || verifying!=null;}}
        public string Step {get{return verifying!=null?(absentSince>=0?"游戏已退出，正在核对延迟建立的加速":"已请求加速，正在核对计时器"):attempt==null?"":attempt.Step;}}
        public StartMonitor(Action<string,bool,bool> message){notify=message;}
        public void Cancel()
        {
            gate.Reset(DateTime.UtcNow);
            AbandonJob();EndVerification();
        }
        void AbandonJob()
        {
            if(attempt!=null)attempt.Cancel();
            if(job!=null)job.ContinueWith(t=>{if(t.Status==TaskStatus.RanToCompletion)t.Result.Release();});
            job=null;attempt=null;
        }
        void EndVerification()
        {
            if(verifying!=null)verifying.Release();
            verifying=null;
        }
        public void Poll(long now,Games games,Client c,Reading view,Watch watch,GameExit exit,bool block)
        {
            if(job!=null)
            {
                if(!job.IsCompleted)
                {
                    if(!reported && !attempt.Deadline.InTime)
                    {
                        reported=true;attempt.Cancel();
                        notify("5 秒内未确认操作，已停止发送新请求。请核对雷神。",true,true);
                    }
                    if(reported && attempt.Deadline.Age>8000)
                    {
                        AbandonJob();
                    }
                    return;
                }
                var result=job.Result;
                job=null;attempt=null;
                if(result.Sent)BeginVerification(result,now);
                if(!reported || result.Sent)notify(result.Message,result.Notice,result.Notice);
            }
            if(verifying!=null)
            {
                var session=c==null?null:c.Session;
                bool confirmed=watch.Armed && session==verifying.Session && view!=null &&
                    verifying.Title.Match(view.Title)>=.83 && view.Game.Timer() && watch.SameGame(view.Title);
                if(now>checkUntil || (session!=null && session!=verifying.Session) || watch.Verifying ||
                    watch.Waiting || exit.Conflict || exit.Counting)
                {
                    if(!watch.Verifying && !exit.Counting && !watch.Waiting)
                        notify("未确认原游戏的加速状态，请核对雷神和时长。",true,true);
                    EndVerification();return;
                }
                if(now>=nextCheck || confirmed)
                {
                    nextCheck=now+420;
                    var running=games.Running();
                    if(!String.IsNullOrEmpty(running) && !Games.SameFamily(verifying.Key,running))
                    {
                        notify("检测到其他游戏，已取消本次启动核对。",true,false);
                        EndVerification();return;
                    }
                    if(running!="")absentSince=-1;
                    else if(absentSince<0)absentSince=now;
                    // A minimize between the automatic request and the first
                    // confirmed timer must not silently lose exit monitoring.
                    var original=verifying.Source;
                    if(games.Enabled && !block && !reopened && c==null && original!=null &&
                        running!=null && now>=checkUntil-28800 && !Client.Busy &&
                        original.Original(verifying.Session) && original.Minimized)
                    {
                        reopened=true;
                        if(verifying.Quiet==null)verifying.Quiet=Client.QuietWindow.Open(original.Handle);
                        else verifying.Quiet.Reopen();
                    }
                }
                if(confirmed)
                {
                    if(games.Enabled)exit.ConfirmStart(c.Session,view.Title,verifying.Key);
                    string name=games.Target(verifying.Key);
                    if(games.Enabled && exit.AdoptExit(now,absentSince,games.Seconds,verifying.Key))
                        notify(name+" 已提前退出，确认加速后将按退出时间暂停。",false,true);
                    else notify(name+" 已在加速 · 启动后 "+(verifying.RequestMs/1000.0).ToString("0.00")+" 秒发出请求。",false,false);
                    EndVerification();
                }
                else if(now>=checkUntil-20000 && !statusReported)
                {
                    statusReported=true;
                    notify("雷神连接较慢，仍在核对计时器。不会再次发起加速。",false,false);
                }
                return;
            }
            if(!games.AutoStart || now<next)return;
            next=now+220;
            var p=gate.Accept(games,GameProcess.Snapshot(games),DateTime.UtcNow,block ||
                watch.Armed || watch.Waiting || watch.Verifying || exit.Tracked || exit.Counting || !Client.Interactive());
            if(p==null)return;
            var options=games.Copy();
            var work=new StartWork(options,p,()=>p.Alone(options));reported=false;
            attempt=work;
            job=Task.Run(()=>work.Run());
        }
        internal void BeginVerification(StartResult result,long now)
        {
            verifying=result;checkUntil=now+30000;
            nextCheck=now;absentSince=-1;statusReported=reopened=false;
        }
    }
}
