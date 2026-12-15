using System.Windows.Media;
using System.Windows.Media.Imaging;
namespace IIgsWallpaperStudio;
internal static class NaturalPhoto
{
    public static BitmapSource Adjust(BitmapSource source, double brightness, double contrast, double saturation, double gamma)
    {
        var bmp = new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);
        int w=bmp.PixelWidth,h=bmp.PixelHeight;
        byte[] data=new byte[w*h*4]; bmp.CopyPixels(data,w*4,0);
        for(int i=0;i<data.Length;i+=4)
        {
            double lum=.0722*data[i]+.7152*data[i+1]+.2126*data[i+2];
            for(int c=0;c<3;c++)
            {
                double v=lum+(data[i+c]-lum)*saturation/100;
                v=(v-127.5)*contrast/100+127.5+brightness;
                v=255*Math.Pow(Math.Clamp(v/255,0,1),100/gamma);
                data[i+c]=(byte)Math.Round(v);
            }
        }
        return BitmapSource.Create(w,h,96,96,PixelFormats.Bgra32,null,data,w*4);
    }
    public static BitmapSource Blend(BitmapSource source)
    {
        var bmp=new FormatConvertedBitmap(source,PixelFormats.Bgra32,null,0);
        int w=bmp.PixelWidth,h=bmp.PixelHeight;
        byte[] src=new byte[w*h*4],dst=new byte[w*h*4]; bmp.CopyPixels(src,w*4,0);
        for(int y=0;y<h;y++) for(int x=0;x<w;x++)
        {
            int i=(y*w+x)*4;
            for(int c=0;c<3;c++) dst[i+c]=(byte)((src[(y*w+Math.Max(0,x-1))*4+c]+2*src[i+c]+src[(y*w+Math.Min(w-1,x+1))*4+c]+2)/4);
            dst[i+3]=255;
        }
        return BitmapSource.Create(w,h,96,48,PixelFormats.Bgra32,null,dst,w*4);
    }
}
