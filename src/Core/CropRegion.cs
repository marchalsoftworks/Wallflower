using System.Windows;
using System.Windows.Media.Imaging;

namespace IIgsWallpaperStudio;

internal static class CropRegion
{
    internal static Int32Rect Map(Rect area, int originalWidth, int originalHeight, int width, int height)
    {
        int left = Math.Clamp((int)Math.Round(area.Left / originalWidth * width), 0, width - 1);
        int top = Math.Clamp((int)Math.Round(area.Top / originalHeight * height), 0, height - 1);
        int right = Math.Clamp((int)Math.Round(area.Right / originalWidth * width), left + 1, width);
        int bottom = Math.Clamp((int)Math.Round(area.Bottom / originalHeight * height), top + 1, height);
        return new Int32Rect(left, top, right - left, bottom - top);
    }

    internal static Int32Rect Map(Int32Rect area, int originalWidth, int originalHeight, int width, int height) =>
        Map(new Rect(area.X, area.Y, area.Width, area.Height), originalWidth, originalHeight, width, height);

    internal static BitmapSource Apply(BitmapSource source, Int32Rect? area)
    {
        if (area is not { } crop) return source;
        var clipped = new CroppedBitmap(source, crop);
        clipped.Freeze();
        return clipped;
    }
}
