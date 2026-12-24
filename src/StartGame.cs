using System;
using System.Diagnostics;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

namespace PauseHelper
{
    internal sealed class GameProcess
    {
        internal string Key;
        internal int Pid;
        internal DateTime Born;
        internal bool Same(GameProcess other)
        {
            return other!=null && Pid==other.Pid && Born==other.Born &&
                String.Equals(Key,other.Key,StringComparison.OrdinalIgnoreCase);
        }
        [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint access,bool inherit,int pid);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode)] static extern bool QueryFullProcessImageName(IntPtr h,uint flags,StringBuilder name,ref int len);
        static string Image(int pid)
        {
            IntPtr h=OpenProcess(0x1000,false,pid);
            if(h==IntPtr.Zero)return null;
            try{int n=2048;var value=new StringBuilder(n);return QueryFullProcessImageName(h,0,value,ref n)?value.ToString():null;}
            finally{CloseHandle(h);}
        }
        internal static List<GameProcess> Snapshot(Games g)
        {
            var result=new List<GameProcess>();
            try
            {
                int session;
                using(var me=Process.GetCurrentProcess())session=me.SessionId;
                Process[] all=Process.GetProcesses();
                try
                {
                    foreach(var p in all)
                    {
                        string key=p.ProcessName;
                        if(!g.Names.Contains(key) && !g.AutoName(key))continue;
                        if(p.SessionId!=session)continue;
                        // A known installation has to match even if it also
                        // happens to appear on the original v3.3 list.
                        if(g.AutoName(key))
                        {
                            string path=Image(p.Id);
                            if(String.IsNullOrEmpty(path))return null;
                            if(!g.Library.Items[key].Paths.Contains(path))continue;
                        }
                        result.Add(new GameProcess{Key=key,Pid=p.Id,Born=p.StartTime.ToUniversalTime()});
                    }
                }
                finally{foreach(var p in all)p.Dispose();}
                return result;
            }
            catch{return null;}
        }
        internal bool Alone(Games games)
        {
            var all=Snapshot(games);
            return all!=null && all.Count==1 && Same(all[0]);
        }
    }

    // Consume each process birth once, even after a failed attempt, user stop,
    // change of settings or a second instance appearing during the handshake.
    internal sealed class StartGate
    {
        public const int Limit=5000;
        DateTime since,handled;
        readonly HashSet<int> sameTick=new HashSet<int>();
        public StartGate(DateTime sinceUtc){Reset(sinceUtc);}
        public void Reset(DateTime now){since=now;handled=DateTime.MinValue;sameTick.Clear();}
        void Mark(GameProcess p)
        {
            if(p.Born>handled){handled=p.Born;sameTick.Clear();}
            if(p.Born==handled)sameTick.Add(p.Pid);
        }
        public GameProcess Accept(Games games,List<GameProcess> found,DateTime now,bool blocked)
        {
            if(found==null || found.Count==0)return null;
            if(found.Count!=1 || blocked || !games.AutoStart)
            {
                foreach(var candidate in found)Mark(candidate);
                return null;
            }
            var p=found[0];
            if(p.Born<=since || p.Born<handled || (p.Born==handled && sameTick.Contains(p.Pid)))return null;
            if((now-p.Born).TotalMilliseconds<160)return null;
            Mark(p);
            if((now-p.Born).TotalMilliseconds>=Limit || games.ManualStart.Contains(p.Key) ||
                games.Excluded.Contains(p.Key) || (!games.Names.Contains(p.Key) && !games.AutoName(p.Key)))return null;
            return p;
        }
    }
    internal sealed class StartDeadline
    {
        readonly Stopwatch timer=Stopwatch.StartNew();
        readonly double elapsed;
        readonly DateTime born;
        public StartDeadline(DateTime processBorn)
        {
            born=processBorn;elapsed=(DateTime.UtcNow-born).TotalMilliseconds;
        }
        public double Age {get{return Math.Max((DateTime.UtcNow-born).TotalMilliseconds,elapsed+timer.Elapsed.TotalMilliseconds);}}
        public bool InTime {get{return elapsed>=0 && Age<StartGate.Limit;}}
    }
}