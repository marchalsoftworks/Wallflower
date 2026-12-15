namespace IIgsWallpaperStudio;
internal static partial class CreativeFilters
{
    private static byte[] PrintDots(byte[] src,int w,int h,int channel)
    {
        var dst=new byte[src.Length];
        // Anchor the screen to the framing so preview and full renders share a pitch.
        double pitch= Math.Max(3,Math.Max(w,h)/(channel switch {0=>78d,1=>66d,2=>63d,3=>48d,_=>62d}));
        var rng=new Random(502);
        for(int i=0;i<src.Length;i+=4)
        {
            double x=(i/4%w+.5)/pitch, y=(i/4/w+.5)/pitch, l=Luma(src,i);
            double u=.707107*(x+y),v=.707107*(x-y);
            double Dot(double a,double b,double ink)
            {
                a-=Math.Round(a); b-=Math.Round(b);
                double r=Math.Sqrt(Math.Clamp(ink,0,1)/Math.PI);
                return Math.Clamp(.5+(r-Math.Sqrt(a*a+b*b))*pitch,0,1);
            }
            for(int c=0;c<3;c++)
            {
                double value=src[i+c],tone=1-l/255;
                if (channel == 4) tone = Math.Pow(tone, 1.28);
                double mono=tone>.5?1-Dot(u+.5,v+.5,1-tone):Dot(u,v,tone);
                double color=channel switch {
                    0=>255*(1-mono),
                    1=>.58*value+107*(1-Dot(.94*x+.342*y+c*.16,.94*y-.342*x+c*.11,1-value/255)),
                    2=>l<59?value*.40: .42*value+148*(1-Dot(.966*x-.259*y+c*.12,.259*x+.966*y,Math.Clamp(1.06*(1-value/255),0,1))),
                    3=>l<55?value*.14:(l+1.55*(value-l)+12)*(1-.88*Dot(u,v,.08+.34*tone)),
                    _=>22+(c switch {0=>169,1=>204,_=>228})*(1-mono)
                };
                dst[i+c]=Byte(color);
            }
            if(channel==4){
                int grain=rng.Next(-10,11);
                for(int c=0;c<3;c++)dst[i+c]=Byte(dst[i+c]+grain);
            }
            dst[i+3]=src[i+3];
        }
        return dst;
    }

    private static byte[] WatercolorWash(byte[] source, int width, int height)
    {
        double scale = Math.Min(1, 180d / Math.Max(width, height));
        int washWidth = Math.Max(1, (int)Math.Round(width * scale));
        int washHeight = Math.Max(1, (int)Math.Round(height * scale));
        var reduced = Downsample(source, width, height, washWidth, washHeight);
        var washes = Upsample(Smooth(reduced, washWidth, washHeight, 3, 132),
            washWidth, washHeight, width, height, false);
        var pigment = Smooth(source, width, height, 3, 100);
        var output = new byte[source.Length];
        for (int i = 0; i < source.Length; i += 4)
        {
            double tone = Luma(source, i);
            double localTone = Luma(pigment, i);
            double broadTone = Luma(washes, i);
            double outline = Math.Clamp((localTone - tone - 11) / 56, 0, .75);
            double pooling = Math.Clamp((broadTone - localTone - 5) / 6, 0, 16);
            double highlight = Math.Clamp((localTone - broadTone) * .36, 0, 16);
            for (int c = 0; c < 3; c++)
            {
                double wash = .64 * pigment[i + c] + .36 * washes[i + c];
                double paper = c == 0 ? 225 : c == 1 ? 244 : 255;
                double value = .83 * wash + .17 * paper - pooling + highlight;
                output[i + c] = Byte(value * (1 - outline));
            }
            output[i + 3] = source[i + 3];
        }
        return output;
    }

    private static byte[] Painted(byte[] src,int w,int h,int f)
    {
        if (f == 4) return WatercolorWash(src, w, h);
        if(f==9)return Mosaic.Apply(src,w,h,false,4);
        if(f==8)return InkDrawing.Apply(Smooth(src,w,h,2,82),w,h);
        if(f==1||f==2)return Stylize(src,w,h,f==1?196:83,f);
        var wash=Smooth(src,w,h,3,85);
        var dst=new byte[src.Length];
        var rng=new Random(53);
        for(int i=0;i<src.Length;i+=4){
            double l=Luma(src,i),m=Luma(wash,i),grain=rng.Next(-7,8);
            double edge=Math.Max(0,m-l);
            for(int c=0;c<3;c++){
                double a=src[i+c],b=wash[i+c];
                dst[i+c]=Byte(f switch {
                    3=>1.2*(l-110)+110+1.48*(a-l)-edge,
                    5=>128+1.09*(l-128)-.6*edge+grain*.55,
                    6=>.36*a+.52*l+12+grain+(c-1)*Math.Min(39,l*.28),
                    7=>255-.8*a-.2*b+(1-c)*15+grain*.4,
                    _=>a
                });
            }
            dst[i+3]=src[i+3];
        }
        return dst;
    }
}
