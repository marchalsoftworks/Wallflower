using System.Globalization;
using System.Windows;
using System.Windows.Media;
using Brush = System.Windows.Media.Brush;
using Color = System.Windows.Media.Color;
using Pen = System.Windows.Media.Pen;
using Point = System.Windows.Point;

namespace IIgsWallpaperStudio;

internal sealed class FinderGuide : FrameworkElement
{
    private const double WidthAtScale = 640;
    private const double HeightAtScale = 400;
    private static readonly Brush Fill = MakeBrush(192, 20, 40, 54);
    private static readonly Brush WindowFill = MakeBrush(80, 20, 40, 54);
    private static readonly Brush Ink = MakeBrush(255, 207, 248, 247);
    private static readonly Pen Outline = new(Ink, 1.5) { DashStyle = DashStyles.Dash };
    private static readonly (double X, double Y)[] DiskPositions =
        { (464, 67), (464, 137), (570, 67), (570, 137), (570, 207), (570, 277) };
    private bool showWindow;
    internal bool FillViewport { get; init; }

    internal void SetSampleWindow(bool visible)
    {
        showWindow = visible;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext drawing)
    {
        base.OnRender(drawing);
        if (ActualWidth <= 0 || ActualHeight <= 0) return;
        var viewport = new Rect(0, 0, ActualWidth, ActualHeight);
        Draw(drawing, FillViewport ? viewport : ScreenBounds(viewport, cover: false), showWindow, VisualTreeHelper.GetDpi(this).PixelsPerDip);
    }

    internal static Rect ScreenBounds(Rect region, bool cover)
    {
        double horizontal = region.Width / WidthAtScale, vertical = region.Height / HeightAtScale;
        double scale = cover ? Math.Max(horizontal, vertical) : Math.Min(horizontal, vertical);
        double width = scale * WidthAtScale, height = scale * HeightAtScale;
        return new Rect(region.X + (region.Width - width) / 2, region.Y + (region.Height - height) / 2, width, height);
    }

    internal static void Draw(DrawingContext drawing, Rect screen, bool showWindow, double pixelsPerDip)
    {
        if (screen.Width <= 0 || screen.Height <= 0) return;
        drawing.PushTransform(new MatrixTransform(new Matrix(screen.Width / WidthAtScale, 0, 0,
            screen.Height / HeightAtScale, screen.X, screen.Y)));

        if (showWindow)
        {
            drawing.DrawRoundedRectangle(WindowFill, Outline, new Rect(44, 92, 335, 216), 8, 8);
            drawing.DrawRoundedRectangle(Fill, Outline, new Rect(44, 92, 335, 27), 8, 8);
            DrawLabel(drawing, "Sample window", 57, 96, pixelsPerDip);
        }

        drawing.DrawRectangle(Fill, Outline, new Rect(1, 1, 638, 23));
        DrawLabel(drawing, "Menu bar", 12, 3, pixelsPerDip);

        foreach (var (x, y) in DiskPositions)
            DrawIcon(drawing, "Disk", x, y, pixelsPerDip);
        DrawIcon(drawing, "Trash", 570, 347, pixelsPerDip);
        drawing.Pop();
    }

    private static void DrawIcon(DrawingContext drawing, string label, double x, double y, double pixelsPerDip)
    {
        drawing.DrawRoundedRectangle(Fill, Outline, new Rect(x - 27, y - 10, 54, 22), 5, 5);
        drawing.DrawRoundedRectangle(Fill, null, new Rect(x - 36, y + 15, 72, 19), 4, 4);
        DrawLabel(drawing, label, x, y + 15, pixelsPerDip, centered: true);
    }

    private static void DrawLabel(DrawingContext drawing, string label, double x, double y, double pixelsPerDip, bool centered = false)
    {
        var text = new FormattedText(label, CultureInfo.CurrentUICulture, System.Windows.FlowDirection.LeftToRight,
            new Typeface("Segoe UI"), 14, Ink, pixelsPerDip);
        drawing.DrawText(text, new Point(centered ? x - text.Width / 2 : x, y));
    }

    private static Brush MakeBrush(byte alpha, byte red, byte green, byte blue)
    {
        var brush = new SolidColorBrush(Color.FromArgb(alpha, red, green, blue));
        brush.Freeze();
        return brush;
    }
}
