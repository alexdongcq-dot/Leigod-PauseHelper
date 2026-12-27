using System;
using System.Drawing;
using System.Collections.Generic;
using System.Windows.Forms;
using Caption=System.Windows.Forms.Label;

namespace PauseHelper
{
    internal class Dashboard : Form
    {
        protected readonly Color ink=Color.FromArgb(22,45,66), muted=Color.FromArgb(68,87,106),
            accent=Color.FromArgb(0,111,95), warn=Color.FromArgb(162,68,18);
        protected CheckBox automatic,login,exitMode,startMode;
        protected Caption startState;
        protected Button manage,cancelExit;
        protected Caption summary,mode,history,gameState,timeState,exitState,library,channel;
        private readonly Panel page=new Panel();
        private readonly List<Action<float>> layout=new List<Action<float>>();
        private Size normalPage;
        private float zoom=1;
        protected Dashboard()
        {
            SuspendLayout();
            Text="停表助手  3.9.1   |   雷神加速器";
            Font=new Font("Microsoft YaHei UI",9f);
            StartPosition=FormStartPosition.Manual;
            FormBorderStyle=FormBorderStyle.FixedSingle;
            MaximizeBox=true;
            AutoScaleDimensions=new SizeF(96,96);
            AutoScaleMode=AutoScaleMode.Dpi;
            BackColor=Color.FromArgb(241,246,249);
            ClientSize=new Size(470,639);
            page.Size=ClientSize;
            Controls.Add(page);
            var head=Box(0,0,470,74,ink);
            TextAt(head,"停表助手",18,7,210,34,15,Color.White,true);
            channel=TextAt(head,"后台暂停与智能游戏识别",20,40,308,24,9,Color.FromArgb(197,220,230),false);
            mode=TextAt(head,"自动暂停",345,19,106,36,10,Color.White,true);
            mode.BackColor=accent;
            mode.TextAlign=ContentAlignment.MiddleCenter;
            var states=Box(15,88,440,112,Color.White);
            TextAt(states,"游戏加速",14,8,184,25,9,muted,false);
            TextAt(states,"右上角时长按钮",228,8,192,25,9,muted,false);
            gameState=TextAt(states,"检查中",12,33,198,35,13,ink,true);
            timeState=TextAt(states,"检查中",226,33,198,35,13,ink,true);
            summary=TextAt(states,"正在检查雷神窗口…",14,70,418,34,9,muted,false);
            var start=Box(15,210,440,67,Color.White);
            startMode=new CheckBox{Text="启动游戏后自动加速",ForeColor=ink,Font=new Font(Font.FontFamily,10,FontStyle.Bold)};
            startMode.SetBounds(16,4,280,31);start.Controls.Add(startMode);
            startState=TextAt(start,"正在检查游戏进程…",14,34,414,26,9,muted,false);
            startState.AutoEllipsis=true;
            var games=Box(15,287,440,112,Color.White);
            exitMode=new CheckBox{Text="退出游戏后自动暂停时长",ForeColor=ink,Font=new Font(Font.FontFamily,10,FontStyle.Bold)};
            exitMode.SetBounds(16,8,287,32);games.Controls.Add(exitMode);
            manage=new Button{Text="管理游戏",BackColor=accent,ForeColor=Color.White,FlatStyle=FlatStyle.Flat,Cursor=Cursors.Hand};
            manage.FlatAppearance.BorderSize=0;manage.SetBounds(319,7,105,30);start.Controls.Add(manage);
            exitState=TextAt(games,"",14,45,410,26,9,ink,false);
            exitState.AutoEllipsis=true;
            library=TextAt(games,"正在检查本机游戏库…",14,75,299,26,9,muted,false);
            cancelExit=new Button{Text="取消本次",Visible=false,FlatStyle=FlatStyle.Flat,ForeColor=warn,Cursor=Cursors.Hand};
            cancelExit.SetBounds(319,73,105,30);games.Controls.Add(cancelExit);
            var options=Box(15,411,440,135,Color.White);
            automatic=new CheckBox {Text="停止加速后自动点击「暂停时长」",ForeColor=ink,
                Font=new Font(Font.FontFamily,10,FontStyle.Bold)};
            automatic.SetBounds(16,7,413,31);
            options.Controls.Add(automatic);
            login=new CheckBox {Text="登录 Windows 后在系统托盘启动",ForeColor=ink,
                Font=new Font(Font.FontFamily,10,FontStyle.Bold)};
            login.SetBounds(16,42,413,31);
            options.Controls.Add(login);
            TextAt(options,"登录雷神后点「－」最小化。助手会在后台处理启停，完成后恢复最小化。收到暂停未确认提醒时，请核对雷神右上角。",14,76,411,50,9,muted,false);
            TextAt(page,"最近提示",16,555,160,24,9,ink,true);
            history=TextAt(page,"请将游戏加入雷神左侧「我的加速」，保持雷神已登录。",16,583,436,52,9,muted,false);
            history.TextAlign=ContentAlignment.TopLeft;
            ResumeLayout(false);
        }
        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            normalPage=page.Size;
            RememberLayout(page);
            FitPage();
            var a=Screen.PrimaryScreen.WorkingArea;
            Location=new Point(Math.Max(a.Left,a.Right-Width-20),a.Top+Math.Max(0,Math.Min(44,a.Height-Height)));
            try
            {
                var client=Client.ForPreview();
                if(client==null) return;
                var r=client.Bounds;
                a=Screen.FromRectangle(r).WorkingArea;
                int y=Math.Max(a.Top,Math.Min(a.Bottom-Height,r.Top));
                Point[] choices={new Point(r.Right+14,y),new Point(r.Left-Width-14,y),
                    new Point(a.Right-Width-16,a.Bottom-Height-16),new Point(a.Left+16,a.Top+20),
                    new Point(a.Right-Width-16,a.Top+20),new Point(a.Left+16,a.Bottom-Height-16)};
                foreach(var p in choices)
                {
                    var box=new Rectangle(p,Size);
                    if(a.Contains(box) && !client.WouldCoverButtons(box)) { Location=p;break; }
                }
            }
            catch { /* Initial placement is optional. The regular scan reports availability. */ }
        }
        // Keep the DPI-scaled baseline. Repeated maximize/restore must not accumulate rounding.
        private void RememberLayout(Control parent)
        {
            foreach(Control control in parent.Controls)
            {
                Rectangle r=control.Bounds;
                Font original=control.Font;
                Font enlarged=null;
                layout.Add(delegate(float factor) {
                    Font previous=enlarged;
                    enlarged=factor==1?null:new Font(original.FontFamily,original.Size*factor,original.Style);
                    control.Font=enlarged??original;
                    if(previous!=null)previous.Dispose();
                    control.Bounds=Rectangle.Round(new RectangleF(r.X*factor,r.Y*factor,r.Width*factor,r.Height*factor));
                });
                control.Disposed+=delegate {if(enlarged!=null)enlarged.Dispose();};
                RememberLayout(control);
            }
        }
        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            FitPage();
        }
        private void FitPage()
        {
            if(normalPage.IsEmpty || WindowState==FormWindowState.Minimized ||
                ClientSize.Width<=0 || ClientSize.Height<=0)return;
            float factor=WindowState==FormWindowState.Maximized?
                Math.Min(2,Math.Min((float)ClientSize.Width/normalPage.Width,
                    (float)ClientSize.Height/normalPage.Height)):1;
            SuspendLayout();
            try
            {
                if(factor!=zoom)
                {
                    zoom=factor;
                    page.Size=Size.Round(new SizeF(normalPage.Width*factor,normalPage.Height*factor));
                    foreach(var apply in layout)apply(factor);
                }
                page.Location=new Point(Math.Max(0,(ClientSize.Width-page.Width)/2),
                    Math.Max(0,(ClientSize.Height-page.Height)/2));
            }
            finally {ResumeLayout();}
        }
        protected static void EnsureReachable(Form window)
        {
            if(window.WindowState!=FormWindowState.Normal)return;
            var area=Screen.FromRectangle(window.Bounds).WorkingArea;
            int x=Math.Max(area.Left,Math.Min(window.Left,area.Right-window.Width));
            int y=Math.Max(area.Top,Math.Min(window.Top,area.Bottom-window.Height));
            if(x!=window.Left || y!=window.Top)window.Location=new Point(x,y);
        }
        private Panel Box(int x,int y,int w,int h,Color color)
        {
            var panel=new Panel{BackColor=color};panel.SetBounds(x,y,w,h);page.Controls.Add(panel);return panel;
        }
        private Caption TextAt(Control p,string text,int x,int y,int w,int h,float size,Color c,bool bold)
        {
            var label=new Caption{Text=text,ForeColor=c,Font=new Font(Font.FontFamily,size,
                bold?FontStyle.Bold:FontStyle.Regular),TextAlign=ContentAlignment.MiddleLeft};
            label.SetBounds(x,y,w,h);p.Controls.Add(label);return label;
        }
        protected void Display(Label g,Label t)
        {
            gameState.Text=g==Label.Active ? "正在加速" : g==Label.Idle ? "未加速" : "未识别";
            timeState.Text=t==Label.Active ? "暂停时长" : t==Label.Idle ? "开启时长" : "未识别";
            gameState.ForeColor=g==Label.Unknown ? muted:ink;
            timeState.ForeColor=t==Label.Active ? warn:t==Label.Idle ? accent:muted;
        }
    }
}
