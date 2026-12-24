using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace PauseHelper
{
    public sealed class Patch
    {
        public readonly int W,H;
        public readonly byte[] Mask;
        public readonly bool Red, Light, Pale, Graphite;
        private Patch(int w,int h,byte[] mask,bool red,bool light,bool pale=false,bool graphite=false)
        { W=w; H=h; Mask=mask; Red=red; Light=light; Pale=pale; Graphite=graphite; }

        public static Patch Decode(Rectangle box,string packed,bool red)
        {
            var bytes=Convert.FromBase64String(packed);
            byte[] bits=new byte[box.Width*box.Height];
            for(int i=0;i<bits.Length;i++) bits[i]=(byte)((bytes[i/8]>>(i%8))&1);
            return new Patch(box.Width,box.Height,bits,red,!red);
        }
        // Foreground strokes relative to the flat button background.
        public static Patch Make(Bitmap bmp)
        {
            int w=bmp.Width,h=bmp.Height;
            var d=bmp.LockBits(new Rectangle(0,0,w,h),ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
            byte[] pixels=new byte[w*h*4];
            try { for(int y=0;y<h;y++) Marshal.Copy(IntPtr.Add(d.Scan0,y*d.Stride),pixels,y*w*4,w*4); }
            finally {bmp.UnlockBits(d);}
            int[] sum=new int[3];int count=0,red=0,light=0,pale=0,graphite=0,hover=0;
            for(int i=0;i<w*h;i++)
            {
                int r=pixels[i*4+2],g=pixels[i*4+1],b=pixels[i*4];
                if(r>=164 && r-g>=87 && r-b>=78 && Math.Abs(g-b)<=40) red++;
                if(r>=166 && Math.Abs(r-b)<24 && Math.Abs(r-g)<24) light++;
                // A tinted cursor highlight can make the paused button look blue.
                if(r>=145 && g>=145 && b>=145)pale++;
                if(r>=37 && r<=82 && Math.Abs(r-g)<18 && Math.Abs(r-b)<24)graphite++;
                if(r>=36 && r<=86 && g>=r-12 && g<=r+55 && b>=g-12 && b<=g+70)hover++;
                if(i%w<2 || i%w>=w-2)
                {
                    for(int c=0;c<3;c++) sum[c]+=pixels[i*4+c];
                    count++;
                }
            }
            for(int c=0;c<3;c++) sum[c]/=count;
            byte[] mask=new byte[w*h];
            // The grey timer has a blue glow under the pointer. A difference
            // from the edge colour would mistake that glow for the clock.
            // Restrict the alternative mask to the timer, never a time button.
            if(w==122 && h==34 && hover>w*h*.70 && graphite>w*h*.16)
            {
                for(int i=0;i<mask.Length;i++)
                    mask[i]=(byte)(pixels[i*4]>=125 && pixels[i*4+1]>=125 && pixels[i*4+2]>=115?1:0);
                return new Patch(w,h,mask,false,false,false,true);
            }
            int[] histogram=new int[256];
            for(int i=0;i<w*h;i++)
            {
                int diff=0;
                for(int c=0;c<3;c++) diff=Math.Max(diff,Math.Abs(pixels[i*4+c]-sum[c]));
                mask[i]=(byte)diff;histogram[diff]++;
            }
            int peak=255,n=0;
            for(;peak>0;peak--) { n+=histogram[peak];if(n>=w*h/35)break; }
            int threshold=Math.Max(38,(int)(peak*.32));
            for(int i=0;i<mask.Length;i++) mask[i]=(byte)(mask[i]>=threshold?1:0);
            return new Patch(w,h,mask,red>w*h*.60,light>w*h*.60,pale>w*h*.54,graphite>w*h*.52);
        }
        public double Match(Patch reference)
        {
            if(reference==null || reference.W!=W || reference.H!=H) return 0;
            int total=0;
            for(int i=0;i<Mask.Length;i++) total+=Mask[i]+reference.Mask[i];
            if(total==0) return 0;
            int best=0;
            // Tolerate a one-pixel frame offset. Count all ink, even outside overlap.
            for(int dy=-1;dy<=1;dy++) for(int dx=-1;dx<=1;dx++)
            {
                int same=0;
                for(int y=1;y<H-1;y++)
                {
                    int row=y*W, other=(y+dy)*W+dx;
                    for(int x=1;x<W-1;x++) same+=Mask[row+x]&reference.Mask[other+x];
                }
                best=Math.Max(best,same);
            }
            return (double)best/(total-best);
        }
        private int Ink(int x0,int y0,int x1,int y1)
        {
            int sum=0;
            for(int y=y0;y<=y1;y++) for(int x=x0;x<=x1;x++) sum+=Mask[y*W+x];
            return sum;
        }
        internal bool ChangedDigits(Patch latest)
        {
            if(latest==null || latest.W!=W || latest.H!=H)return false;
            int a=Ink(0,0,W-1,H-1),b=latest.Ink(0,0,W-1,H-1);
            return a>=35 && b>=35 && a<W*H*.65 && b<W*H*.65 &&
                Match(this)>.8 && latest.Match(latest)>.8 && Match(latest)<.93;
        }
        private bool Colon(int x,int y)
        {
            return Ink(x,y,x+3,y+3)>=5 && Ink(x,y+7,x+3,y+10)>=5 &&
                Ink(x,y+4,x+3,y+6)<=2;
        }
        public bool Timer()
        {
            if((!Red && !Graphite) || W!=122 || H!=34 || Ink(0,0,121,33)>1050) return false;
            // Read the two colons and three digit groups. Never match a fixed time.
            if(Ink(17,9,43,25)<38 || Ink(51,9,70,25)<38 || Ink(79,9,105,25)<38) return false;
            for(int y=10;y<=13;y++)
                for(int x=43;x<=48;x++)
                    for(int gap=26;gap<=30;gap++)
                        if(Colon(x,y) && Colon(x+gap,y)) return true;
            return false;
        }
    }
    public sealed class Reading
    {
        public static readonly Rectangle GameBox=new Rectangle(297,389,122,34);
        public static readonly Rectangle TimeBox=new Rectangle(939,13,70,24);
        public static readonly Rectangle LowerTimeBox=new Rectangle(939,18,70,24);
        public static readonly Rectangle SecondsBox=new Rectangle(882,12,24,26);
        public static readonly Rectangle TitleBox=new Rectangle(389,89,234,34);
        public Patch Game,Time,LowerTime,Title,Seconds;
    }
    public sealed class Profile
    {
        private static readonly Patch start=Patch.Decode(Reading.GameBox,Glyphs.Start,false);
        private static readonly Patch resume=Patch.Decode(Reading.TimeBox,Glyphs.Resume,false);
        private static readonly Patch pause=Patch.Decode(Reading.TimeBox,Glyphs.Pause,true);
        public void Identify(Reading seen,out Label game,out Label time)
        {
            game=time=Label.Unknown;
            if(seen==null) return;
            if(seen.Game.Timer()) game=Label.Active;
            else if(seen.Game.Light && seen.Game.Match(start)>=.78) game=Label.Idle;
            time=ClassifyTime(seen.Time);
            if(time==Label.Unknown)time=ClassifyTime(seen.LowerTime);
        }
        private static Label ClassifyTime(Patch b)
        {
            if(b==null)return Label.Unknown;
            if(b.Red && b.Match(pause)>=.85)return Label.Active;
            if(b.Light && b.Match(resume)>=.78)return Label.Idle;
            // Readback only. This path cannot authorise a click on a coloured button.
            if(!b.Red && b.Pale)
            {
                double r=b.Match(resume);
                if(r>=.62 && r-b.Match(pause)>=.14)return Label.Idle;
            }
            return Label.Unknown;
        }
    }
}
