using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Size = System.Windows.Size;
namespace IIgsWallpaperStudio;

// Arrange the image and guide together. All size decisions are in device pixels.
public sealed class NativeViewport : Decorator
{
    internal event Action? DisplayChanged;
    internal string DisplaySize { get; private set; } = "…";
    private bool native;
    internal bool Native
    {
        get => native;
        set { if (native == value) return; native = value; InvalidateMeasure(); }
    }

    private bool tallerPreview;
    internal bool TallerPreview
    {
        get => tallerPreview;
        set
        {
            if (tallerPreview == value) return;
            tallerPreview = value;
            InvalidateMeasure();
        }
    }

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        InvalidateMeasure();
    }

    private Rect Frame(Size size, DpiScale dpi)
    {
        int w = (int)Math.Round(size.Width * dpi.DpiScaleX);
        int h = (int)Math.Round(size.Height * dpi.DpiScaleY);
        int targetHeight = TallerPreview ? 480 : 400;
        double scale = Math.Min(w / 640.0, h / (double)targetHeight);
        int width = (int)Math.Round(640 * scale);
        int height = (int)Math.Round(targetHeight * scale);
        return new Rect(((w - width) / 2) / dpi.DpiScaleX,
                        ((h - height) / 2) / dpi.DpiScaleY,
                        width / dpi.DpiScaleX, height / dpi.DpiScaleY);
    }

    protected override Size MeasureOverride(Size available)
    {
        // A larger desired size can survive Arrange and clip the image at the
        // right and bottom. Give the guide and bitmap the same constraint.
        if (native && double.IsFinite(available.Width) && double.IsFinite(available.Height))
            available = Frame(available, VisualTreeHelper.GetDpi(this)).Size;
        Child?.Measure(available);
        return new Size(0, 0);
    }

    protected override Size ArrangeOverride(Size size)
    {
        if (Child is null) return size;
        if (!native)
        {
            Child.Arrange(new Rect(size));
            return size;
        }
        var dpi = VisualTreeHelper.GetDpi(this);
        var frame = Frame(size, dpi);
        var image = Child is Grid grid ? grid.Children[0] : Child;
        RenderOptions.SetBitmapScalingMode(image, !TallerPreview && Math.Round(frame.Width * dpi.DpiScaleX) % 640 == 0 && Math.Round(frame.Height * dpi.DpiScaleY) % 400 == 0 ?
            BitmapScalingMode.NearestNeighbor : BitmapScalingMode.HighQuality);
        // The final slot may differ from the measure pass after wrapping or resizing.
        Child.Measure(frame.Size);
        Child.Arrange(frame);
        var actual = image.RenderSize;
        string dimensions = $"{Math.Round(actual.Width * dpi.DpiScaleX)} × {Math.Round(actual.Height * dpi.DpiScaleY)}";
        if (dimensions != DisplaySize)
        {
            DisplaySize = dimensions;
            Dispatcher.InvokeAsync(() => DisplayChanged?.Invoke());
        }
        return size;
    }

    internal static BitmapSource DoubleRows(BitmapSource frame)
    {
        const int stride = 640 * 4;
        if (frame.PixelWidth != 640 || frame.PixelHeight != 200 || frame.Format != PixelFormats.Bgra32)
            throw new ArgumentException("Expected a 640 × 200 BGRA frame.");
        var data = new byte[stride * 400];
        frame.CopyPixels(data, stride, 0);
        for (int y = 199; y >= 0; --y)
        {
            Buffer.BlockCopy(data, y*stride, data, 2*y*stride, stride);
            Buffer.BlockCopy(data, 2*y*stride, data, (2*y+1)*stride, stride);
        }
        var result = BitmapSource.Create(640,400,96,96,PixelFormats.Bgra32,null,data,stride);
        result.Freeze();
        return result;
    }
}
