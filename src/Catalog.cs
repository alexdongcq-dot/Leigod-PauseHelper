using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using Microsoft.Win32;

namespace PauseHelper
{
    // Installation records only. Never execute files or traverse a drive recursively.
    public sealed class Catalog
    {
        public sealed class Entry
        {
            public string Name, Title, Source;
            public readonly HashSet<string> Paths=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        }
        public readonly Dictionary<string,Entry> Items=new Dictionary<string,Entry>(StringComparer.OrdinalIgnoreCase);
        public int Errors;
        static readonly Dictionary<string,string[]> SteamFiles=new Dictionary<string,string[]>{
            {"1659040",new[]{@"Retail\HITMAN3.exe"}},{"1551360",new[]{"ForzaHorizon5.exe"}},
            {"3240220",new[]{"GTA5_Enhanced.exe"}},{"271590",new[]{"GTA5.exe"}},
            {"578080",new[]{@"TslGame\Binaries\Win64\TslGame.exe"}},
            {"1172470",new[]{"r5apex.exe","r5apex_dx12.exe"}},
            {"359550",new[]{"RainbowSix.exe"}},
            {"730",new[]{@"game\bin\win64\cs2.exe"}},{"570",new[]{@"game\bin\win64\dota2.exe"}},
            {"2358720",new[]{@"b1\Binaries\Win64\b1-Win64-Shipping.exe"}},
            {"1245620",new[]{@"Game\eldenring.exe"}},{"1091500",new[]{@"bin\x64\Cyberpunk2077.exe"}},
            {"1085660",new[]{"destiny2.exe"}}
        };
        static readonly Regex VdfPair=new Regex("\"([^\"\\r\\n]+)\"\\s+\"([^\"\\r\\n]*)\"",RegexOptions.CultureInvariant);
        static string Flat(string text)
        {
            return Regex.Replace((text??"").ToLowerInvariant(),@"[^\p{L}\p{N}]","");
        }
        static bool IsTool(string title)
        {
            string s=Flat(title);
            foreach(var t in new[]{"wallpaper","redistributable","dedicatedserver","benchmark","soundtrack","sdktools",
                "steamworks","steamvr","steamlinux","protonexperimental","unrealengine","obsstudio","blender","livesplit",
                "videoeditor","rpgmaker","losslessscaling","vrtool","壁纸","服务器工具","创意工坊"})
                if(s.Contains(t))return true;
            return s.Length==0;
        }
        public static bool Candidate(string name)
        {
            if(!Games.Allowed(name) || name.StartsWith(".",StringComparison.Ordinal) || IsTool(name))return false;
            string n=Flat(name);
            foreach(var part in new[]{"crash","reporter","install","setup","patcher","updater","bootstrap","easyanticheat",
                "battleye","beservice","anticheat","service","overlay","helper","webview","browser","vcredist","dxset",
                "vcsetup","unitycrash","startprotected","prereq","redist","unins","editor","unrealcef","cefsubprocess",
                "startgame","playgtav","diagnostic","epicgames","eaclauncher","unrealpak","shadercompile","dotnet","supporttool"})
                if(n.Contains(part))return false;
            return n.Length>=3 && n!="game" && n!="client" && n!="main" && n!="play" && n!="start" &&
                !name.EndsWith("_EAC",StringComparison.OrdinalIgnoreCase);
        }
        static bool Local(string path)
        {
            if(String.IsNullOrWhiteSpace(path) || path.Length<3 || !Char.IsLetter(path[0]) || path[1]!=':' ||
                (path[2]!='\\' && path[2]!='/') || path.IndexOf(':',2)>=0)return false;
            return new DriveInfo(path.Substring(0,1)).DriveType==DriveType.Fixed;
        }
        static bool Ordinary(string path)
        {
            return (File.GetAttributes(path)&FileAttributes.ReparsePoint)==0;
        }
        static string Child(string root,string relative)
        {
            if(String.IsNullOrWhiteSpace(relative)||Path.IsPathRooted(relative)||relative.IndexOf(':')>=0)return null;
            string full=Path.GetFullPath(root).TrimEnd('\\')+"\\";
            string file=Path.GetFullPath(Path.Combine(full,relative));
            if(!file.StartsWith(full,StringComparison.OrdinalIgnoreCase))return null;
            string p=file;
            while(!String.IsNullOrEmpty(p) && p.Length>full.Length)
            {
                if((!File.Exists(p)&&!Directory.Exists(p)) || !Ordinary(p))return null;
                p=Path.GetDirectoryName(p);
            }
            return file;
        }
        static string Read(string path)
        {
            var fi=new FileInfo(path);
            if(!fi.Exists||fi.Length>2097152||!Ordinary(path))return "";
            return File.ReadAllText(path,Encoding.UTF8);
        }
        static string Value(string content,string key)
        {
            foreach(Match m in VdfPair.Matches(content))
                if(String.Equals(m.Groups[1].Value,key,StringComparison.OrdinalIgnoreCase))
                    return m.Groups[2].Value.Replace(@"\\",@"\");
            return "";
        }
        void Add(string path,string title,string source)
        {
            if(String.IsNullOrWhiteSpace(path) || !String.Equals(Path.GetExtension(path),".exe",StringComparison.OrdinalIgnoreCase)
                || !File.Exists(path) || !Ordinary(path) || IsTool(title))return;
            string key=Path.GetFileNameWithoutExtension(path);
            if(!Candidate(key))return;
            string friendly=Games.DisplayName(key);
            title=Regex.Replace(title,@"[\p{C}]"," ").Trim();
            if(title.Length>80)title=title.Substring(0,80);
            Entry e;
            if(!Items.TryGetValue(key,out e))
            {
                e=new Entry{Name=key,Title=friendly==key?title:friendly,Source=source};
                Items.Add(key,e);
            }
            e.Paths.Add(Path.GetFullPath(path));
        }
        // Only inspect common executable locations. Require a name match or a unique packaged game.
        void Infer(string home,string title,string source)
        {
            var locations=new List<string>{home};
            foreach(string sub in new[]{@"bin",@"bin\x64",@"bin\win64",@"Binaries\Win64",@"Retail",@"x64",@"Game",@"Win64"})
            {
                string dir=Child(home,sub);
                if(Directory.Exists(dir))locations.Add(dir);
            }
            int dirs=0;
            foreach(var d in Directory.EnumerateDirectories(home))
            {
                if(++dirs>80)break;
                if(!Ordinary(d)||String.Equals(Path.GetFileName(d),"Engine",StringComparison.OrdinalIgnoreCase))continue;
                string sub=Child(d,@"Binaries\Win64");
                if(Directory.Exists(sub))locations.Add(sub);
            }
            string game=Flat(title),folder=Flat(Path.GetFileName(home));
            string chosen=null;
            int best=0;bool tie=false;
            foreach(var d in locations)
            {
                int files=0;
                foreach(string path in Directory.EnumerateFiles(d,"*.exe"))
                {
                    if(++files>128)break;
                    string key=Path.GetFileNameWithoutExtension(path);
                    if(!Candidate(key) || !Ordinary(path))continue;
                    string stem=Flat(key);
                    bool shipping=key.EndsWith("-Win64-Shipping",StringComparison.OrdinalIgnoreCase);
                    int rank=shipping?4:(stem==game||stem==folder)?3:
                        (stem.Length>=5 && (game.StartsWith(stem,StringComparison.Ordinal) || folder.StartsWith(stem,StringComparison.Ordinal)))?2:0;
                    if(rank>best){best=rank;chosen=path;tie=false;}
                    else if(rank==best && !String.Equals(chosen,path,StringComparison.OrdinalIgnoreCase))tie=true;
                }
            }
            if(best>0 && !tie)Add(chosen,title,source);
        }
        void SteamApp(string library,string file)
        {
            string text=Read(file),name=Value(text,"name"),folder=Value(text,"installdir"),id=Value(text,"appid");
            if(id=="228980"||id=="431960"||IsTool(name)||!Regex.IsMatch(id,@"^\d+$") ||
                !Regex.IsMatch(Path.GetFileName(file),"^appmanifest_"+id+@"\.acf$",RegexOptions.IgnoreCase) ||
                String.IsNullOrWhiteSpace(folder) || folder!=Path.GetFileName(folder) || folder=="." || folder=="..")return;
            string home=Child(library,Path.Combine("common",folder));
            if(!Directory.Exists(home))return;
            string[] paths;
            if(SteamFiles.TryGetValue(id,out paths))
            {
                foreach(var rel in paths)Add(Child(home,rel),name,"Steam");
            }
            else Infer(home,name,"Steam");
        }
        public void Steam(string root)
        {
            if(!Local(root))return;
            var libraries=new HashSet<string>(StringComparer.OrdinalIgnoreCase){Path.GetFullPath(root)};
            var content=Read(Path.Combine(root,@"steamapps\libraryfolders.vdf"));
            foreach(Match m in VdfPair.Matches(content))
            {
                string key=m.Groups[1].Value,dir=m.Groups[2].Value.Replace(@"\\",@"\");
                if((key=="path" || Regex.IsMatch(key,@"^\d+$")) && Local(dir))libraries.Add(Path.GetFullPath(dir));
            }
            foreach(string dir in libraries)
            {
                try
                {
                    string apps=Path.Combine(dir,"steamapps");
                    if(!Directory.Exists(apps)||!Ordinary(apps))continue;
                    foreach(string file in Directory.EnumerateFiles(apps,"appmanifest_*.acf"))
                        try{SteamApp(apps,file);}catch{Errors++;}
                }catch{Errors++;}
            }
        }
        public void Epic(string manifestDir)
        {
            if(!Local(manifestDir) || !Directory.Exists(manifestDir)||!Ordinary(manifestDir))return;
            var json=new JavaScriptSerializer{MaxJsonLength=2097152,RecursionLimit=24};
            foreach(var item in Directory.EnumerateFiles(manifestDir,"*.item"))
            {
                try
                {
                    var meta=json.Deserialize<Dictionary<string,object>>(Read(item));
                    object val;
                    if(meta==null || (meta.TryGetValue("bIsIncompleteInstall",out val)&&Object.Equals(val,true)))continue;
                    if(!meta.ContainsKey("InstallLocation")||!meta.ContainsKey("DisplayName")||!meta.ContainsKey("LaunchExecutable"))continue;
                    string home=meta["InstallLocation"] as string, title=meta["DisplayName"] as string;
                    if(!Local(home)||!Directory.Exists(home)||!Ordinary(home)||IsTool(title)||Path.GetFullPath(home).TrimEnd('\\').Length<=2)continue;
                    string path=Child(home,meta["LaunchExecutable"] as string);
                    if(path!=null && Candidate(Path.GetFileNameWithoutExtension(path)))Add(path,title,"Epic");
                    else if(path!=null)Infer(home,title,"Epic");
                }catch{Errors++;}
            }
        }
        public static Catalog Scan()
        {
            var c=new Catalog();
            try
            {
                string root=(Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam","SteamPath",null) as string)
                    ?? (Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Valve\Steam","InstallPath",null) as string)
                    ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),"Steam");
                c.Steam(root);
            }catch{c.Errors++;}
            try{c.Epic(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
                @"Epic\EpicGamesLauncher\Data\Manifests"));}catch{c.Errors++;}
            foreach(var drive in DriveInfo.GetDrives())
            {
                try
                {
                    if(drive.DriveType!=DriveType.Fixed || !drive.IsReady)continue;
                    foreach(string sub in new[]{@"Delta Force\Delta Force",@"Delta Force",@"Games\Delta Force",@"WeGameApps\rail_apps\Delta Force"})
                        c.Add(Child(drive.RootDirectory.FullName,sub+@"\DeltaForce\Binaries\Win64\DeltaForceClient-Win64-Shipping.exe"),"三角洲行动","本地");
                    c.Add(Child(drive.RootDirectory.FullName,@"Riot Games\VALORANT\live\ShooterGame\Binaries\Win64\VALORANT-Win64-Shipping.exe"),"无畏契约","本地");
                }catch{c.Errors++;}
            }
            return c;
        }
    }
}
