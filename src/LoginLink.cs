using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;

[assembly:AssemblyTitle("停表助手")]
[assembly:AssemblyProduct("停表助手")]
[assembly:AssemblyDescription("识别雷神游戏加速状态并在停止后检查时长")]
[assembly:AssemblyVersion("3.9.0.0")]
[assembly:AssemblyFileVersion("3.9.0.0")]

namespace PauseHelper
{
    // A standard per-user Startup shortcut. Reading it never creates or repairs it.
    internal static class LoginLink
    {
        static string LinkPath
        {
            get
            {
                string folder=Environment.GetFolderPath(Environment.SpecialFolder.Startup);
                if(String.IsNullOrEmpty(folder))throw new DirectoryNotFoundException("找不到当前账户的启动目录。");
                return Path.Combine(folder,"停表助手.lnk");
            }
        }
        static bool SamePath(string a,string b)
        {
            return String.Equals(Path.GetFullPath(a),Path.GetFullPath(b),StringComparison.OrdinalIgnoreCase);
        }
        static bool ReadOrWrite(bool? enable)
        {
            string path=LinkPath;
            bool exists=File.Exists(path);
            if(!exists && enable!=true)return false;
            object shell=null,item=null;
            try
            {
                shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell",true));
                item=((dynamic)shell).CreateShortcut(path);
                dynamic link=item;
                string exe=Application.ExecutablePath;
                if(exists)
                {
                    string target=link.TargetPath;
                    string installed=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                        "PauseHelper","PauseHelper-v3.9.exe");
                    if(String.IsNullOrWhiteSpace(target) || (!SamePath(exe,target) && !SamePath(installed,target)) ||
                       !String.Equals((string)link.Arguments,"--tray",StringComparison.Ordinal))
                        throw new IOException("同名快捷方式属于其他程序，已保留。");
                    if(enable==false){File.Delete(path);return false;}
                    return true;
                }
                link.TargetPath=exe;
                link.Arguments="--tray";
                link.WorkingDirectory=Path.GetDirectoryName(exe);
                link.IconLocation=exe+",0";
                link.Description="停表助手 3.9 · 登录后在托盘自动检查雷神时长";
                link.Save();
                if(!File.Exists(path))throw new IOException("启动快捷方式未能保存。");
                return true;
            }
            finally
            {
                if(item!=null) Marshal.FinalReleaseComObject(item);
                if(shell!=null) Marshal.FinalReleaseComObject(shell);
            }
        }
        public static bool Enabled() {return ReadOrWrite(null);}
        public static void Set(bool enabled) {ReadOrWrite(enabled);}
    }
}
