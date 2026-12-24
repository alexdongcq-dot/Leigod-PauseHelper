using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Threading;
using Windows.Globalization;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage.Streams;
using Windows.Foundation;
using Rectangle=System.Drawing.Rectangle;
using Point=System.Drawing.Point;
using PixelFormat=System.Drawing.Imaging.PixelFormat;
using Size=System.Drawing.Size;

namespace PauseHelper
{
    // Local Windows OCR, using only the title and the left-hand game list.
    internal static class GameText
    {
        [ThreadStatic] static OcrEngine engine;
        static OcrResult Recognize(Bitmap source,Rectangle box,int scale,StartDeadline deadline,bool keepShading=false)
        {
            if(!deadline.InTime)return null;
            if(engine==null)engine=OcrEngine.TryCreateFromLanguage(new Language("zh-CN"))??OcrEngine.TryCreateFromUserProfileLanguages();
            if(engine==null)return null;
            const int pad=30;
            int w=box.Width*scale+2*pad,h=box.Height*scale+2*pad;
            using(var b=new Bitmap(w,h,PixelFormat.Format32bppArgb))
            {
                using(var g=Graphics.FromImage(b))
                {
                    g.InterpolationMode=System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                    g.Clear(Color.Black);
                    g.DrawImage(source,new Rectangle(pad,pad,w-2*pad,h-2*pad),box,GraphicsUnit.Pixel);
                }
                var data=b.LockBits(new Rectangle(0,0,w,h),ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
                var buf=new byte[w*h*4];
                try{Marshal.Copy(data.Scan0,buf,0,buf.Length);}finally{b.UnlockBits(data);}
                for(int i=0;i<buf.Length;i+=4)
                {
                    int lum=Math.Min(buf[i],Math.Min(buf[i+1],buf[i+2]));
                    byte v=keepShading?(byte)(255-lum):(byte)Math.Max(0,Math.Min(255,358-lum*2));
                    buf[i]=buf[i+1]=buf[i+2]=v;buf[i+3]=255;
                }
                using(var writer=new DataWriter())
                {
                    writer.WriteBytes(buf);
                    using(var photo=SoftwareBitmap.CreateCopyFromBuffer(writer.DetachBuffer(),BitmapPixelFormat.Bgra8,w,h,BitmapAlphaMode.Ignore))
                    {
                        var operation=engine.RecognizeAsync(photo);
                        var info=(IAsyncInfo)operation;
                        while(info.Status==AsyncStatus.Started)
                        {
                            if(!deadline.InTime){info.Cancel();return null;}
                            Thread.Sleep(3);
                        }
                        try{return info.Status==AsyncStatus.Completed?operation.GetResults():null;}
                        finally{info.Close();}
                    }
                }
            }
        }
        // The adjacent English subtitle uses a smaller font. Cut only where
        // both a visible gap and the reduction in glyph height are present.
        static int Width(Bitmap source)
        {
            int left=-1,tallest=0,gap=0;
            int[] heights=new int[510];
            for(int x=0;x<heights.Length;x++)
            {
                int a=100,b=-1;
                for(int y=85;y<124;y++)
                {
                    Color c=source.GetPixel(x+389,y);
                    if(Math.Min(c.R,Math.Min(c.G,c.B))<140)continue;
                    a=Math.Min(a,y);b=y;
                }
                heights[x]=Math.Max(0,b-a+1);
            }
            for(int x=0;x<heights.Length;x++)
            {
                if(heights[x]==0){gap++;continue;}
                if(left<0)left=x;
                if(gap>=10 && x-left>=45 && tallest>=17)
                {
                    int max=0;
                    for(int k=x;k<Math.Min(x+60,heights.Length);k++)max=Math.Max(max,heights[k]);
                    if(max>0 && max<=tallest*.73)return x-3;
                }
                tallest=Math.Max(tallest,heights[x]);gap=0;
            }
            return heights.Length;
        }
        internal static bool Heading(Bitmap surface,Games g,string key,StartDeadline deadline)
        {
            try
            {
                var box=new Rectangle(389,85,Width(surface),40);
                var result=Recognize(surface,box,3,deadline);
                return result!=null && g.TargetMatches(key,result.Text);
            }
            catch{return false;}
        }
        internal static int Row(Bitmap surface,Games g,string key,StartDeadline deadline)
        {
            // Unselected rows use softer text. Preserve shading on alternate
            // passes without relaxing title, edition or duplicate checks.
            int hit=ReadRows(surface,g,key,deadline,3,false);
            if(hit==0)hit=ReadRows(surface,g,key,deadline,2,true);
            if(hit==0)hit=ReadRows(surface,g,key,deadline,4,false);
            if(hit==0)hit=ReadRows(surface,g,key,deadline,2,false);
            if(hit==0)hit=ReadRows(surface,g,key,deadline,4,true);
            return hit;
        }
        static int ReadRows(Bitmap surface,Games g,string key,StartDeadline deadline,int scale,bool keepShading)
        {
            try
            {
                int hit=0;
                var box=new Rectangle(59,291,170,454);
                var result=Recognize(surface,box,scale,deadline,keepShading);
                if(result==null)return 0;
                foreach(var line in result.Lines)
                {
                    if(!g.TargetMatches(key,line.Text) || line.Words.Count==0)continue;
                    var r=line.Words[0].BoundingRect;
                    int y=box.Y+(int)Math.Round((r.Y+r.Height*.5-30)/scale);
                    if(r.X>30+22*scale || y<299 || y>738 || r.Height<6*scale || r.Height>26*scale)continue;
                    if(hit!=0 && Math.Abs(hit-y)>7)return -1;
                    hit=y;
                }
                return hit;
            }
            catch{return 0;}
        }
    }
}
