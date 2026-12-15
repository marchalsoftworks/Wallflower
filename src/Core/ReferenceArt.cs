using System.IO;
using System.Windows.Media.Imaging;

namespace IIgsWallpaperStudio;

internal static class ReferenceArt
{
    private static readonly string[] Names={"nofilter.filter.reference.png","16bit.filter.reference.jpg","8bit.filter.reference.jpg","colorboost.filter.reference.jpg","illustration.filter.reference.jpg","grayscale.filter.reference.jpg","vintage.filter.reference.jpg","invert.filter.reference.png","black-line-drawing.filter.reference.png","mosaic.filter.reference.png","halftone.filter.reference.png"};
    public static string PathFor(int style)=>Path.Combine(AppContext.BaseDirectory,"StyleReferences","ChannelTwo",Names[style]);
    public static BitmapSource LoadReference(int style, int channel = 0, int width = 0)
    {
        string? folder = channel switch
        {
            1 => "ChannelOne",
            2 => "ChannelThree",
            3 => "ChannelFour", 4 => "ChannelFive",
            _ => null
        };
        var path = folder is null ? PathFor(style) : Path.Combine(AppContext.BaseDirectory,
            "StyleReferences", folder, Path.ChangeExtension(Names[style], ".png"));
        using var file=File.OpenRead(path);
        return Decode(file,width);
    }
    private static BitmapSource Decode(Stream stream,int width)
    {
        var image=new BitmapImage();image.BeginInit();if(width>0) image.DecodePixelWidth=width;image.CacheOption=BitmapCacheOption.OnLoad;image.StreamSource=stream;image.EndInit();image.Freeze();return image;
    }
}
