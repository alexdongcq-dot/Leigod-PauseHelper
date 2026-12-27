using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using Caption=System.Windows.Forms.Label;

namespace PauseHelper
{
    internal sealed class GameSettings : Form
    {
        readonly ListBox names=new ListBox();
        readonly ComboBox delay=new ComboBox();
        readonly Caption note=new Caption(),count=new Caption();
        readonly CheckBox smart=new CheckBox();
        readonly CheckBox launch=new CheckBox();
        readonly TextBox title=new TextBox();
        bool loading;
        readonly Games draft;
        readonly Button scan,save,remove,restore;
        bool scanning;
        public Games Result {get;private set;}
        public GameSettings(Games current)
        {
            draft=current.Copy();
            Text="停表助手 3.9.1   |   管理游戏";
            Font=new Font("Microsoft YaHei UI",9f);BackColor=Color.White;ForeColor=Color.FromArgb(22,45,66);
            FormBorderStyle=FormBorderStyle.FixedDialog;StartPosition=FormStartPosition.CenterParent;
            MaximizeBox=false;MinimizeBox=false;ShowInTaskbar=false;
            AutoScaleDimensions=new SizeF(96,96);AutoScaleMode=AutoScaleMode.Dpi;
            ClientSize=new Size(580,601);
            smart.Text="智能识别已安装的游戏";smart.Checked=draft.Smart;
            smart.Font=new Font(Font.FontFamily,11,FontStyle.Bold);
            smart.SetBounds(20,14,365,34);Controls.Add(smart);
            scan=ActionButton("重新扫描",435,14,125);
            scan.Click+=delegate {Scan();};
            smart.CheckedChanged+=delegate {
                draft.Smart=smart.Checked;
                if(draft.Smart)Scan();else RefreshList(null);
            };
            var desc=new Caption{Text="从 Steam、Epic 安装记录和常见游戏目录识别主程序。预设和手动项可独立使用。"};
            desc.SetBounds(20,59,544,25);Controls.Add(desc);
            count.SetBounds(20,87,540,24);Controls.Add(count);
            names.SetBounds(20,115,540,187);
            names.BorderStyle=BorderStyle.FixedSingle;names.IntegralHeight=false;
            names.HorizontalScrollbar=true;names.FormattingEnabled=true;
            names.Format+=delegate(object s,ListControlConvertEventArgs e){
                string key=(string)e.ListItem, display=draft.Title(key);
                string source=draft.AutoName(key)?draft.Library.Items[key].Source:
                    (Games.Defaults.Contains(key,StringComparer.OrdinalIgnoreCase)?"预设":"手动");
                e.Value="  "+source+"    ·    "+(display==key?"":display+"    ·    ")+key+".exe";
            };
            names.SelectedIndexChanged+=delegate {Explain();};
            Controls.Add(names);
            ActionButton("添加游戏 EXE",20,314,138).Click+=delegate {
                using(var picker=new OpenFileDialog{Filter="游戏程序 (*.exe)|*.exe",Multiselect=true,CheckFileExists=true,
                    Title="选择游戏主程序，不会运行文件",RestoreDirectory=true})
                {
                    if(picker.ShowDialog(this)!=DialogResult.OK)return;
                    string added=null;
                    foreach(var path in picker.FileNames)
                    {
                        string n=Path.GetFileNameWithoutExtension(path);
                        if(!String.Equals(Path.GetExtension(path),".exe",StringComparison.OrdinalIgnoreCase) || !Games.Allowed(n))
                        { MessageBox.Show(this,"请选择游戏主程序，无法加入 "+Path.GetFileName(path),"停表助手");continue;}
                        draft.Excluded.Remove(n);draft.Names.Add(n);added=n;
                    }
                    RefreshList(added);
                }
            };
            remove=ActionButton("移除选中项",169,314,124);
            remove.Click+=delegate {
                string n=names.SelectedItem as string;
                if(n==null)return;
                draft.Names.Remove(n);draft.Excluded.Add(n);RefreshList(null);
            };
            restore=ActionButton("恢复预设及排除项",394,314,166);
            restore.Click+=delegate {
                draft.Names.UnionWith(Games.Defaults);draft.Excluded.Clear();RefreshList(null);
            };
            note.SetBounds(20,353,540,40);note.ForeColor=Color.FromArgb(65,88,110);Controls.Add(note);
            launch.Text="启动时自动加速";launch.SetBounds(20,396,148,27);Controls.Add(launch);
            var titleLabel=new Caption{Text="雷神游戏名",TextAlign=ContentAlignment.MiddleLeft};
            titleLabel.SetBounds(180,396,80,27);Controls.Add(titleLabel);
            title.MaxLength=80;title.SetBounds(264,397,295,27);Controls.Add(title);
            var tip=new Caption{Text="先选中一个游戏。可填写雷神里的完整名称，清空可恢复默认匹配。"};
            tip.SetBounds(20,433,540,26);Controls.Add(tip);
            launch.CheckedChanged+=delegate {
                string key=names.SelectedItem as string;
                if(loading || key==null)return;
                if(launch.Checked)draft.ManualStart.Remove(key);else draft.ManualStart.Add(key);
            };
            title.TextChanged+=delegate {
                string key=names.SelectedItem as string;
                if(loading || key==null)return;
                if(String.IsNullOrWhiteSpace(title.Text))draft.Links.Remove(key);
                else draft.Links[key]=title.Text.Trim();
            };
            var wait=new Caption{Text="退出后等待",TextAlign=ContentAlignment.MiddleLeft};
            wait.SetBounds(18,476,103,28);Controls.Add(wait);
            delay.DropDownStyle=ComboBoxStyle.DropDownList;
            foreach(var value in Games.Delays)delay.Items.Add(value+" 秒");
            delay.SelectedIndex=Array.IndexOf(Games.Delays,current.Seconds);
            delay.SetBounds(120,477,102,31);Controls.Add(delay);
            var msg=new Caption{Text="等待期间重启游戏会取消暂停。",TextAlign=ContentAlignment.MiddleLeft};
            msg.SetBounds(235,475,315,30);Controls.Add(msg);
            var cancel=ActionButton("取消",322,545,103);cancel.DialogResult=DialogResult.Cancel;CancelButton=cancel;
            save=ActionButton("保存",437,545,123);save.BackColor=Color.FromArgb(0,111,95);
            save.ForeColor=Color.White;AcceptButton=save;
            save.Click+=delegate {
                foreach(var pair in draft.Links)
                    if(!Games.ValidTarget(pair.Value))
                    {MessageBox.Show(this,pair.Key+" 的雷神游戏名至少需要两个文字或数字。","停表助手");return;}
                draft.Seconds=Games.Delays[delay.SelectedIndex];
                if(draft.Count==0 && !draft.Smart)draft.Enabled=false;
                try {draft.Save(Games.FileName);}
                catch(Exception ex){MessageBox.Show(this,"无法保存设置。"+ex.Message,"停表助手");return;}
                Result=draft;DialogResult=DialogResult.OK;Close();
            };
            RefreshList(null);
        }
        async void Scan()
        {
            if(scanning)return;
            scanning=true;save.Enabled=scan.Enabled=smart.Enabled=false;count.Text="正在核对本机安装记录…";
            Catalog found=null;
            try{found=await Task.Run(()=>Catalog.Scan());}catch{}
            if(IsDisposed || Disposing)return;
            scanning=false;save.Enabled=smart.Enabled=true;
            if(found!=null)draft.Library=found;
            RefreshList(null);
            if(found==null)count.Text="扫描未完成，已保留原有名单。";
        }
        void Explain()
        {
            string n=names.SelectedItem as string;
            remove.Enabled=n!=null;
            loading=true;
            title.Enabled=launch.Enabled=n!=null;
            launch.Checked=n!=null && !draft.ManualStart.Contains(n);
            title.Text=n!=null && draft.Links.ContainsKey(n)?draft.Links[n]:"";
            loading=false;
            note.Text=n!=null && draft.AutoName(n)?draft.Library.Items[n].Paths.First():
                "移除后将跳过该进程，重新扫描也不会把它加回来。可以随时恢复。";
        }
        void RefreshList(string selected)
        {
            names.BeginUpdate();names.Items.Clear();
            var keys=draft.Names.Union(draft.Library.Items.Keys.Where(k=>draft.AutoName(k)),StringComparer.OrdinalIgnoreCase)
                .OrderByDescending(k=>draft.AutoName(k)).ThenBy(k=>draft.Title(k));
            foreach(var key in keys)names.Items.Add(key);
            names.EndUpdate();
            if(selected!=null)names.SelectedItem=selected;
            else if(names.Items.Count>0)names.SelectedIndex=0;
            scan.Enabled=draft.Smart&&!scanning;
            int found=draft.Library.Items.Keys.Count(k=>draft.AutoName(k));
            if(!scanning)count.Text="监测 "+draft.Count+" 个进程    ·    已识别 "+found+" 个    ·    已排除 "+draft.Excluded.Count+" 个"+
                (draft.Smart && draft.Library.Errors>0?"    ·    部分目录无法读取":"");
            Explain();
        }
        Button ActionButton(string text,int x,int y,int width)
        {
            var b=new Button{Text=text,FlatStyle=FlatStyle.Flat,BackColor=Color.FromArgb(238,244,247),
                ForeColor=Color.FromArgb(22,45,66),Cursor=Cursors.Hand};
            b.FlatAppearance.BorderSize=0;b.SetBounds(x,y,width,34);Controls.Add(b);return b;
        }
    }
}
