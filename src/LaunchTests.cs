using System;
using System.Collections.Generic;
using System.IO;
namespace PauseHelper
{
    internal static class LaunchTests
    {
        internal static void Run(Action<string,bool> check)
        {
            DateTime origin=DateTime.UtcNow.AddSeconds(-20);
            var g=Games.DefaultGames();
            var gate=new StartGate(origin);
            var p=new GameProcess{Key="HITMAN3",Pid=178,Born=origin.AddSeconds(1)};
            var group=new List<GameProcess>{p};
            var now=p.Born.AddMilliseconds(251);
            check("Auto start default enabled",g.AutoStart);
            check("Grace on process creation",gate.Accept(g,group,p.Born.AddMilliseconds(100),false)==null);
            check("New process starts",gate.Accept(g,group,now,false)==p);
            check("No retry while game remains open",gate.Accept(g,group,now.AddMilliseconds(400),false)==null);
            gate.Reset(now);
            check("Do not charge for games already running",gate.Accept(g,group,now.AddSeconds(1),false)==null);
            gate.Reset(origin);
            check("No late request at 5s",gate.Accept(g,group,p.Born.AddSeconds(5),false)==null);
            gate.Reset(origin);
            check("Unknown process query cannot authorize",gate.Accept(g,null,now,false)==null);
            check("Busy session cancels current launch",gate.Accept(g,group,now,true)==null && gate.Accept(g,group,now,false)==null);
            gate.Reset(origin);
            var other=new GameProcess{Key="GTA5_Enhanced",Pid=32,Born=p.Born.AddMilliseconds(60)};
            check("Simultaneous games refused",gate.Accept(g,new List<GameProcess>{p,other},now,false)==null &&
                gate.Accept(g,group,now,false)==null);
            p.Born=now.AddSeconds(1);
            check("New launch after exit with recycled PID",gate.Accept(g,group,now.AddSeconds(2),false)==p);
            g.AutoStart=false;gate.Reset(origin);
            check("Global opt out",gate.Accept(g,group,p.Born.AddSeconds(1),false)==null);
            g.AutoStart=true;g.ManualStart.Add(p.Key);gate.Reset(origin);
            check("Per-game opt out keeps exit monitoring",gate.Accept(g,group,p.Born.AddSeconds(1),false)==null && g.Names.Contains(p.Key));
            check("Exact title mapping",g.TargetMatches("HITMAN3","杀手暗杀世界") &&
                g.TargetMatches("ForzaHorizon5","极限竞速:地平线5") && g.TargetMatches("DeltaForceClient-Win64-Shipping","三角洲行动国服")
                && g.TargetMatches("GTA5_Enhanced","GTA5"));
            check("No region or sequel prefix match",!g.TargetMatches("ForzaHorizon5","极限竞速地平线6") &&
                !g.TargetMatches("DeltaForceClient-Win64-Shipping","三角洲行动国际服") &&
                !g.TargetMatches("HITMAN3","杀手暗杀世界2"));
            g.Links["HITMAN3"]="专用游戏名称";
            check("Only use explicit name after mapping",g.TargetMatches("HITMAN3","专用游戏名称") &&
                !g.TargetMatches("HITMAN3","杀手暗杀世界"));
            var copy=g.Copy();copy.Links["ForzaHorizon5"]="专用游戏名称";
            check("Ambiguous mapping fails closed",!copy.TargetMatches("HITMAN3","专用游戏名称"));
            string f=Path.Combine(Path.GetTempPath(),"PauseHelper-start-"+Guid.NewGuid().ToString("N")+".conf");
            try
            {
                g.AutoStart=false;g.Save(f);
                var read=Games.Load(f);
                check("Options survive restart",!read.AutoStart && read.ManualStart.Contains("HITMAN3") && read.Links["HITMAN3"]=="专用游戏名称");
                File.WriteAllText(f,"10\nTrue\n:smart=1\nHITMAN3\n");
                read=Games.Load(f);
                check("Load 3.4 settings",read.AutoStart && read.Enabled && read.Seconds==10 && read.Names.Count==1);
            }
            finally{if(File.Exists(f))File.Delete(f);}
        }
    }
}