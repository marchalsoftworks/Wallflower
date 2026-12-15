using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Button = System.Windows.Controls.Button;
using Brushes = System.Windows.Media.Brushes;
using Image = System.Windows.Controls.Image;
using MessageBox = System.Windows.MessageBox;
using SaveFileDialog = Microsoft.Win32.SaveFileDialog;

namespace IIgsWallpaperStudio;

internal sealed class ComparisonWindow : Window
{
    private readonly (string Label, BitmapSource Image)[] panels;
    private readonly Button saveButton;

    internal ComparisonWindow(BitmapSource original, BitmapSource filtered, BitmapSource converted, bool cropped)
    {
        panels = new[]
        {
            (cropped ? "Original (cropped)" : "Original", original),
            ("Filtered", filtered),
            ("IIGS Converted", converted)
        };
        Title = "Original, Filtered and IIGS Converted";
        Width = 1200;
        Height = 600;
        MinWidth = 600;
        MinHeight = 300;

        saveButton = new Button
        {
            Content = "Save Comparison",
            HorizontalAlignment = System.Windows.HorizontalAlignment.Right,
            Padding = new Thickness(12, 7, 12, 7),
            Margin = new Thickness(0, 8, 0, 0)
        };
        saveButton.Click += SaveComparison_Click;

        var layout = new DockPanel { Margin = new Thickness(12) };
        DockPanel.SetDock(saveButton, Dock.Bottom);
        layout.Children.Add(saveButton);
        layout.Children.Add(CreatePanels());
        Content = layout;
    }

    private Grid CreatePanels()
    {
        var grid = new Grid();
        for (int index = 0; index < panels.Length; index++)
        {
            var (label, image) = panels[index];
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            var panel = new DockPanel { Margin = new Thickness(5) };
            var heading = new TextBlock
            {
                Text = label,
                FontWeight = FontWeights.Bold,
                Margin = new Thickness(0, 0, 0, 8)
            };
            DockPanel.SetDock(heading, Dock.Top);
            panel.Children.Add(heading);
            var picture = new Image { Source = image, Stretch = index == 2 ? Stretch.Fill : Stretch.Uniform };
            if (index == 2)
                panel.Children.Add(new NativeViewport { Native = true, Child = picture,
                    UseLayoutRounding = true, SnapsToDevicePixels = true });
            else panel.Children.Add(picture);
            Grid.SetColumn(panel, index);
            grid.Children.Add(panel);
        }
        return grid;
    }

    private async void SaveComparison_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new SaveFileDialog
        {
            Title = "Save Comparison",
            Filter = "PNG image (*.png)|*.png|JPEG image (*.jpg;*.jpeg)|*.jpg;*.jpeg",
            AddExtension = true
        };
        if (dialog.ShowDialog(this) != true)
            return;

        string path = dialog.FileName;
        string extension = Path.GetExtension(path).ToLowerInvariant();
        if (extension is not (".png" or ".jpg" or ".jpeg"))
        {
            MessageBox.Show(this, "Use a .png, .jpg, or .jpeg extension.", "Save Comparison");
            return;
        }

        saveButton.IsEnabled = false;
        try
        {
            const int width = 1200, height = 560;
            var size = new System.Windows.Size(width, height);
            var canvas = new Border
            {
                Background = Brushes.White,
                Padding = new Thickness(12),
                Child = CreatePanels()
            };
            TextElement.SetForeground(canvas, Brushes.Black);
            canvas.Measure(size);
            canvas.Arrange(new Rect(size));
            canvas.UpdateLayout();
            var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(canvas);
            bitmap.Freeze();

            await Task.Run(() =>
            {
                BitmapEncoder encoder = extension == ".png"
                    ? new PngBitmapEncoder()
                    : new JpegBitmapEncoder { QualityLevel = 92 };
                encoder.Frames.Add(BitmapFrame.Create(bitmap));
                using var file = File.Create(path);
                encoder.Save(file);
            });
        }
        catch (Exception ex)
        {
            if (IsLoaded)
                MessageBox.Show(this, ex.Message, "Unable to save comparison");
            else
                MessageBox.Show(ex.Message, "Unable to save comparison");
        }
        finally
        {
            saveButton.IsEnabled = true;
        }
    }
}
