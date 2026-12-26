using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;

namespace Negar
{
    // Only automatic discovery uses these scores. No filters are applied to the photo.
    internal sealed class PhotoReview
    {
        public double Quiet;
        public bool Night;
        public Size Pixels;
        const int W=160,H=96;

        public static PhotoReview Analyze(Image source,Size[] displays,Framing mode)
        {
            var result=new PhotoReview{Pixels=source.Size,Quiet=1,Night=true};
            // Reuse a single source decode across the distinct display shapes.
            foreach(var screen in displays.GroupBy(d=>Math.Round(d.Width/(double)d.Height,2)).Select(g=>g.First()))
            {
                RectangleF crop=mode==Framing.Fill ? Desktop.CenterCrop(source.Size,screen) :
                    new RectangleF(0,0,source.Width,source.Height);
                using(var small=new Bitmap(W,H,PixelFormat.Format24bppRgb))
                {
                    using(var g=Graphics.FromImage(small))
                    using(var attributes=new ImageAttributes())
                    {
                        attributes.SetWrapMode(WrapMode.TileFlipXY);
                        g.InterpolationMode=InterpolationMode.HighQualityBilinear;
                        g.PixelOffsetMode=PixelOffsetMode.Half;
                        g.DrawImage(source,new Rectangle(0,0,W,H),crop.X,crop.Y,crop.Width,crop.Height,GraphicsUnit.Pixel,attributes);
                    }
                    result.Measure(small);
                }
            }
            return result;
        }

        void Measure(Bitmap image)
        {
            var light=new int[W,H];
            double mean=0,sky=0,dark=0,bright=0;
            for(int y=0;y<H;y++)
            for(int x=0;x<W;x++)
            {
                Color p=image.GetPixel(x,y);
                int l=(54*p.R+183*p.G+19*p.B)>>8;
                light[x,y]=l;
                mean+=l;
                if(y<H/3) sky+=l;
                if(l<92) dark++;
                if(l>166) bright++;
            }
            const double count=W*H;
            // A tagged night photo also needs a dark sky and substantial dark area.
            Night &= (mean/count<96 && sky*3/count<104 && dark/count>0.56 && bright/count<0.18)
                || (sky*3/count<55 && dark/count>0.46 && mean/count<120);

            // Approximate label-sized tiles in the final crop. Combine local edges,
            // luminance spread and the fraction too light for white icon text.
            double total=0,weights=0;
            for(int y=0;y<H;y+=8)
            for(int x=0;x<W;x+=8)
            {
                double sum=0,squares=0,edges=0,glare=0;
                for(int j=y;j<y+8;j++)
                for(int i=x;i<x+8;i++)
                {
                    int l=light[i,j];
                    sum+=l;squares+=l*l;
                    if(i>0)edges+=Math.Abs(l-light[i-1,j]);
                    if(j>0)edges+=Math.Abs(l-light[i,j-1]);
                    glare+=Math.Max(0,Math.Min(1,(l-110)/100.0));
                }
                double spread=Math.Sqrt(Math.Max(0,squares/64-sum*sum/4096));
                double weight=x<W/4 ? 8 : x<W/2 ? 2 : 1;
                total+=weight*(0.43*Math.Min(1,edges/(128*23))+
                    0.30*Math.Min(1,spread/38)+0.27*glare/64);
                weights+=weight;
            }
            Quiet=Math.Min(Quiet,1-total/weights);
        }
    }
}
