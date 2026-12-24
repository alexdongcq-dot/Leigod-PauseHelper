using System;
using System.Collections.Generic;
using System.IO;
using System.Diagnostics;
using System.Text;

namespace PauseHelper
{
    public sealed class Games
    {
        public static readonly string[] Defaults={
            "HITMAN3","ForzaHorizon5","GTA5_Enhanced","GTA5","DeltaForceClient-Win64-Shipping",
            "TslGame","r5apex","r5apex_dx12","VALORANT-Win64-Shipping"
        };
        public static readonly int[] Delays={5,10,15,30,60};
        public readonly HashSet<string> Names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public readonly HashSet<string> Excluded=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public Catalog Library=new Catalog();
        public bool Smart=true;
        public bool AutoStart=true;
        public readonly Dictionary<string,string> Links=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        public readonly HashSet<string> ManualStart=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public string Target(string key)
        {
            string v;
            return Links.TryGetValue(key,out v)?v:Title(key);
        }
        public bool AutoName(string key)
        {
            return Smart && !Excluded.Contains(key) && Library.Items.ContainsKey(key);
        }
        public int Count
        {
            get
            {
                int n=Names.Count;
                foreach(var key in Library.Items.Keys)if(!Names.Contains(key)&&AutoName(key))n++;
                return n;
            }
        }
        public string Title(string key)
        {
            Catalog.Entry entry;
            if(key!=null && AutoName(key) && Library.Items.TryGetValue(key,out entry))return entry.Title;
            return DisplayName(key);
        }
        public Games Copy()
        {
            var copy=new Games{Enabled=Enabled,Seconds=Seconds,Smart=Smart,Library=Library,AutoStart=AutoStart};
            foreach(var pair in Links)copy.Links.Add(pair.Key,pair.Value);
            copy.ManualStart.UnionWith(ManualStart);
            copy.Names.UnionWith(Names);copy.Excluded.UnionWith(Excluded);
            return copy;
        }
        public int Seconds=10;
        public bool Enabled=true;
        public const string Several="*";
        public static string FileName
        {
            get {return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"PauseHelper","games.conf");}
        }
        public static bool Allowed(string name)
        {
            if(String.IsNullOrWhiteSpace(name) || name.Length>200 || name.Trim()!=name ||
                name.IndexOfAny(Path.GetInvalidFileNameChars())>=0 || name.EndsWith(".exe",StringComparison.OrdinalIgnoreCase))return false;
            string n=name.ToLowerInvariant();
            if(n.Contains("launcher") || n.StartsWith("pausehelper") || n.Contains("anticheat") ||
                n.EndsWith("_be") || n.Contains("uninstall"))return false;
            switch(n)
            {
                case "steam":case "steamwebhelper":case "leigod":case "leishensdk": case "wegame":
                case "playgtav":case "explorer":case "system":case "svchost":case "cmd":case "powershell":
                case "pwsh":case "riotclientservices":case "forzaprotocolselector":case "deltaforceclient":
                    return false;
            }
            return true;
        }
        public static Games DefaultGames()
        {
            var g=new Games();
            foreach(var n in Defaults)g.Names.Add(n);
            return g;
        }
        public static Games Load(string path)
        {
            if(!File.Exists(path))return DefaultGames();
            string[] rows=File.ReadAllLines(path,Encoding.UTF8);
            var g=new Games();
            if(rows.Length<2 || !Int32.TryParse(rows[0],out g.Seconds) || Array.IndexOf(Delays,g.Seconds)<0 ||
                !Boolean.TryParse(rows[1],out g.Enabled))throw new InvalidDataException();
            bool old=true;
            for(int i=2;i<rows.Length;i++)
            {
                if(rows[i]==":smart=1" || rows[i]==":smart=0")
                {old=false;g.Smart=rows[i]==":smart=1";continue;}
                if(rows[i]==":start=1" || rows[i]==":start=0"){g.AutoStart=rows[i]==":start=1";continue;}
                if(rows[i].StartsWith(":manual=",StringComparison.Ordinal))
                {
                    string key=rows[i].Substring(8);
                    if(!Allowed(key))throw new InvalidDataException();
                    g.ManualStart.Add(key);continue;
                }
                if(rows[i].StartsWith(":title=",StringComparison.Ordinal))
                {
                    string[] pair=rows[i].Substring(7).Split('\t');
                    if(pair.Length!=2 || !Allowed(pair[0]) || !ValidTarget(pair[1]))throw new InvalidDataException();
                    g.Links[pair[0]]=pair[1];continue;
                }
                if(rows[i].StartsWith(":skip=",StringComparison.Ordinal))
                {
                    string skip=rows[i].Substring(6);
                    if(!Allowed(skip))throw new InvalidDataException();
                    g.Excluded.Add(skip);continue;
                }
                if(!Allowed(rows[i]))throw new InvalidDataException();
                g.Names.Add(rows[i]);
            }
            if(old)foreach(var name in Defaults)if(!g.Names.Contains(name))g.Excluded.Add(name);
            g.Excluded.ExceptWith(g.Names);
            return g;
        }
        public void Save(string path)
        {
            string tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
            var rows=new List<string>{Seconds.ToString(),Enabled.ToString()};
            rows.Add(Smart?":smart=1":":smart=0");
            rows.Add(AutoStart?":start=1":":start=0");
            foreach(var key in ManualStart)
            {
                if(!Allowed(key))throw new InvalidDataException();
                rows.Add(":manual="+key);
            }
            foreach(var pair in Links)
            {
                if(!Allowed(pair.Key)||!ValidTarget(pair.Value))throw new InvalidDataException();
                rows.Add(":title="+pair.Key+"\t"+pair.Value);
            }
            foreach(string name in Excluded)
            {
                if(!Allowed(name))throw new InvalidDataException();
                if(!Names.Contains(name))rows.Add(":skip="+name);
            }
            foreach(string name in Names)
            {
                if(!Allowed(name))throw new InvalidDataException();
                rows.Add(name);
            }
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            try
            {
                File.WriteAllLines(tmp,rows.ToArray(),new UTF8Encoding(false));
                if(File.Exists(path))File.Replace(tmp,path,null);
                else File.Move(tmp,path);
            }
            finally {if(File.Exists(tmp))File.Delete(tmp);}
        }
        public static string DisplayName(string n)
        {
            if(n==null)return "";
            switch(n.ToLowerInvariant())
            {
                case "hitman3":return "杀手 暗杀世界";
                case "forzahorizon5":return "极限竞速 地平线 5";
                case "gta5_enhanced":return "GTA 5 增强版";
                case "gta5":return "GTA 5";
                case "deltaforceclient-win64-shipping":return "三角洲行动";
                case "tslgame":return "绝地求生";
                case "r5apex":case "r5apex_dx12":return "Apex 英雄";
                case "rainbowsix":return "彩虹六号：围攻 X";
                case "valorant-win64-shipping":return "无畏契约";
                case "cs2":return "反恐精英 2";
                case "dota2":return "Dota 2";
                case "b1-win64-shipping":return "黑神话 悟空";
                case "eldenring":return "艾尔登法环";
                case "cyberpunk2077":return "赛博朋克 2077";
                default:return n;
            }
        }
        public bool? Matches(string name,string path)
        {
            if(Names.Contains(name))return true;
            if(!AutoName(name))return false;
            if(String.IsNullOrEmpty(path))return null;
            return Library.Items[name].Paths.Contains(path);
        }
        public static bool ValidTarget(string text)
        {
            return !String.IsNullOrWhiteSpace(text) && text.Length<=80 && text.IndexOfAny(new[]{'\t','\r','\n'})<0 &&
                NormalizeTitle(text).Length>=2;
        }
        internal static string NormalizeTitle(string s)
        {
            var builder=new StringBuilder();
            foreach(char ch in s.Normalize(NormalizationForm.FormKC))
                if(Char.IsLetterOrDigit(ch))builder.Append(Char.ToLowerInvariant(ch));
            return builder.ToString();
        }
        static string Family(string n)
        {
            if(n.Equals("GTA5_Enhanced",StringComparison.OrdinalIgnoreCase))return "GTA5";
            if(n.Equals("r5apex_dx12",StringComparison.OrdinalIgnoreCase))return "r5apex";
            return n;
        }
        public static bool SameFamily(string a,string b)
        {
            return !String.IsNullOrEmpty(a) && !String.IsNullOrEmpty(b) &&
                String.Equals(Family(a),Family(b),StringComparison.OrdinalIgnoreCase);
        }
        // Only complete PC titles belong to Steam app 359550. A console
        // suffix or the name of another Rainbow Six game must not match.
        static bool SiegeTitle(string title)
        {
            return title=="彩虹六号围攻x" || title=="彩虹六号围攻" ||
                title=="rainbowsixsiege" || title=="rainbowsixsiegex" ||
                title=="tomclancysrainbowsixsiege" || title=="tomclancysrainbowsixsiegex";
        }
        public string IdentifyTitle(string text)
        {
            if(!Smart || String.IsNullOrWhiteSpace(text))return null;
            string title=NormalizeTitle(text);
            if(title.Length<3)return null;
            string result=null;
            var keys=new HashSet<string>(Defaults,StringComparer.OrdinalIgnoreCase);
            keys.UnionWith(Names);keys.UnionWith(Library.Items.Keys);
            foreach(var key in keys)
            {
                string label=NormalizeTitle(Title(key)),exe=NormalizeTitle(key);
                bool ok=label==title || exe==title || (Links.ContainsKey(key) && NormalizeTitle(Links[key])==title);
                switch(Family(key).ToLowerInvariant())
                {
                    case "hitman3":ok|=title=="hitmanworldofassassination"||title=="杀手3";break;
                    case "forzahorizon5":ok|=title=="地平线5";break;
                    case "gta5":ok|=title=="grandtheftautov"||title=="侠盗猎车手5";break;
                    case "deltaforceclient-win64-shipping":ok|=title=="三角洲行动国服"||title=="deltaforce";break;
                    case "tslgame":ok|=title=="pubg"||title=="pubg绝地求生";break;
                    case "r5apex":ok|=title=="apexlegends";break;
                    case "rainbowsix":ok|=SiegeTitle(title);break;
                    case "valorant-win64-shipping":ok|=title=="valorant";break;
                }
                if(!ok)continue;
                if(result!=null && !SameFamily(result,key))return null;
                result=Family(key);
            }
            return result;
        }
        // Accept full game names only. In particular a sequel or another
        // region sharing the same prefix must not be selected.
        public bool TargetMatches(string key,string text)
        {
            if(!ValidTarget(text))return false;
            string t=NormalizeTitle(text);
            foreach(var pair in Links)
                if(!SameFamily(key,pair.Key) && !Excluded.Contains(pair.Key) && NormalizeTitle(pair.Value)==t)return false;
            if(Links.ContainsKey(key))return NormalizeTitle(Links[key])==t;
            if(NormalizeTitle(Title(key))==t)return true;
            switch(Family(key).ToLowerInvariant())
            {
                case "hitman3": return t=="hitmanworldofassassination"||t=="hitman3"||t=="杀手3"||t=="杀手暗杀世界";
                case "forzahorizon5": return t=="极限竞速地平线5"||t=="forzahorizon5"||t=="地平线5";
                case "gta5": return t=="gta5"||t=="gtav"||t=="grandtheftautov"||t=="侠盗猎车手5";
                case "deltaforceclient-win64-shipping": return t=="三角洲行动国服"||t=="三角洲行动";
                case "tslgame": return t=="pubg"||t=="pubg绝地求生"||t=="绝地求生";
                case "r5apex": return t=="apex英雄"||t=="apexlegends";
                case "rainbowsix": return SiegeTitle(t);
                case "valorant-win64-shipping": return t=="valorant"||t=="无畏契约";
                default:return false;
            }
        }
        // null indicates a failed query. Never convert it into proof of an exit.
        public string Running()
        {
            try
            {
                using(var me=Process.GetCurrentProcess())
                {
                    int session=me.SessionId;
                    string found="";
                    var processes=Process.GetProcesses();
                    try
                    {
                        foreach(Process p in processes)
                        {
                            string n=p.ProcessName;
                            if(!Names.Contains(n) && !AutoName(n))continue;
                            if(p.SessionId!=session)continue;
                            if(!Names.Contains(n))
                            {
                                bool? match=Matches(n,p.MainModule.FileName);
                                if(!match.HasValue)return null;
                                if(!match.Value)continue;
                            }
                            if(found.Length==0) found=n;
                            else if(!String.Equals(found,n,StringComparison.OrdinalIgnoreCase))return Several;
                        }
                    }
                    finally { foreach(var p in processes)p.Dispose(); }
                    return found;
                }
            }
            catch {return null;}
        }
    }

    public enum ExitAction {None,Started,Countdown,Restarted,Switched,Reveal,Pause,Expired,Conflict,Cancelled}
    public sealed class GameExit
    {
        public string ClientId {get;private set;}
        public string Name {get;private set;}
        public Patch Page {get;private set;}
        public bool Tracked {get;private set;}
        public bool Counting {get{return gone>=0;}}
        public bool Anchored {get{return Page!=null;}}
        public bool Ready {get;private set;}
        public bool Conflict {get;private set;}
        long seen=-1,gone=-1,anchorAt=-1,stable=-1,last=-1,lastView=-1;
        bool revealed;
        int grace=10000;
        public int Left(long now) {return !Counting?-1:(int)Math.Max(0,(grace+gone-now+999)/1000);}
        public bool SameGame(string id,Patch title)
        {return Anchored && id==ClientId && title!=null && title.Match(Page)>=.83;}
        public void ConfirmStart(string id,Patch title,string key)
        {
            if(!SameGame(id,title) || Conflict || Counting || (Name!=null && !Games.SameFamily(Name,key)))return;
            Name=key;Tracked=true;
        }
        // Retain the first confirmed absence during a slow connection, but
        // only count it once the same game and live timer have been verified.
        public bool AdoptExit(long now,long absentSince,int seconds,string key)
        {
            if(absentSince<0 || absentSince>now || now-absentSince>30000 ||
                !Tracked || Conflict || Counting || !Games.SameFamily(Name,key))return false;
            if(Sample(now,"",seconds)!=ExitAction.Countdown)return false;
            gone=Math.Max(absentSince,now-grace);
            return true;
        }
        public void Reset()
        {
            ClientId=Name=null;Page=null;
            Tracked=Ready=revealed=Conflict=false;
            seen=gone=anchorAt=stable=last=lastView=-1;
        }
        ExitAction End(ExitAction reason){Reset();return reason;}
        public ExitAction View(long now,string id,Patch title,Label game,Label time,bool armed,bool busy)
        {
            if(lastView>=0 && (now<lastView || now-lastView>45000))return End(ExitAction.Cancelled);
            if(lastView>=0 && now-lastView>850)stable=-1;
            lastView=now;
            if(Anchored && id!=null && id!=ClientId)return End(ExitAction.Switched);
            if(title!=null && id!=null && game!=Label.Unknown)
            {
                if(Anchored && !SameGame(id,title))return End(ExitAction.Switched);
                if(time==Label.Idle)return End(ExitAction.Cancelled);
                if(armed && game==Label.Active && time==Label.Active)
                {
                    if(!Anchored){ClientId=id;Page=title;}
                    anchorAt=now;
                }
            }
            if(!Anchored)return ExitAction.None;
            if(!Tracked && now-anchorAt>300000)return End(ExitAction.Cancelled);
            if(!Counting || now-gone<grace)return ExitAction.None;
            if(now-gone>grace+25000)return End(ExitAction.Expired);
            if(last<0 || now-last>1600 || busy){stable=-1;Ready=false;return ExitAction.None;}
            if(id==null || title==null)
            {
                stable=-1;Ready=false;
                if(!revealed){revealed=true;return ExitAction.Reveal;}
                return ExitAction.None;
            }
            if(time!=Label.Active || game==Label.Unknown || !SameGame(id,title))
            {stable=-1;Ready=false;return ExitAction.None;}
            if(stable<0)stable=now;
            Ready=now-stable>=360;
            return Ready?ExitAction.Pause:ExitAction.None;
        }
        public ExitAction Sample(long now,string running,int seconds)
        {
            if(!Anchored)return ExitAction.None;
            if(last>=0 && (now<last || now-last>45000))return End(ExitAction.Cancelled);
            if(running==null || (last>=0 && now-last>2600))
            {
                last=-1;gone=stable=-1;Ready=false;
                if(!Tracked){seen=-1;Name=null;}
                if(running==null)return ExitAction.None;
            }
            last=now;
            if(running==Games.Several || (Name!=null && running.Length>0 &&
                !String.Equals(Name,running,StringComparison.OrdinalIgnoreCase)))
            {
                bool first=!Conflict;
                Conflict=true;Name=null;seen=gone=stable=-1;Tracked=Ready=false;
                return first?ExitAction.Conflict:ExitAction.None;
            }
            if(Conflict)
            {
                if(running=="")Conflict=false;
                return ExitAction.None;
            }
            if(running.Length>0)
            {
                bool returned=Counting;
                gone=stable=-1;Ready=revealed=false;
                if(Name==null){Name=running;seen=now;}
                if(!Tracked && now-seen>=2000){Tracked=true;return ExitAction.Started;}
                return returned?ExitAction.Restarted:ExitAction.None;
            }
            if(!Tracked){seen=-1;Name=null;return ExitAction.None;}
            if(!Counting)
            {
                gone=now;grace=seconds*1000;revealed=false;Ready=false;stable=-1;
                return ExitAction.Countdown;
            }
            return ExitAction.None;
        }
    }
}
