using System;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace PauseHelper
{
    public static class DiscoveryTests
    {
        static void Put(string path,string data)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path,data,Encoding.UTF8);
        }
        static void SteamRecord(string root,string id,string folder,string title,string exe)
        {
            var apps=Path.Combine(root,"steamapps");
            Put(Path.Combine(apps,"appmanifest_"+id+".acf"),"\"AppState\"\n{\n\"appid\" \""+id+
                "\"\n\"name\" \""+title+"\"\n\"installdir\" \""+folder+"\"\n}");
            if(exe!=null)Put(Path.Combine(apps,"common",folder,exe),"fixture only");
        }
        public static void Run(Action<string,bool> check)
        {
            var temp=Path.Combine(Path.GetTempPath(),"PauseHelper-Scan-"+Guid.NewGuid().ToString("N"));
            var steam=Path.Combine(temp,"Steam");
            var second=Path.Combine(temp,"SecondLibrary");
            var epic=Path.Combine(temp,"Epic");
            var home=Path.Combine(temp,"Epic Games","Sky Kingdom");
            try
            {
                Put(Path.Combine(steam,@"steamapps\libraryfolders.vdf"),"\"libraryfolders\"\n{\n\"1\" {\n\"path\" \""+
                    second.Replace(@"\",@"\\")+"\"\n}\n}");
                SteamRecord(steam,"1659040","HITMAN 3","HITMAN World of Assassination",@"Retail\HITMAN3.exe");
                const string siege="Tom Clancy's Rainbow Six Siege";
                SteamRecord(steam,"359550",siege,siege,"RainbowSix.exe");
                var siegeHome=Path.Combine(steam,@"steamapps\common",siege);
                foreach(string helper in new[]{"RainbowSixHelper.exe","RainbowSixLauncher.exe","RainbowSix_BE.exe","RainbowSix_EAC.exe","sen_launcher.exe"})
                    Put(Path.Combine(siegeHome,helper),"fixture");
                SteamRecord(second,"1172470","Apex Legends","Apex Legends","r5apex_dx12.exe");
                Put(Path.Combine(second,@"steamapps\common\Apex Legends\EAAntiCheat.GameServiceLauncher.exe"),"fixture");
                Put(Path.Combine(second,@"steamapps\common\Battlefield 2042\steam_appid.txt"),"1517290");
                SteamRecord(steam,"431960","wallpaper_engine","Wallpaper Engine","wallpaper_engine.exe");
                SteamRecord(steam,"228980","Steamworks Shared","Steamworks Common Redistributables","setup.exe");
                SteamRecord(second,"87654","Space Arena","Space Arena","SpaceArena.exe");
                SteamRecord(second,"87655","Nova","Nova",@"Nova\Binaries\Win64\Nova-Win64-Shipping.exe");
                SteamRecord(second,"87656","Missing Game","Missing Game",null);
                SteamRecord(second,"87657","Play","Play",@"Retail\Launcher.exe");
                SteamRecord(second,"87658","Ambiguous","Ambiguous",@"A\Binaries\Win64\PartA-Win64-Shipping.exe");
                Put(Path.Combine(second,@"steamapps\common\Ambiguous\B\Binaries\Win64\PartB-Win64-Shipping.exe"),"");
                Put(Path.Combine(second,@"steamapps\common\Space Arena\CrashReporter.exe"),"");
                SteamRecord(second,"87659",@"..\Elsewhere","Elsewhere",null);
                Put(Path.Combine(second,@"steamapps\Elsewhere\Elsewhere.exe"),"");
                var json=new JavaScriptSerializer();
                Put(Path.Combine(epic,"game.item"),json.Serialize(new{InstallLocation=home,DisplayName="Sky Kingdom",LaunchExecutable="bin/SkyGame.exe"}));
                Put(Path.Combine(home,@"bin\SkyGame.exe"),"");
                Put(Path.Combine(epic,"bad.item"),json.Serialize(new{InstallLocation=home,DisplayName="Outside",LaunchExecutable="../../Outside.exe"}));
                Put(Path.Combine(temp,"Outside.exe"),"");
                Put(Path.Combine(epic,"incomplete.item"),json.Serialize(new{InstallLocation=home,DisplayName="Incomplete",LaunchExecutable="Incomplete.exe",bIsIncompleteInstall=true}));
                Put(Path.Combine(home,"Incomplete.exe"),"");
                var c=new Catalog();c.Steam(steam);c.Epic(epic);
                check("Steam known retail game",c.Items.ContainsKey("HITMAN3"));
                check("Steam Siege PC main binary",c.Items.ContainsKey("RainbowSix") &&
                    c.Items["RainbowSix"].Paths.SetEquals(new[]{Path.Combine(siegeHome,"RainbowSix.exe")}));
                check("Siege helpers do not trigger",!c.Items.ContainsKey("RainbowSixHelper") &&
                    !c.Items.ContainsKey("RainbowSixLauncher") && !c.Items.ContainsKey("RainbowSix_BE") &&
                    !c.Items.ContainsKey("RainbowSix_EAC") && !c.Items.ContainsKey("sen_launcher"));
                check("Apex DX12 only in second Steam library",c.Items.ContainsKey("r5apex_dx12") &&
                    !c.Items.ContainsKey("r5apex") && !c.Items.ContainsKey("EAAntiCheat.GameServiceLauncher"));
                check("Ignore uninstalled remnant",!c.Items.ContainsKey("BF2042"));
                check("Second Steam library",c.Items.ContainsKey("SpaceArena"));
                check("Packaged game binary",c.Items.ContainsKey("Nova-Win64-Shipping"));
                check("Explicit Epic launch path",c.Items.ContainsKey("SkyGame"));
                check("No traversal via manifest",!c.Items.ContainsKey("Elsewhere") && !c.Items.ContainsKey("Outside"));
                check("Missing and incomplete games skipped",!c.Items.ContainsKey("MissingGame")&&!c.Items.ContainsKey("Incomplete"));
                check("Ambiguous binaries ignored",!c.Items.ContainsKey("PartA-Win64-Shipping")&&!c.Items.ContainsKey("PartB-Win64-Shipping"));
                check("No other tools or redistributables",c.Items.Count==6 && c.Errors==0);
                check("Reject common auxiliary executables",!Catalog.Candidate("GameLauncher") && !Catalog.Candidate("start_protected_game")
                    && !Catalog.Candidate("CrashReporter") && !Catalog.Candidate("BEService_x64")&&!Catalog.Candidate("SteamWebHelper"));
                Put(Path.Combine(epic,"broken.item"),"{broken");
                c.Epic(epic);check("One bad item does not remove other games",c.Errors==1 && c.Items.Count==6);
                var g=Games.DefaultGames();g.Library=c;
                check("Merge exact names once",g.Count==Games.Defaults.Length+4);
                check("Only installed Siege path counts",g.Matches("RainbowSix",Path.Combine(temp,"RainbowSix.exe"))==false);
                check("Siege title and heading match",g.IdentifyTitle("彩虹六号:围攻 X")=="RainbowSix" &&
                    g.TargetMatches("RainbowSix","彩虹六号：围攻 X") && g.TargetMatches("RainbowSix","Tom Clancy's Rainbow Six Siege"));
                check("Apex DX12 heading",g.TargetMatches("r5apex_dx12","Apex 英雄") && g.IdentifyTitle("Apex 英雄")=="r5apex");
                var baseline=DateTime.UtcNow.AddSeconds(-10);
                foreach(string key in new[]{"RainbowSix","r5apex_dx12"})
                {
                    var gate=new StartGate(baseline);
                    var process=new GameProcess{Key=key,Pid=1234,Born=baseline.AddSeconds(1)};
                    var list=new System.Collections.Generic.List<GameProcess>{process};
                    check(key+" eligible once after scan",gate.Accept(g,list,baseline.AddSeconds(2),false)==process &&
                        gate.Accept(g,list,baseline.AddSeconds(3),false)==null);
                    var excluded=g.Copy();excluded.Names.Remove(key);excluded.Excluded.Add(key);
                    gate.Reset(baseline);
                    check(key+" honors user exclusion",gate.Accept(excluded,list,baseline.AddSeconds(2),false)==null);
                }
                check("No console or other Siege editions",!g.TargetMatches("RainbowSix","彩虹六号:围攻 X(PS)") &&
                    !g.TargetMatches("RainbowSix","彩虹六号:围攻 X(Xbox)") && !g.TargetMatches("RainbowSix","彩虹六号:异种") &&
                    !g.TargetMatches("RainbowSix","彩虹六号:攻势国服") && !g.TargetMatches("RainbowSix","彩虹六号"));
                var removed=new Catalog();
                File.Delete(Path.Combine(siegeHome,"RainbowSix.exe"));
                removed.Steam(steam);
                check("Do not fall back to helper if Siege main file is missing",!removed.Items.ContainsKey("RainbowSix") &&
                    !removed.Items.ContainsKey("RainbowSixHelper"));
                check("Match actual auto game path",g.Matches("SkyGame",Path.Combine(home,@"bin\skygame.exe"))==true);
                check("Wrong executable directory rejected",g.Matches("SkyGame",Path.Combine(temp,"SkyGame.exe"))==false);
                check("Missing process path means unknown",!g.Matches("SkyGame",null).HasValue);
                check("Match localized heading",g.IdentifyTitle("杀手 暗杀世界")=="HITMAN3" && g.IdentifyTitle("极限竞速: 地平线 5")=="ForzaHorizon5");
                check("Heading from manifest",g.IdentifyTitle("Sky Kingdom")=="SkyGame");
                check("Ignore uncertain headings",g.IdentifyTitle("游戏大厅")==null);
                check("Explicit edition families",Games.SameFamily("GTA5","GTA5_Enhanced")&&Games.SameFamily("r5apex","r5apex_dx12")&&!Games.SameFamily("HITMAN3","GTA5"));
                var settings=Path.Combine(temp,"games.conf");
                g.Excluded.Add("SkyGame");g.Save(settings);
                var saved=Games.Load(settings);saved.Library=c;
                check("Removal persists across rescan",saved.Count==g.Count&&!saved.AutoName("SkyGame"));
                saved.Smart=false;saved.Save(settings);
                var manual=Games.Load(settings);manual.Library=c;
                check("Manual mode retains explicit names",!manual.Smart && manual.Count==Games.Defaults.Length && manual.Matches("SpaceArena",null)==false);
                Put(settings,"15\nTrue\nHITMAN3\nManualGame\n");
                var old=Games.Load(settings);old.Library=c;
                check("Load v3.3 format",old.Seconds==15 && old.Enabled && old.Smart && old.Names.Contains("ManualGame") && old.Excluded.Contains("GTA5"));
            }
            finally
            {
                if(Directory.Exists(temp) && Path.GetDirectoryName(Path.GetFullPath(temp))==Path.GetTempPath().TrimEnd('\\') &&
                    Path.GetFileName(temp).StartsWith("PauseHelper-Scan-",StringComparison.Ordinal))
                    Directory.Delete(temp,true);
            }
        }
    }
}
