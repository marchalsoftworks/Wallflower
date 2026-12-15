using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.IO;
namespace IIgsWallpaperStudio;

// Palette 0 measured from E1/9E00 in the user's running GS/OS desktop.
// Composite RGB is an arithmetic code-value approximation, not a measured CRT model.
internal static class DeskMakerNative
{
    internal static readonly ushort[] PaletteWords = {0x000,0xF00,0x0F0,0xFFF,0x000,0x00F,0xFF0,0xFFF,0x000,0xF00,0x0F0,0xFFF,0x000,0x00F,0xFF0,0xFFF};
    private static readonly (int X, int Y, int Weight)[] FloydSteinberg =
        { (1, 0, 7), (-1, 1, 3), (0, 1, 5), (1, 1, 1) };
    private static readonly (int X, int Y, int Weight)[] Atkinson =
        { (1, 0, 1), (2, 0, 1), (-1, 1, 1), (0, 1, 1), (1, 1, 1), (0, 2, 1) };
    private static readonly (int X, int Y, int Weight)[] SierraLite =
        { (1, 0, 2), (-1, 1, 1), (0, 1, 1) };

    // Periodic 32 × 32 void-and-cluster threshold ranks, stored as little-endian UInt16.
    private static readonly Lazy<ushort[]> BlueNoiseRanks = new(() =>
    {
        using var stream = typeof(DeskMakerNative).Assembly.GetManifestResourceStream("IIgsWallpaperStudio.BlueNoise32.bin")
            ?? throw new InvalidDataException("Blue Noise threshold map is missing.");
        using var reader = new BinaryReader(stream);
        var ranks = new ushort[32 * 32];
        for (int i = 0; i < ranks.Length; i++)
            ranks[i] = reader.ReadUInt16();
        return ranks;
    });

    internal static BitmapSource RenderPreview(BitmapSource source, int dithering, double diffusion)
    {
        var rows = Quantize(source, dithering, diffusion);
        const int width = 640, height = 200;
        var pixels = new byte[width * height * 4];
        for (int y = 0; y < height; y++)
        {
            var row = rows[y];
            for (int x = 0; x < width; x++)
            {
                int local = (row[x / 4] >> (6 - 2 * (x & 3))) & 3;
                ushort color = PaletteWords[PixelMapping.PaletteIndex640(x, local)];
                int index = (y * width + x) * 4;
                pixels[index] = (byte)((color & 15) * 17);
                pixels[index + 1] = (byte)(((color >> 4) & 15) * 17);
                pixels[index + 2] = (byte)(((color >> 8) & 15) * 17);
                pixels[index + 3] = 255;
            }
        }
        var preview = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, pixels, width * 4);
        preview.Freeze();
        return preview;
    }

    internal static byte[][] Quantize(BitmapSource source,int dithering,double diffusion, bool neutral = false, double vintage = 0)
    {
        const int W=640,H=200,G=160;
        if(source.PixelWidth!=W || source.PixelHeight!=H) throw new InvalidDataException("DeskMaker Native requires 640 × 200 input.");
        diffusion=Math.Clamp(diffusion,0,1);
        var bmp=new FormatConvertedBitmap(source,PixelFormats.Bgra32,null,0);
        byte[] pixels=new byte[W*H*4];bmp.CopyPixels(pixels,W*4,0);
        var color=new double[256,4,3];var mean=new double[256,3];var residual=new double[256,4,3];var texture=new double[256];
        for(int v=0;v<256;v++)
        {
            for(int p=0;p<4;p++)
            {
                int k=(v>>(6-2*p))&3;
                ushort word=PaletteWords[PixelMapping.PaletteIndex640(p,k)];
                color[v,p,0]=((word>>8)&15)/15.0;color[v,p,1]=((word>>4)&15)/15.0;color[v,p,2]=(word&15)/15.0;
                for(int c=0;c<3;c++) mean[v,c]+=color[v,p,c]/4;
            }
            for(int p=0;p<4;p++)
            {
                for(int c=0;c<3;c++)residual[v,p,c]=color[v,p,c]-mean[v,c];
                double rg=residual[v,p,0]-residual[v,p,1],bg=residual[v,p,2]-residual[v,p,1];
                texture[v]+=(rg*rg+bg*bg)/4;
            }
        }
        const int GradientDiffusion = 6;
        bool gradientDiffusion = dithering == GradientDiffusion && diffusion > 0;
        var kernel = dithering switch
        {
            1 or GradientDiffusion => FloydSteinberg,
            3 => Atkinson,
            4 => SierraLite,
            _ => null
        };
        int divisor = dithering switch { 3 => 8, 4 => 4, _ => 16 };
        var blueNoise = dithering == 5 && diffusion > 0 ? BlueNoiseRanks.Value : null;
        var errors = new double[H,G,3];
        var rows = new byte[H][];
        var pix=new double[4,3];var target=new double[3];var want=new double[3];
        int[,] bayer={{0,8,2,10},{12,4,14,6},{3,11,1,9},{15,7,13,5}};
        for(int y=0;y<H;y++)
        {
            rows[y]=new byte[G];int dir=(y&1)==0?1:-1;
            for(int n=0;n<G;n++)
            {
                int x=dir==1?n:G-1-n;
                Array.Clear(target,0,3);
                for(int p=0;p<4;p++)for(int c=0;c<3;c++)
                {pix[p,c]=pixels[(y*W+x*4+p)*4+2-c]/255.0;target[c]+=pix[p,c]/4;}
                double edge=0;
                for(int p=0;p<3;p++)for(int c=0;c<3;c++)edge=Math.Max(edge,Math.Abs(pix[p,c]-pix[p+1,c]));
                double chroma=Math.Max(target[0],Math.Max(target[1],target[2]))-Math.Min(target[0],Math.Min(target[1],target[2]));
                double offset = dithering == 2 ? (bayer[y & 3, x & 3] - 7.5) / 64.0 * diffusion : 0;
                if (blueNoise is not null)
                    offset = ((blueNoise[(y & 31) * 32 + (x & 31)] + 0.5) / 1024.0 - 0.5) * 0.25 * diffusion;
                for (int c = 0; c < 3; c++)
                    want[c] = Math.Clamp(target[c] + (kernel is null ? offset : errors[y, x, c]), 0, 1);
                if (gradientDiffusion)
                {
                    // Perturb the palette choice in smooth regions. Feed back the
                    // original error so the perturbation cannot bias average color.
                    double luminance = .2126 * target[0] + .7152 * target[1] + .0722 * target[2];
                    double smoothness = Math.Clamp(1 - 8 * edge, 0, 1);
                    double headroom = Math.Clamp(6 * Math.Min(luminance, 1 - luminance), 0, 1);
                    uint hash = unchecked((uint)(y * G + x) * 0x9e3779b9u);
                    hash ^= hash >> 16;
                    hash = unchecked(hash * 0x7feb352du);
                    hash ^= hash >> 15;
                    double noise = ((hash >> 8) + .5) / 16777216.0 - .5;
                    offset = noise * .225 * diffusion * smoothness * headroom;
                }
                else if (kernel is not null)
                {
                    offset = 0;
                }
                double choiceOffset = kernel is null ? 0 : offset;
                int best=0;double bestCost=double.MaxValue;
                for(int v=0;v<256;v++)
                {
                    // Only local codes 00 and 11 are neutral at every pixel position.
                    if (neutral && ((v ^ (v >> 1)) & 0x55) != 0) continue;
                    double r=want[0]+choiceOffset-mean[v,0],g=want[1]+choiceOffset-mean[v,1],b=want[2]+choiceOffset-mean[v,2];
                    double l=.2126*r+.7152*g+.0722*b;
                    double cost=r*r+g*g+b*b+.4*l*l+.008*(1-chroma)*texture[v];
                    // Preserve weak color differences when several desktop patterns have similar brightness.
                    if (vintage > 0)
                    {
                        double weight = vintage * Math.Clamp(1 - chroma * 1.6, 0, 1);
                        cost += weight * (.72*((r-g)*(r-g)+(g-b)*(g-b)+(b-r)*(b-r)) + 1.6*l*l);
                    }
                    for(int p=0;p<4;p++)
                    {
                        double rr=pix[p,0]-target[0]-residual[v,p,0],gg=pix[p,1]-target[1]-residual[v,p,1],bb=pix[p,2]-target[2]-residual[v,p,2];
                        double ll=.2126*rr+.7152*gg+.0722*bb;cost+=.012*edge*ll*ll;
                        if(y>0)
                        {
                            int prev=rows[y-1][x];rr=residual[v,p,0]+residual[prev,p,0];gg=residual[v,p,1]+residual[prev,p,1];bb=residual[v,p,2]+residual[prev,p,2];
                            cost+=.0015*(rr*rr+gg*gg+bb*bb);
                        }
                    }
                    cost+=1e-9*((v*73+x*19+y*31)&255);
                    if(cost<bestCost){bestCost=cost;best=v;}
                }
                rows[y][x]=(byte)best;
                if (kernel is null || diffusion == 0) continue;
                for (int c = 0; c < 3; c++)
                {
                    double error = Math.Clamp((want[c] - mean[best, c]) * diffusion, -0.25, 0.25);
                    foreach (var tap in kernel)
                    {
                        int nextX = x + tap.X * dir;
                        int nextY = y + tap.Y;
                        if ((uint)nextX < G && nextY < H)
                            errors[nextY, nextX, c] += error * tap.Weight / divisor;
                    }
                }
            }
        }
        return rows;
    }
}
