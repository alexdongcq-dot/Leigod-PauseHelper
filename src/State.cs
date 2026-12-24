namespace PauseHelper
{
    public enum Label { Unknown, Idle, Active }
    public enum Signal { None, Remind, CheckAgain, Paused, Lost, Failed, Restarted, Changed, Missed }
    public enum Delivery { Deferred, Sent, Blocked }

    // The accelerator and the membership clock can stop at different times.
    // Only a tracked exit can authorize one more request on the same page.
    internal sealed class PauseProof
    {
        readonly string session;
        readonly Patch title;
        readonly long sent;
        long first=-1,last=-1;
        Patch initialTimer;
        bool disarmed,stopped,wasCovered;
        public const int RetryLimit=12000;
        public PauseProof(string id,Reading original,long now)
        {
            session=id;title=original.Title;sent=now;
            Label a,t;new Profile().Identify(original,out a,out t);
            stopped=a==Label.Idle;
            disarmed=t!=Label.Active || a==Label.Unknown || title==null;
        }
        public bool Disarmed {get{return disarmed;}}
        public bool Stopped {get{return stopped;}}
        public bool CanExpose(long now)
        {
            return !disarmed && now-sent>=(stopped?6500:2400) && now-sent<=RetryLimit;
        }
        public bool Observe(long now,string id,Reading live,bool stillAbsent,bool busy,bool covered=false,bool silent=false)
        {
            if(disarmed)return false;
            if(!stillAbsent || now<sent || now-sent>RetryLimit || (id!=null && id!=session))
            {disarmed=true;return false;}
            if(id==null || live==null){first=-1;return false;}
            Label game,time;new Profile().Identify(live,out game,out time);
            // Notice a pause or a restart even during the settling interval,
            // while input is busy, or while the window is covered.
            if(time==Label.Idle || (stopped && game==Label.Active) ||
                (game!=Label.Unknown && (live.Title==null || live.Title.Match(title)<.83)))
            {disarmed=true;return false;}
            if(!stopped && game==Label.Idle){stopped=true;first=-1;}
            if(busy || now-sent<2400 || game==Label.Unknown || time!=Label.Active ||
                (covered && (stopped?live.Seconds==null:!silent)))
            {first=-1;return false;}
            if(first<0 || now-last>600 || now<last || covered!=wasCovered)
            {
                first=now;wasCovered=covered;
                initialTimer=stopped?live.Seconds:live.Game;
            }
            last=now;
            if(stopped)
            {
                // Allow a delayed normal pause to finish. A cached PrintWindow
                // image alone cannot authorize a second toggle under cover.
                if(now-first<1800 || now-sent<4500)return false;
                if(covered && !initialTimer.ChangedDigits(live.Seconds))return false;
            }
            else if(now-first<850 || now-sent<3000 || initialTimer.Match(live.Game)>=.99)return false;
            disarmed=true;return true;
        }
    }

    // A session belongs to one process, window and game. Foreground state and mouse
    // clicks are deliberately not part of its identity.
    public sealed class Watch
    {
        enum Stage { Ready, Pending, Verify }
        Stage stage;
        long lastActive, lastFrame, firstIdle, firstPaused, since, firstMiss;
        int hits;
        bool warned,exitVerification;
        Patch page;
        string session;
        public const int HoldMs=1200;
        public bool Waiting { get {return stage==Stage.Pending;} }
        public bool Verifying { get {return stage==Stage.Verify;} }
        public bool Armed { get {return stage==Stage.Ready && hits>=2;} }
        public int Remaining(long now) {return firstIdle<0 ? -1 : (int)System.Math.Max(0,HoldMs-(now-firstIdle));}
        public bool SameGame(Patch current) {return page!=null && current!=null && current.Match(page)>=.83;}
        public void VerifyExit(long now,string id,Patch title)
        {
            Reset();
            session=id;page=title;stage=Stage.Verify;lastFrame=since=now;exitVerification=true;
        }
        public void VerifyFallback(long now)
        {
            if(Verifying){since=lastFrame=now;firstPaused=-1;exitVerification=false;}
        }
        public Watch() {Reset();}
        public void Reset()
        {
            stage=Stage.Ready;lastActive=lastFrame=firstIdle=firstPaused=firstMiss=since=-1;
            hits=0;page=null;session=null;warned=exitVerification=false;
        }
        Signal End(Signal s) {Reset();warned=true;return s;}
        public void Deferred()
        {
            // No input has been issued. Require a fresh stable interval.
            if(Verifying) {stage=Stage.Pending;firstIdle=-1;}
        }
        public Signal ObserveClient(long now,string id,Patch title,Label game,Label time,bool auto,bool busy,bool counting)
        {
            if(!counting || Verifying)return Observe(now,id,title,game,time,auto,busy);
            Reset();
            return Signal.None;
        }
        public Signal Observe(long now,string id,Patch title,Label game,Label time,bool auto,bool busy=false)
        {
            if(lastFrame>=0 && (now<lastFrame || now-lastFrame>45000))
                return End(Verifying?Signal.Failed:(Waiting||Armed)?Signal.Lost:Signal.None);
            if(lastFrame>=0 && now-lastFrame>600) firstIdle=firstPaused=firstMiss=-1;
            lastFrame=now;
            if(Verifying && now-since>(exitVerification?PauseProof.RetryLimit+3000:7000))
                return End(Signal.Failed);
            if(!Verifying && lastActive>=0 && now-lastActive>30000)
                return End(Waiting?Signal.Lost:Signal.None);
            if(session!=null && id!=null && id!=session)
                return End(Verifying?Signal.Failed:Signal.Changed);
            if(title==null || id==null)
            {
                firstIdle=firstPaused=firstMiss=-1;
                if(!Armed && !Waiting && !Verifying) hits=0;
                return Signal.None;
            }
            if(page!=null && !SameGame(title))
            {
                firstIdle=firstPaused=-1;
                if(game==Label.Unknown) return Signal.None;
                return End(Verifying?Signal.Failed:Signal.Changed);
            }
            if(Verifying)
            {
                if(time==Label.Idle && game==Label.Idle)
                {
                    if(firstPaused<0)firstPaused=now;
                    if(now-firstPaused>=260)return End(Signal.Paused);
                }
                else firstPaused=-1;
                return Signal.None;
            }
            if(game==Label.Active)
            {
                if(Waiting) return End(Signal.Restarted);
                if(time==Label.Active)
                {
                    hits=(Armed || (hits>0 && now-lastActive<=650))?2:1;
                    page=title;session=id;lastActive=now;firstMiss=-1;warned=false;
                }
                else if(!Armed)hits=0;
                return Signal.None;
            }
            if(game==Label.Idle && time==Label.Idle)
            {
                if(Armed||Waiting) return End(Signal.Paused);
                Reset();return Signal.None;
            }
            if(!Armed && !Waiting)
            {
                hits=0;
                if(game==Label.Idle && time==Label.Active && !warned)
                {
                    if(firstMiss<0)firstMiss=now;
                    if(now-firstMiss>=3000){warned=true;return Signal.Missed;}
                }
                else firstMiss=-1;
                return Signal.None;
            }
            if(game!=Label.Idle || time!=Label.Active)
            {
                firstIdle=-1;
                return Signal.None;
            }
            stage=Stage.Pending;
            if(firstIdle<0)firstIdle=now;
            if(now-firstIdle<HoldMs || busy)return Signal.None;
            if(!auto)return End(Signal.Remind);
            // Manual stops have no game-exit proof. Never repeat on timeout.
            stage=Stage.Verify;since=now;firstPaused=-1;
            return Signal.CheckAgain;
        }
    }
}
