using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
namespace IIgsWallpaperStudio;
internal static class ImageConverter
{
    private record ColorBox(List<Rgb> Colors) { public int Range => Math.Max(Colors.Max(c=>c.R)-Colors.Min(c=>c.R),Math.Max(Colors.Max(c=>c.G)-Colors.Min(c=>c.G),Colors.Max(c=>c.B)-Colors.Min(c=>c.B))); }
    private record Rgb(int R,int G,int B);
    public static BitmapSource Convert(BitmapSource source,int fit,int dithering,int mode,int paletteMode)
    {
        var bmp=new FormatConvertedBitmap(source,PixelFormats.Bgra32,null,0); bmp.Freeze(); int sw=bmp.PixelWidth,sh=bmp.PixelHeight; byte[] src=new byte[sw*sh*4]; bmp.CopyPixels(src,sw*4,0);
        int w=mode==0?640:320,h=200; byte[] pixels=new byte[w*h*3];
        double sx=(double)w/sw,sy=(double)h/sh; double scale=fit==0?Math.Max(sx,sy):fit==1?Math.Min(sx,sy):0;
        for(int y=0;y<h;y++)for(int x=0;x<w;x++) { double ix,iy; if(fit==2){ix=(x+.5)*sw/w-.5;iy=(y+.5)*sh/h-.5;}else {ix=(x+.5-(w-sw*scale)/2)/scale-.5;iy=(y+.5-(h-sh*scale)/2)/scale-.5;} int i=(y*w+x)*3; if(ix<0||iy<0||ix>=sw||iy>=sh){pixels[i]=pixels[i+1]=pixels[i+2]=0;continue;} int px=Math.Clamp((int)Math.Round(ix),0,sw-1),py=Math.Clamp((int)Math.Round(iy),0,sh-1),si=(py*sw+px)*4; pixels[i]=src[si+2];pixels[i+1]=src[si+1];pixels[i+2]=src[si]; }
        if (paletteMode >= 9)
        {
            // Preserve resized full-color RGB for the four-pixel-group atlas encoder.
            var rgba = new byte[w*h*4];
            for (int i=0,j=0;i<pixels.Length;i+=3,j+=4)
            { rgba[j]=pixels[i+2]; rgba[j+1]=pixels[i+1]; rgba[j+2]=pixels[i]; rgba[j+3]=255; }
            var trueColor=new WriteableBitmap(w,h,96,96,PixelFormats.Bgra32,null);
            trueColor.WritePixels(new Int32Rect(0,0,w,h),rgba,w*4,0);
            trueColor.Freeze(); return trueColor;
        }
        if (paletteMode is 2 or 3 or 4)
        {
            // Explicit hardware grayscale. Four shades use 640 mode, sixteen shades
            // use 320 mode. Two-tone uses the currently selected resolution.
            int levels = paletteMode == 2 ? 4 : paletteMode == 3 ? 16 : 2;
            if (levels == 4 && w != 640 || levels == 16 && w != 320)
                throw new InvalidOperationException("Select 640 mode for 4-shade gray or 320 mode for 16-shade gray.");
            var outputGray = new byte[w*h*4];
            var errors = new double[w*h];
            int[,] bayer = {{0,8,2,10},{12,4,14,6},{3,11,1,9},{15,7,13,5}};
            for(int y=0;y<h;y++) for(int x=0;x<w;x++)
            {
                int i=(y*w+x)*3, pos=y*w+x;
                double lum=0.2126*pixels[i]+0.7152*pixels[i+1]+0.0722*pixels[i+2];
                double step=255.0/(levels-1);
                double adjusted=lum + (dithering==1?errors[pos]:0) +
                    (dithering==2?(bayer[y%4,x%4]-7.5)*step/16:0);
                int shade=Math.Clamp((int)Math.Round(adjusted/step),0,levels-1);
                // Quantize to exact 4-bit/channel IIgs colors.
                byte gray=(byte)(Math.Round((shade*15.0/(levels-1)))*17);
                int j=pos*4;
                outputGray[j]=outputGray[j+1]=outputGray[j+2]=gray;
                outputGray[j+3]=255;
                if(dithering==1)
                {
                    double error=adjusted-gray;
                    if(x+1<w)errors[pos+1]+=error*7/16;
                    if(y+1<h)
                    {
                        if(x>0)errors[pos+w-1]+=error*3/16;
                        errors[pos+w]+=error*5/16;
                        if(x+1<w)errors[pos+w+1]+=error/16;
                    }
                }
            }
            var grayBitmap=new WriteableBitmap(w,h,96,96,PixelFormats.Bgra32,null);
            grayBitmap.WritePixels(new Int32Rect(0,0,w,h),outputGray,w*4,0);
            grayBitmap.Freeze();return grayBitmap;
        }
        var palette=MakePalette(pixels,mode==0?4:16); byte[] output=new byte[w*h*4];
        if (paletteMode == 1 || paletteMode == 5 || paletteMode == 6 || paletteMode == 7 || paletteMode == 8)
        {
            // Quantize in the *same horizontal group* used by the APF encoder.
            // Palette 6 is the full position-aware 16-color reference option.
            var colors = (paletteMode == 5 || paletteMode == 7 || paletteMode == 8) ? PaletteConfig.Working : PaletteConfig.Fixed;
            double[] errors = new double[w*h*3];
            int[,] bayer = {{0,8,2,10},{12,4,14,6},{3,11,1,9},{15,7,13,5}};
            for (int y=0;y<h;y++) for(int x=0;x<w;x++)
            {
                int i=(y*w+x)*3, j=(y*w+x)*4;
                int baseIndex=0;
                int choices=mode==0?4:16, best=baseIndex, dist=int.MaxValue;
                double offset=dithering==2?(bayer[y%4,x%4]-7.5)*4.0:0;
                int r=Math.Clamp((int)Math.Round(pixels[i]+errors[i]+offset),0,255);
                int g=Math.Clamp((int)Math.Round(pixels[i+1]+errors[i+1]+offset),0,255);
                int b=Math.Clamp((int)Math.Round(pixels[i+2]+errors[i+2]+offset),0,255);
                for(int k=0;k<choices;k++)
                {
                    int index=mode==0?PixelMapping.PaletteIndex640(x,k):k;
                    int d=PaletteConfig.Distance(r,g,b,colors[index]);
                    if(d<dist){dist=d;best=index;}
                }
                var c=colors[best];
                output[j]=(byte)(c.B*17);output[j+1]=(byte)(c.G*17);
                output[j+2]=(byte)(c.R*17);output[j+3]=255;
                if(dithering==1)
                {
                    double er=r-c.R*17,eg=g-c.G*17,eb=b-c.B*17;
                    void Spread(int xx,int yy,double weight)
                    {
                        if(xx<0||xx>=w||yy>=h)return;
                        int k=(yy*w+xx)*3;
                        errors[k]+=er*weight;errors[k+1]+=eg*weight;errors[k+2]+=eb*weight;
                    }
                    Spread(x+1,y,7.0/16);Spread(x-1,y+1,3.0/16);
                    Spread(x,y+1,5.0/16);Spread(x+1,y+1,1.0/16);
                }
            }
            var fixedBitmap=new WriteableBitmap(w,h,96,96,PixelFormats.Bgra32,null);
            fixedBitmap.WritePixels(new Int32Rect(0,0,w,h),output,w*4,0);
            fixedBitmap.Freeze();return fixedBitmap;
        }
        if(dithering==1) Fs(pixels,w,h,palette,output); else for(int i=0,j=0;i<pixels.Length;i+=3,j+=4){var c=Closest(new Rgb(pixels[i],pixels[i+1],pixels[i+2]),palette,dithering==2?Ordered(i/3%w,i/3/w):0);output[j]=(byte)c.B;output[j+1]=(byte)c.G;output[j+2]=(byte)c.R;output[j+3]=255;}
        var wb=new WriteableBitmap(w,h,96,96,PixelFormats.Bgra32,null);wb.WritePixels(new Int32Rect(0,0,w,h),output,w*4,0);wb.Freeze();return wb;
    }
    private static List<Rgb> MakePalette(byte[] data,int n)
    { var list=new List<Rgb>(); for(int i=0;i<data.Length;i+=3)list.Add(new(data[i],data[i+1],data[i+2])); var boxes=new List<ColorBox>{new(list)}; while(boxes.Count<n){int bi=boxes.Select((b,i)=>(b,i)).OrderByDescending(x=>x.b.Range).First().i;if(boxes[bi].Colors.Count<2)break;var box=boxes[bi];int channel=box.Range==box.Colors.Max(c=>c.R)-box.Colors.Min(c=>c.R)?0:box.Range==box.Colors.Max(c=>c.G)-box.Colors.Min(c=>c.G)?1:2;var sorted=box.Colors.OrderBy(c=>channel==0?c.R:channel==1?c.G:c.B).ToList();int mid=sorted.Count/2;boxes.RemoveAt(bi);boxes.Add(new(sorted.Take(mid).ToList()));boxes.Add(new(sorted.Skip(mid).ToList()));}return boxes.Select(b=>new Rgb((int)b.Colors.Average(c=>c.R),(int)b.Colors.Average(c=>c.G),(int)b.Colors.Average(c=>c.B))).ToList(); }
    private static Rgb Closest(Rgb c,List<Rgb> p,double add=0){return p.OrderBy(q=>(q.R-c.R-add)*(q.R-c.R-add)+(q.G-c.G-add)*(q.G-c.G-add)+(q.B-c.B-add)*(q.B-c.B-add)).First();}
    private static double Ordered(int x,int y){int[,] m={{0,8,2,10},{12,4,14,6},{3,11,1,9},{15,7,13,5}};return (m[y%4,x%4]-7.5)*8;}
    private static void Fs(byte[] data,int w,int h,List<Rgb> pal,byte[] output){float[] a=data.Select(v=>(float)v).ToArray();for(int y=0;y<h;y++)for(int x=0;x<w;x++){int i=(y*w+x)*3,j=(y*w+x)*4;var old=new Rgb(Math.Clamp((int)a[i],0,255),Math.Clamp((int)a[i+1],0,255),Math.Clamp((int)a[i+2],0,255));var c=Closest(old,pal);output[j]=(byte)c.B;output[j+1]=(byte)c.G;output[j+2]=(byte)c.R;output[j+3]=255;float[] e={old.R-c.R,old.G-c.G,old.B-c.B};Distribute(a,w,h,x+1,y,e,7f/16);Distribute(a,w,h,x-1,y+1,e,3f/16);Distribute(a,w,h,x,y+1,e,5f/16);Distribute(a,w,h,x+1,y+1,e,1f/16);}}
    private static void Distribute(float[] a,int w,int h,int x,int y,float[] e,float k){if(x<0||x>=w||y<0||y>=h)return;int i=(y*w+x)*3;for(int c=0;c<3;c++)a[i+c]+=e[c]*k;}
}
