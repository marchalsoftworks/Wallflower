using System.Windows.Media;
using System.Windows.Media.Imaging;
namespace IIgsWallpaperStudio;

// Creative effects are source preprocessing only; no change to native palette or APF encoding.
internal static partial class CreativeFilters
{
    private static byte Byte(double value)=>(byte)Math.Clamp((int)Math.Round(value),0,255);
    private static double Luma(byte[] pixels,int i)=>.0722*pixels[i]+.7152*pixels[i+1]+.2126*pixels[i+2];
    private static byte[] Sunflower(byte[] src,int w,int h,int filter)
    {
        // Broad shapes, saturated garden colors and simplified ink contours.
        if(filter==1) return Stylize(src,w,h,224,1,true);
        if(filter==2) return Stylize(src,w,h,96,2,true);
        if(filter==4) return Stylize(src,w,h,540,4,true);
        if(filter==9) return Mosaic.Apply(src,w,h,true);
        if(filter==8)
        {
            double scale=Math.Min(1,360.0/Math.Max(w,h));
            int a=Math.Max(1,(int)(w*scale)),b=Math.Max(1,(int)(h*scale));
            var reduced=Downsample(src,w,h,a,b);
            var ink=InkDrawing.Apply(Smooth(Smooth(reduced,a,b,2,110),a,b,2,88),a,b);
            return Upsample(ink,a,b,w,h,false);
        }
        var paper=filter==6?Smooth(src,w,h,3,100):src;
        var dst=filter==6?Tone(paper,w,h,true):new byte[src.Length];
        var blur=filter==3?Smooth(src,w,h,2,65):src;
        for(int i=0;i<src.Length;i+=4)
        {
            double l=Luma(src,i);
            int x=i/4%w,y=i/4/w;
            int margin=Math.Min(Math.Min(x,w-1-x),Math.Min(y,h-1-y));
            for(int c=0;c<3;c++)
            {
                double v=src[i+c];
                dst[i+c]=Byte(filter switch
                {
                    3 => 125+1.13*(l-128)+1.23*(v-l)+1.1*(v-blur[i+c]),
                    5 => 128+1.15*(.32*src[i+2]+.62*src[i+1]+.06*src[i]-128),
                    6 => margin<Math.Min(w,h)*.005 ? 168+36*c :
                         .72*dst[i+c]+.28*paper[i+c]+(c==0?-10:5),
                    7 => 128+1.14*(127-v)+.16*(l-v),
                    _ => throw new ArgumentOutOfRangeException(nameof(filter))
                });
            }
        }
        return dst;
    }
    private static byte[] Pixels(BitmapSource image)
    {
        var bmp=new FormatConvertedBitmap(image,PixelFormats.Bgra32,null,0);
        var data=new byte[checked(bmp.PixelWidth*bmp.PixelHeight*4)];bmp.CopyPixels(data,bmp.PixelWidth*4,0);return data;
    }
    private static BitmapSource Bitmap(int w,int h,byte[] data,double dpiY=96)
    { var result=BitmapSource.Create(w,h,96,dpiY,PixelFormats.Bgra32,null,data,w*4);result.Freeze();return result; }
    public static BitmapSource AspectCorrect(BitmapSource image)=>Bitmap(image.PixelWidth,image.PixelHeight,Pixels(image),48);
    public static BitmapSource Resize(BitmapSource source,int fit)
    {
        // Keep the tested legacy stretch behavior bit-for-bit. Fit/crop operate in
        // the displayed 640x400 coordinate system, correcting the 2:1 pixel height.
        if(fit==2)return ImageConverter.Convert(source,2,1,0,24);
        int sw=source.PixelWidth,sh=source.PixelHeight; const int w=640,h=200;
        var src=Pixels(source);var dst=new byte[w*h*4];
        double scale=fit==0?Math.Max(640.0/sw,400.0/sh):Math.Min(640.0/sw,400.0/sh);
        double ox=(640-sw*scale)/2,oy=(400-sh*scale)/2;
        for(int y=0;y<h;y++)for(int x=0;x<w;x++){
            double fx=(x+.5-ox)/scale-.5,fy=((y+.5)*2-oy)/scale-.5;int i=(y*w+x)*4;dst[i+3]=255;
            if(fx<-.5||fx>sw-.5||fy<-.5||fy>sh-.5)continue;
            fx=Math.Clamp(fx,0,sw-1);fy=Math.Clamp(fy,0,sh-1);
            int x0=(int)fx,y0=(int)fy,x1=Math.Min(sw-1,x0+1),y1=Math.Min(sh-1,y0+1);
            double a=fx-x0,b=fy-y0;
            for(int c=0;c<3;c++)dst[i+c]=Byte((1-b)*((1-a)*src[(y0*sw+x0)*4+c]+a*src[(y0*sw+x1)*4+c])+b*((1-a)*src[(y1*sw+x0)*4+c]+a*src[(y1*sw+x1)*4+c]));
        }
        return Bitmap(w,h,dst);
    }
    // Style the photograph BEFORE fitting it to the IIgs screen. Limit working
    // resolution to keep the local filters practical on ordinary Windows PCs.
    internal static bool UsesNeutralPalette(int filter, double strength, int channel) =>
        strength >= 1 && (filter is 5 or 8 || (filter == 10 && channel == 0));

    public static BitmapSource Apply(BitmapSource source,int filter,double strength,int channel=0)
    {
        strength=Math.Clamp(strength,0,1);
        if(filter<=0||strength==0)return source;
        if(filter==7 && channel==0)return Invert(source,strength);
        if(filter>10)throw new ArgumentOutOfRangeException(nameof(filter));
        double scale=Math.Min(1,1600.0/Math.Max(source.PixelWidth,source.PixelHeight));
        BitmapSource working=source;
        if(scale<1){var resized=new TransformedBitmap(source,new ScaleTransform(scale,scale));resized.Freeze();working=resized;}
        int w=working.PixelWidth,h=working.PixelHeight;
        var src=Pixels(working);
        byte[] effect = filter == 10 ? PrintDots(src,w,h,channel) : channel switch
        {
            1 => Sunflower(src, w, h, filter),
            4 => Painted(src,w,h,filter),
            2 or 3 => ReferenceStyle(src, w, h, filter, channel == 3),
            _ => filter switch {
            1=>Stylize(src,w,h,288,1),
            2=>Stylize(src,w,h,144,2),
            3=>ColorBoost(src,w,h),
            4=>Stylize(src,w,h,900,4),
            5=>Tone(src,w,h,false),
            6=>Tone(src,w,h,true),
            8=>InkDrawing.Apply(src,w,h),
            9=>Mosaic.Apply(src,w,h),
            _=>throw new ArgumentOutOfRangeException(nameof(filter))
            }
        };
        for(int i=0;i<src.Length;i+=4){for(int c=0;c<3;c++)effect[i+c]=Byte(src[i+c]+(effect[i+c]-src[i+c])*strength);effect[i+3]=src[i+3];}
        return Bitmap(w,h,effect);
    }
    private static BitmapSource Invert(BitmapSource source, double strength)
    {
        var pixels = Pixels(source);
        for (int i = 0; i < pixels.Length; i += 4)
        {
            for (int channel = 0; channel < 3; channel++)
            {
                int value = pixels[i + channel];
                pixels[i + channel] = Byte(value + (255 - 2 * value) * strength);
            }
        }
        return Bitmap(source.PixelWidth, source.PixelHeight, pixels);
    }

    // Box resampling to a deliberate artistic grid; unlike SHR pixel positions,
    // these are ordinary square pixels in the source image's aspect ratio.
    private static byte[] Downsample(byte[] src,int w,int h,int dw,int dh)
    {
        var dst=new byte[dw*dh*4];
        for(int y=0;y<dh;y++)for(int x=0;x<dw;x++){
            int x0=x*w/dw,x1=Math.Max(x0+1,(x+1)*w/dw),y0=y*h/dh,y1=Math.Max(y0+1,(y+1)*h/dh);
            int b=0,g=0,r=0,n=0;
            for(int sy=y0;sy<y1;sy++)for(int sx=x0;sx<x1;sx++){
                int i=(sy*w+sx)*4;b+=src[i];g+=src[i+1];r+=src[i+2];n++;
            }
            int j=(y*dw+x)*4;dst[j]=(byte)(b/n);dst[j+1]=(byte)(g/n);dst[j+2]=(byte)(r/n);dst[j+3]=255;
        }return dst;
    }
    private static byte[] Upsample(byte[] src,int sw,int sh,int w,int h,bool nearest)
    {
        var dst=new byte[w*h*4];
        for(int y=0;y<h;y++)for(int x=0;x<w;x++){
            int j=(y*w+x)*4;dst[j+3]=255;
            if(nearest){int i=((y*sh/h)*sw+x*sw/w)*4;for(int c=0;c<3;c++)dst[j+c]=src[i+c];continue;}
            double fx=Math.Clamp((x+.5)*sw/w-.5,0,sw-1),fy=Math.Clamp((y+.5)*sh/h-.5,0,sh-1);
            int x0=(int)fx,y0=(int)fy,x1=Math.Min(sw-1,x0+1),y1=Math.Min(sh-1,y0+1);double a=fx-x0,b=fy-y0;
            for(int c=0;c<3;c++)dst[j+c]=Byte((1-b)*((1-a)*src[(y0*sw+x0)*4+c]+a*src[(y0*sw+x1)*4+c])+b*((1-a)*src[(y1*sw+x0)*4+c]+a*src[(y1*sw+x1)*4+c]));
        }return dst;
    }
    // Range-aware smoothing flattens photographic grain without blurring across
    // strong edges. No generative model, internet connection or learned assets.
    private static byte[] Smooth(byte[] src,int w,int h,int radius,double sigma)
    {
        var dst=new byte[src.Length];var range=new double[766];
        for(int i=0;i<range.Length;i++)range[i]=Math.Exp(-i*i/(6*sigma*sigma));
        for(int y=0;y<h;y++)for(int x=0;x<w;x++){
            int i=(y*w+x)*4;double b=0,g=0,r=0,weight=0;
            for(int dy=-radius;dy<=radius;dy++)for(int dx=-radius;dx<=radius;dx++){
                int j=(Math.Clamp(y+dy,0,h-1)*w+Math.Clamp(x+dx,0,w-1))*4;
                int distance=Math.Abs(src[i]-src[j])+Math.Abs(src[i+1]-src[j+1])+Math.Abs(src[i+2]-src[j+2]);
                double a=range[distance]/(1+dx*dx+dy*dy);weight+=a;b+=a*src[j];g+=a*src[j+1];r+=a*src[j+2];
            }
            dst[i]=Byte(b/weight);dst[i+1]=Byte(g/weight);dst[i+2]=Byte(r/weight);dst[i+3]=src[i+3];
        }return dst;
    }
    // Artistic palettes sampled and consolidated from the supplied style references.
    // These are modern image colors, NOT the IIgs hardware palette.
    private static readonly int[] GamePalette={
        0x080406,0x230408,0x3A111E,0x4A2736,0x68405C,0x8D668E,
        0x3D0F07,0x54220A,0x722E0E,0x8E3B1B,0x9A4613,0xAB4716,0xC8561C,0xD16025,0xDC7334,0xE89455,0xF4B47A,0xF7D6A4,
        0x73020B,0xAC050E,0xCC0508,0xEE1410,0xF72F1D,0xFF7852,
        0x936D27,0xDB931A,0xEAB30E,0xF4D81E,0xFFF36C,0xFFF8D8,
        0x0A2616,0x064C43,0x126B64,0x119986,0x45BF9A,0x80DDB3,
        0x103235,0x166985,0x168CC0,0x22B5DA,0x5AD0D1,0x69D4D7,0x78E6E1,0x8DF3EA,0xB8F9F2,
        0x102553,0x124D9C,0x167BE6,0x3BA8FF,0x8CD2FF,0xE7FAFF,
        0x332B30,0x696363,0xA6A1A0,0xD6D4CA,0xFFFDF2};
    private static readonly int[] RetroPalette={
        0x080406,0x261C10,0x582614,0x873B16,0xA74D1A,0xBC581F,0xE58B3A,0xF3B96D,
        0x8D090A,0xE51C0D,0xFF5228,0xE5A70F,0xFDD005,0xFBE84D,0xFFF9DA,
        0x08482C,0x16874B,0x38BA70,0xD0FCD0,0x0E778F,0x13B4DB,0x1348B8,0x338FF6,0x542D75,0xBFC4C8,0xFFFFFF};
    private static readonly int[] IllustrationPalette={
        0x080506,0x2E1812,0x571411,0x5C2A11,0x7A3412,0x974112,0xAE4C16,0xC95E18,0xD7691C,0xE97927,0xEB8B2C,0xF6B36B,0xF9D49A,
        0x8D0C0D,0xBE1A14,0xE61E15,0xFB1E14,0xFF6945,0xEAAB14,0xF7C811,0xFDE01D,0xFFF4B5,
        0x104636,0x205E54,0x1F817A,0x1EA8A2,0x83CEB4,0x8DDFC2,0xA6EDCE,0xBDF2D3,0xE0F9DA,
        0x173A65,0x1959AC,0x168DE0,0x42BCE6,0x9DD8F1,0x4D305B,0x8C648F,0xCFCDCA,0xFFFDF3};
    private static readonly int[] Bayer={0,8,2,10,12,4,14,6,3,11,1,9,15,7,13,5};
    private static (double B,double G,double R) Grade(byte[] data,int i,int mode)
    {
        double l=Luma(data,i),r=data[i+2],g=data[i+1],b=data[i];
        // Lift middle values, keep true darks dark, and increase chroma before quantizing.
        double tone=255*Math.Pow(l/255,mode==2?.64:mode==1?.70:.73);tone=Math.Clamp((tone-127.5)*1.07+127.5,0,255);
        double sat=mode==2?1.72:mode==1?1.65:1.48;
        double lift=(tone+25)/(l+25);
        r=tone+(r-l)*sat*lift;g=tone+(g-l)*sat*lift;b=tone+(b-l)*sat*lift;
        // Warm existing warm colors, not all pixels (blue ribbons stay blue).
        double warm=Math.Clamp((data[i+2]-data[i])/45.0,0,1);
        double liftWarm=warm*Math.Clamp(l/45,0,1)*Math.Clamp((200-l)/90,0,1);
        r+=27*liftWarm;g+=8*liftWarm;b-=9*liftWarm;
        if(mode==1){ // cyan-turquoise bias for already cool green/cyan highlights
            double cool=Math.Clamp((data[i+1]-data[i+2])/45.0,0,1)*Math.Clamp((l-100)/90,0,1);
            r-=40*cool;g+=4*cool;b+=22*cool;
        }
        return (Math.Clamp(b,0,255),Math.Clamp(g,0,255),Math.Clamp(r,0,255));
    }
    private static readonly (int X,int Y)[] EdgeOffsets={(-1,0),(1,0),(0,-1),(0,1)};
    private static double Edge(byte[] src,int w,int h,int x,int y)
    {
        int i=(y*w+x)*4;double l=Luma(src,i),e=0;
        // Ink only the darker side of transitions, avoiding thick double outlines.
        foreach(var (dx,dy) in EdgeOffsets){
            int j=(Math.Clamp(y+dy,0,h-1)*w+Math.Clamp(x+dx,0,w-1))*4;
            e=Math.Max(e,Luma(src,j)-l);
        }
        return e;
    }
    private static readonly int[] GardenColors = {
        0x07371A,0x115925,0x238333,0x54A627,0x83C53A,0xB2DD56,
        0x053484,0x005ABB,0x087CE4,0x22A1FF,0x80CFFF,0xFFF135,0xFFA30A
    };
    private static readonly int[] GardenGame = GamePalette.Concat(GardenColors).ToArray();
    private static readonly int[] GardenInk = IllustrationPalette.Concat(GardenColors).ToArray();

    private static byte[] Stylize(byte[] src,int w,int h,int longEdge,int mode,bool garden=false)
    {
        double scale=Math.Min(1,(double)longEdge/Math.Max(w,h));
        int sw=Math.Max(1,(int)Math.Round(w*scale)),sh=Math.Max(1,(int)Math.Round(h*scale));
        var small=Downsample(src,w,h,sw,sh);
        var smooth=Smooth(small,sw,sh,mode==4?2:1,mode==4?27:19);
        var palette=mode==1?GamePalette:mode==2?RetroPalette:IllustrationPalette;
        if(garden && mode==1) { palette=GardenGame; smooth=Smooth(small,sw,sh,1,54); }
        if(garden && mode==4) { palette=GardenInk; smooth=Smooth(Smooth(small,sw,sh,3,125),sw,sh,2,92); }
        var dst=new byte[small.Length];
        for(int y=0;y<sh;y++)for(int x=0;x<sw;x++){
            int i=(y*sw+x)*4;var (b,g,r)=Grade(smooth,i,mode);
            double e=Edge(garden && mode!=2?smooth:small,sw,sh,x,y),ink=Math.Clamp((e-(mode==2?12:18))/(mode==2?38:65),0,1);
            double darken=1-ink*(mode==2?.88:mode==1?.72:.65);
            if(garden) darken=1-Math.Clamp((e-25)/48,0,1)*.94;
            if(garden && mode==4)
                darken=1-.98*Math.Clamp((e-32)/24,0,1);
            // Deliberate checker/cluster shading in the 16-bit art grid; not GS dithering.
            double pattern=mode==1?(Bayer[(y&3)*4+(x&3)]-7.5)*(garden?1.15:2.6):0;
            r=Math.Clamp(r*darken+pattern,0,255);g=Math.Clamp(g*darken+pattern,0,255);b=Math.Clamp(b*darken+pattern,0,255);
            int best=0;double costBest=double.MaxValue;
            foreach(int color in palette){double dr=r-((color>>16)&255),dg=g-((color>>8)&255),db=b-(color&255);double cost=dr*dr+1.35*dg*dg+.9*db*db;if(cost<costBest){costBest=cost;best=color;}}
            dst[i]=(byte)(best&255);dst[i+1]=(byte)((best>>8)&255);dst[i+2]=(byte)((best>>16)&255);dst[i+3]=255;
        }
        return Upsample(dst,sw,sh,w,h,mode!=4);
    }
    private static byte[] ColorBoost(byte[] src,int w,int h)
    {
        var smooth=Smooth(src,w,h,1,40);var dst=new byte[src.Length];
        for(int i=0;i<src.Length;i+=4){var (b,g,r)=Grade(src,i,4);
            dst[i]=Byte(b+.65*(src[i]-smooth[i]));dst[i+1]=Byte(g+.65*(src[i+1]-smooth[i+1]));dst[i+2]=Byte(r+.65*(src[i+2]-smooth[i+2]));dst[i+3]=src[i+3];
        }return dst;
    }
    private static byte[] Tone(byte[] src,int w,int h,bool vintage)
    {
        var basePixels=vintage?Smooth(src,w,h,1,38):src;var dst=new byte[src.Length];
        for(int i=0;i<src.Length;i+=4){double l=Luma(basePixels,i);
            if(vintage){double v=27+.82*255*Math.Pow(l/255,.86);
                int x=(i/4)%w,y=(i/4)/w;double nx=2.0*(x+.5)/w-1,ny=2.0*(y+.5)/h-1;
                double fade=1-.11*Math.Min(1,nx*nx+ny*ny);
                dst[i]=Byte((v*.56+.22*(basePixels[i]-l))*fade);dst[i+1]=Byte((v*.88+.30*(basePixels[i+1]-l))*fade);dst[i+2]=Byte((v*1.27+.40*(basePixels[i+2]-l))*fade);
            }else dst[i]=dst[i+1]=dst[i+2]=Byte(255*Math.Pow(l/255,.78));
            dst[i+3]=src[i+3];
        }return dst;
    }
}
