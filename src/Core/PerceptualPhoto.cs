using System.Windows.Media;
using System.Windows.Media.Imaging;
namespace IIgsWallpaperStudio;
internal static class PerceptualPhoto
{
    private static double Linear(double v) => v <= .04045 ? v/12.92 : Math.Pow((v+.055)/1.055,2.4);
    private static (double L,double A,double B) Lab(double r,double g,double b)
    {
        double l=Math.Cbrt(.4122214708*r+.5363325363*g+.0514459929*b);
        double m=Math.Cbrt(.2119034982*r+.6806995451*g+.1073969566*b);
        double s=Math.Cbrt(.0883024619*r+.2817188376*g+.6299787005*b);
        return (.2104542553*l+.793617785*m-.0040720468*s,1.9779984951*l-2.428592205*m+.4505937099*s,.0259040371*l+.7827717662*m-.808675766*s);
    }
    internal static double Distance(double r,double g,double b,double rr,double gg,double bb) { var a=Lab(Linear(r),Linear(g),Linear(b)); var q=Lab(Linear(rr),Linear(gg),Linear(bb)); return 2*Sq(a.L-q.L)+Sq(a.A-q.A)+Sq(a.B-q.B); }
    private static double Sq(double x)=>x*x;
    public static byte[][] Quantize(BitmapSource source,int dithering,double strength)
    {
        var bmp=new FormatConvertedBitmap(source,PixelFormats.Bgra32,null,0);
        byte[] pixels=new byte[640*200*4]; bmp.CopyPixels(pixels,640*4,0);
        var rgb=new double[256,3]; var lum=new double[256,4]; var variance=new double[256];
        var labs=new (double L,double A,double B)[256];
        for(int v=0;v<256;v++) {
            for(int p=0;p<4;p++) {
                var c=PaletteConfig.Working[PixelMapping.PaletteIndex640(p,(v>>(6-2*p))&3)];
                double r=Linear(c.R/15.0),g=Linear(c.G/15.0),b=Linear(c.B/15.0);
                rgb[v,0]+=r/4;rgb[v,1]+=g/4;rgb[v,2]+=b/4;
                lum[v,p]=Lab(r,g,b).L;
            }
            labs[v]=Lab(rgb[v,0],rgb[v,1],rgb[v,2]);
            for(int p=0;p<4;p++) variance[v]+=Sq(lum[v,p]-lum[v,(p+1)%4])/4;
        }
        double[,,] error=new double[200,160,3]; var rows=new byte[200][];
        int[,] bayer={{0,8,2,10},{12,4,14,6},{3,11,1,9},{15,7,13,5}};
        for(int y=0;y<200;y++) {
            rows[y]=new byte[160]; int dir=y%2==0?1:-1;
            for(int n=0;n<160;n++) {
                int x=dir==1?n:159-n; double[] mean=new double[3]; double[] detail=new double[4];
                for(int p=0;p<4;p++) {
                    int i=(y*640+x*4+p)*4;
                    double r=Linear(pixels[i+2]/255.0),g=Linear(pixels[i+1]/255.0),b=Linear(pixels[i]/255.0);
                    mean[0]+=r/4;mean[1]+=g/4;mean[2]+=b/4;detail[p]=Lab(r,g,b).L;
                }
                for(int c=0;c<3;c++) mean[c]=Math.Clamp(mean[c]+(dithering==1?error[y,x,c]:dithering==2?(bayer[y%4,x%4]-7.5)/16*.12*strength:0),0,1);
                var target=Lab(mean[0],mean[1],mean[2]); int best=0; double bestCost=double.MaxValue;
                double detailMean=detail.Average();
                for(int v=0;v<256;v++) {
                    var q=labs[v]; double cost=2*Sq(target.L-q.L)+Sq(target.A-q.A)+Sq(target.B-q.B)+.012*variance[v];
                    for(int p=0;p<4;p++) cost+=.025*Sq((detail[p]-detailMean)-(lum[v,p]-q.L));
                    if(cost<bestCost){bestCost=cost;best=v;}
                }
                rows[y][x]=(byte)best;
                if(dithering==1) for(int c=0;c<3;c++) {
                    double e=(mean[c]-rgb[best,c])*strength;
                    void Spread(int xx,int yy,double weight){if(xx>=0&&xx<160&&yy<200)error[yy,xx,c]+=e*weight;}
                    Spread(x+dir,y,7.0/16);Spread(x-dir,y+1,3.0/16);Spread(x,y+1,5.0/16);Spread(x+dir,y+1,1.0/16);
                }
            }
        }
        return rows;
    }
}
