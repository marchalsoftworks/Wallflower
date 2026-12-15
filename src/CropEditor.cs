using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Brush = System.Windows.Media.Brush;
using Brushes = System.Windows.Media.Brushes;
using Color = System.Windows.Media.Color;
using Cursors = System.Windows.Input.Cursors;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using MouseEventArgs = System.Windows.Input.MouseEventArgs;
using Pen = System.Windows.Media.Pen;
using Point = System.Windows.Point;

namespace IIgsWallpaperStudio;

internal sealed class CropEditor : FrameworkElement
{
    internal enum Aspect { Standard, Taller, Free }
    private int unitWidth = 8, unitHeight = 5;
    private double ScreenRatio => (double)unitWidth / unitHeight;
    private const double HandleSize = 12;
    private static readonly Pen FramePen = new(Brushes.White, 2);
    private static readonly Pen HandlePen = new(Brushes.Black, 1);
    private static readonly Brush Shade = new SolidColorBrush(Color.FromArgb(165, 0, 0, 0));
    private BitmapSource? image;
    private Rect selection;
    private double sourceWidth, sourceHeight;
    private int originalWidth, originalHeight;
    private bool locked;
    private bool showFinder, showFinderWindow;
    private int? dragHandle;
    private Point dragStart;
    private Rect dragSelection;

    internal CropEditor()
    {
        Focusable = true;
        System.Windows.Automation.AutomationProperties.SetName(this, "Image crop frame");
    }

    internal ImageOrientation Orientation { get; private set; }

    internal void Begin(BitmapSource source, int width, int height, Int32Rect? previous, Aspect lockRatio, ImageOrientation orientation)
    {
        image = source;
        originalWidth = width;
        originalHeight = height;
        Orientation = orientation;
        (sourceWidth, sourceHeight) = orientation.Size(width, height);
        selection = previous is { } crop ? new Rect(crop.X, crop.Y, crop.Width, crop.Height)
            : new Rect(0, 0, sourceWidth, sourceHeight);
        SetAspectLock(lockRatio);
    }

    internal void Mirror()
    {
        selection.X = sourceWidth - selection.Right;
        Orientation = new ImageOrientation((4 - Orientation.Turns) % 4, -Orientation.Angle, !Orientation.Mirrored);
        InvalidateVisual();
    }

    internal void Rotate(int direction)
    {
        var rotated = direction > 0
            ? new Rect(sourceHeight - selection.Bottom, selection.Left, selection.Height, selection.Width)
            : new Rect(selection.Top, sourceWidth - selection.Right, selection.Height, selection.Width);
        double previousWidth = selection.Width;
        (sourceWidth, sourceHeight) = (sourceHeight, sourceWidth);
        Orientation = Orientation with { Turns = (Orientation.Turns + direction + 4) % 4 };

        double width = locked ? Math.Min(previousWidth, Math.Min(sourceWidth, sourceHeight * ScreenRatio)) : rotated.Width;
        double height = locked ? width / ScreenRatio : rotated.Height;
        double x = Math.Clamp(rotated.X + (rotated.Width - width) / 2, 0, Math.Max(0, sourceWidth - width));
        double y = Math.Clamp(rotated.Y + (rotated.Height - height) / 2, 0, Math.Max(0, sourceHeight - height));
        selection = new Rect(x, y, width, height);
        InvalidateVisual();
    }

    internal void SetStraighten(double angle)
    {
        Orientation = Orientation with { Angle = angle };
        InvalidateVisual();
    }

    internal void SetAspectLock(Aspect value)
    {
        locked = value != Aspect.Free;
        (unitWidth, unitHeight) = value == Aspect.Taller ? (4, 3) : (8, 5);
        if (locked && !selection.IsEmpty && selection.Width > 0)
        {
            double width = Math.Min(selection.Width, selection.Height * ScreenRatio);
            double height = width / ScreenRatio;
            selection = new Rect(selection.X + (selection.Width - width) / 2,
                selection.Y + (selection.Height - height) / 2, width, height);
        }
        InvalidateVisual();
    }

    internal void End()
    {
        if (IsMouseCaptured) ReleaseMouseCapture();
        image = null;
    }

    internal void SetFinderGuide(bool visible, bool showWindow)
    {
        showFinder = visible;
        showFinderWindow = showWindow;
        InvalidateVisual();
    }

    internal Int32Rect GetCrop()
    {
        if (locked && sourceWidth >= unitWidth && sourceHeight >= unitHeight)
        {
            int maxUnits = (int)Math.Min(sourceWidth / unitWidth, sourceHeight / unitHeight);
            int units = Math.Clamp((int)Math.Round(selection.Width / unitWidth), 1, maxUnits);
            int width = unitWidth * units, height = unitHeight * units;
            int x = Math.Clamp((int)Math.Round(selection.X + (selection.Width - width) / 2), 0, (int)sourceWidth - width);
            int y = Math.Clamp((int)Math.Round(selection.Y + (selection.Height - height) / 2), 0, (int)sourceHeight - height);
            return new Int32Rect(x, y, width, height);
        }
        return CropRegion.Map(selection, (int)sourceWidth, (int)sourceHeight, (int)sourceWidth, (int)sourceHeight);
    }

    private Rect ImageBounds
    {
        get
        {
            double scale = Math.Min(ActualWidth / sourceWidth, ActualHeight / sourceHeight);
            double width = sourceWidth * scale, height = sourceHeight * scale;
            return new Rect((ActualWidth - width) / 2, (ActualHeight - height) / 2, width, height);
        }
    }

    protected override void OnRender(DrawingContext drawing)
    {
        base.OnRender(drawing);
        if (image is null || ActualWidth <= 0 || ActualHeight <= 0) return;
        Rect bounds = ImageBounds;
        Rect frame = DisplayFrame(bounds);
        double centerX = bounds.X + bounds.Width / 2, centerY = bounds.Y + bounds.Height / 2;
        double scale = bounds.Width / sourceWidth;
        double width = originalWidth * scale, height = originalHeight * scale;
        drawing.PushClip(new RectangleGeometry(bounds));
        drawing.PushTransform(new MatrixTransform(Orientation.Transform(centerX, centerY, sourceWidth, sourceHeight)));
        drawing.DrawImage(image, new Rect(centerX - width / 2, centerY - height / 2, width, height));
        drawing.Pop();
        drawing.Pop();
        drawing.DrawGeometry(Shade, null, new CombinedGeometry(GeometryCombineMode.Exclude,
            new RectangleGeometry(bounds), new RectangleGeometry(frame)));
        if (showFinder && frame.Width > 0 && frame.Height > 0)
        {
            // With a free crop, guides in the letterbox area do not overlap the image.
            Rect screen = locked ? frame : FinderGuide.ScreenBounds(frame, cover: true);
            drawing.PushClip(new RectangleGeometry(frame));
            FinderGuide.Draw(drawing, screen, showFinderWindow, VisualTreeHelper.GetDpi(this).PixelsPerDip);
            drawing.Pop();
        }
        drawing.DrawRectangle(null, FramePen, frame);
        drawing.DrawRectangle(null, HandlePen, new Rect(frame.X, frame.Y, frame.Width, frame.Height));
        if (Orientation.Angle != 0)
        {
            var guide = new Pen(Shade, 1) { DashStyle = DashStyles.Dash };
            for (int division = 1; division <= 2; division++)
            {
                double x = frame.Left + frame.Width * division / 3, y = frame.Top + frame.Height * division / 3;
                drawing.DrawLine(guide, new Point(x, frame.Top), new Point(x, frame.Bottom));
                drawing.DrawLine(guide, new Point(frame.Left, y), new Point(frame.Right, y));
            }
        }
        for (int corner = 0; corner < 4; corner++)
        {
            Point p = Corner(frame, corner);
            drawing.DrawRectangle(Brushes.White, HandlePen,
                new Rect(p.X - HandleSize / 2, p.Y - HandleSize / 2, HandleSize, HandleSize));
        }
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        if (image is null || ActualWidth <= 0 || ActualHeight <= 0) return;
        Point p = e.GetPosition(this);
        Rect bounds = ImageBounds;
        Rect frame = DisplayFrame(bounds);
        int? handle = HitHandle(p, frame);
        if (handle is null && !frame.Contains(p)) return;
        Focus();
        if (!CaptureMouse()) return;
        dragHandle = handle ?? -1;
        dragStart = SourcePoint(p, bounds);
        dragSelection = selection;
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (image is null || ActualWidth <= 0 || ActualHeight <= 0) return;
        Point p = e.GetPosition(this);
        Rect bounds = ImageBounds;
        if (dragHandle is { } handle && IsMouseCaptured)
        {
            Vector delta = SourcePoint(p, bounds) - dragStart;
            if (handle < 0)
                Move(dragSelection, delta);
            else
                Resize(dragSelection, handle, delta);
            InvalidateVisual();
        }
        else
        {
            Rect frame = DisplayFrame(bounds);
            Cursor = HitHandle(p, frame) switch
            {
                0 or 3 => Cursors.SizeNWSE,
                1 or 2 => Cursors.SizeNESW,
                _ => frame.Contains(p) ? Cursors.SizeAll : Cursors.Arrow
            };
        }
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (IsMouseCaptured) ReleaseMouseCapture();
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        dragHandle = null;
        base.OnLostMouseCapture(e);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        double step = Math.Max(1, Math.Round(Math.Max(sourceWidth, sourceHeight) / 500));
        Vector delta = e.Key switch
        {
            Key.Left => new Vector(-step, 0),
            Key.Right => new Vector(step, 0),
            Key.Up => new Vector(0, -step),
            Key.Down => new Vector(0, step),
            _ => new Vector()
        };
        if (delta.LengthSquared == 0) return;
        if ((Keyboard.Modifiers & ModifierKeys.Shift) == 0)
            Move(selection, delta);
        else
            Resize(selection, 3, delta);
        InvalidateVisual();
        e.Handled = true;
    }

    private void Move(Rect initial, Vector delta)
    {
        selection = new Rect(Math.Clamp(initial.X + delta.X, 0, Math.Max(0, sourceWidth - initial.Width)),
            Math.Clamp(initial.Y + delta.Y, 0, Math.Max(0, sourceHeight - initial.Height)), initial.Width, initial.Height);
    }

    private void Resize(Rect initial, int corner, Vector delta)
    {
        Point anchor = Corner(initial, 3 - corner);
        Point moving = Corner(initial, corner) + delta;
        int sx = (corner & 1) == 0 ? -1 : 1;
        int sy = (corner & 2) == 0 ? -1 : 1;
        double maxWidth = sx < 0 ? anchor.X : sourceWidth - anchor.X;
        double maxHeight = sy < 0 ? anchor.Y : sourceHeight - anchor.Y;
        if (maxWidth <= 0 || maxHeight <= 0) return;
        double width = (moving.X - anchor.X) * sx, height = (moving.Y - anchor.Y) * sy;
        if (locked)
        {
            double max = Math.Min(maxWidth, maxHeight * ScreenRatio);
            double projected = (ScreenRatio * ScreenRatio * width + ScreenRatio * height) / (ScreenRatio * ScreenRatio + 1);
            width = Math.Clamp(projected, Math.Min(8, max), max);
            height = width / ScreenRatio;
        }
        else
        {
            width = Math.Clamp(width, Math.Min(1, maxWidth), maxWidth);
            height = Math.Clamp(height, Math.Min(1, maxHeight), maxHeight);
        }
        selection = new Rect(sx < 0 ? anchor.X - width : anchor.X, sy < 0 ? anchor.Y - height : anchor.Y, width, height);
    }

    private Point SourcePoint(Point p, Rect bounds) =>
        new((p.X - bounds.X) * sourceWidth / bounds.Width, (p.Y - bounds.Y) * sourceHeight / bounds.Height);

    private Rect DisplayFrame(Rect bounds)
    {
        double scale = bounds.Width / sourceWidth;
        return new Rect(bounds.X + selection.X * scale, bounds.Y + selection.Y * scale,
            selection.Width * scale, selection.Height * scale);
    }

    private static Point Corner(Rect r, int corner) =>
        new((corner & 1) == 0 ? r.Left : r.Right, (corner & 2) == 0 ? r.Top : r.Bottom);

    private static int? HitHandle(Point p, Rect frame)
    {
        for (int i = 0; i < 4; i++)
        {
            Point corner = Corner(frame, i);
            if (Math.Abs(p.X - corner.X) <= HandleSize / 2 && Math.Abs(p.Y - corner.Y) <= HandleSize / 2)
                return i;
        }
        return null;
    }
}
