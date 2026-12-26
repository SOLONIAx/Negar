using System;
using System.Drawing.Imaging;

namespace Negar
{
    // A value type keeps a dialog edit or in-flight render independent of saved settings.
    public struct Adjustments
    {
        public int Brightness, Contrast, Saturation, Warmth;

        static int Limit(int value) { return Math.Min(100,Math.Max(-100,value)); }
        public Adjustments Clamped()
        {
            return new Adjustments { Brightness=Limit(Brightness), Contrast=Limit(Contrast),
                Saturation=Limit(Saturation), Warmth=Limit(Warmth) };
        }

        public void Configure(ImageAttributes attributes)
        {
            if(Brightness==0 && Contrast==0 && Saturation==0 && Warmth==0)return;
            // Windows color matrices multiply row vectors. Mix toward Rec.709
            // luminance, contrast around mid-gray, then offset red/blue equally.
            float contrast=1+Contrast*.008f, saturation=1+Saturation*.01f;
            float offset=.5f*(1-contrast)+Brightness*.0035f, shift=Warmth*.0018f;
            float gray=(1-saturation)*contrast, color=saturation*contrast;
            float r=.2126f*gray, g=.7152f*gray, b=.0722f*gray;
            var matrix=new ColorMatrix(new[]{
                new[]{r+color,r,r,0,0},
                new[]{g,g+color,g,0,0},
                new[]{b,b,b+color,0,0},
                new[]{0f,0f,0f,1f,0f},
                new[]{offset+shift,offset,offset-shift,0,1}
            });
            attributes.SetColorMatrix(matrix);
        }
    }
}
