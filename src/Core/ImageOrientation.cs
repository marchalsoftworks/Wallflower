using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace IIgsWallpaperStudio;

internal readonly record struct ImageOrientation(int Turns, double Angle, bool Mirrored = false)
{
    internal bool IsIdentity => !Mirrored && Turns == 0 && Angle == 0;

    internal (int Width, int Height) Size(int width, int height) =>
        (Turns & 1) == 0 ? (width, height) : (height, width);

    internal Matrix Transform(double centerX, double centerY, double width, double height)
    {
        double radians = Math.Abs(Angle) * Math.PI / 180;
        double zoom = Math.Cos(radians) + Math.Sin(radians) * Math.Max(width / height, height / width);
        var matrix = Matrix.Identity;
        if (Mirrored) matrix.ScaleAt(-1, 1, centerX, centerY);
        matrix.RotateAt(Turns * 90 + Angle, centerX, centerY);
        matrix.ScaleAt(zoom, zoom, centerX, centerY);
        return matrix;
    }

    internal BitmapSource Apply(BitmapSource source, Int32Rect? crop)
    {
        if (IsIdentity) return CropRegion.Apply(source, crop);

        int width = source.PixelWidth, height = source.PixelHeight;
        var (orientedWidth, orientedHeight) = Size(width, height);
        var region = crop ?? new Int32Rect(0, 0, orientedWidth, orientedHeight);
        var format = Angle == 0 ? PixelFormats.Bgra32 : PixelFormats.Pbgra32;
        var bitmap = new FormatConvertedBitmap(source, format, null, 0);
        var input = new byte[checked(width * height * 4)];
        bitmap.CopyPixels(input, width * 4, 0);
        var output = new byte[checked(region.Width * region.Height * 4)];
        var inverse = Transform(0, 0, orientedWidth, orientedHeight);
        inverse.Invert();

        for (int y = 0; y < region.Height; y++)
        {
            double dy = region.Y + y + .5 - orientedHeight / 2.0;
            for (int x = 0; x < region.Width; x++)
            {
                double dx = region.X + x + .5 - orientedWidth / 2.0;
                double sx = Math.Clamp(dx * inverse.M11 + dy * inverse.M21 + (width - 1) / 2.0, 0, width - 1);
                double sy = Math.Clamp(dx * inverse.M12 + dy * inverse.M22 + (height - 1) / 2.0, 0, height - 1);
                int destination = (y * region.Width + x) * 4;
                if (Angle == 0)
                {
                    int index = ((int)Math.Round(sy) * width + (int)Math.Round(sx)) * 4;
                    Buffer.BlockCopy(input, index, output, destination, 4);
                    continue;
                }

                int x0 = (int)sx, y0 = (int)sy;
                int x1 = Math.Min(x0 + 1, width - 1), y1 = Math.Min(y0 + 1, height - 1);
                double fx = sx - x0, fy = sy - y0;
                int topLeft = (y0 * width + x0) * 4, topRight = (y0 * width + x1) * 4;
                int bottomLeft = (y1 * width + x0) * 4, bottomRight = (y1 * width + x1) * 4;
                for (int channel = 0; channel < 4; channel++)
                {
                    double top = input[topLeft + channel] * (1 - fx) + input[topRight + channel] * fx;
                    double bottom = input[bottomLeft + channel] * (1 - fx) + input[bottomRight + channel] * fx;
                    output[destination + channel] = (byte)Math.Round(top * (1 - fy) + bottom * fy);
                }
            }
        }

        var result = BitmapSource.Create(region.Width, region.Height, 96, 96, format, null, output, region.Width * 4);
        result.Freeze();
        return result;
    }
}
