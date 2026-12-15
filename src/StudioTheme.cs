using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Color = System.Windows.Media.Color;

namespace IIgsWallpaperStudio;

internal static class StudioTheme
{
    private static readonly string PreferenceFile = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "IIgsWallpaperStudio", "flavor.txt");

    internal sealed class Flavor(string name, byte red, byte green, byte blue)
    {
        public string Name { get; } = name;
        public SolidColorBrush Swatch { get; } = CreateBrush(Color.FromRgb(red, green, blue));
    }

    private static readonly Flavor DarkFlavor = new("Dark", 0x20, 0x23, 0x32);

    internal static IReadOnlyList<Flavor> Flavors { get; } = Array.AsReadOnly(new[]
    {
        new Flavor("White", 0xFF, 0xFF, 0xFF),
        new Flavor("Green", 0x61, 0xBB, 0x46),
        new Flavor("Yellow", 0xFD, 0xB8, 0x27),
        new Flavor("Orange", 0xF5, 0x82, 0x1F),
        new Flavor("Red", 0xE0, 0x3A, 0x3E),
        new Flavor("Purple", 0x96, 0x3D, 0x97),
        new Flavor("Blue", 0x00, 0x9D, 0xDC),
        DarkFlavor
    });

    internal static Flavor CurrentFlavor { get; private set; } = Flavors[0];

    private static readonly Lazy<BitmapImage> LightLogo = new(() => LoadLogo("MarchalSoftWorks.png"));
    private static readonly Lazy<BitmapImage> DarkLogo = new(() => LoadLogo("MarchalSoftWorks.Dark.png"));

    private static BitmapImage LoadLogo(string fileName)
    {
        var image = new BitmapImage(new Uri($"pack://application:,,,/{fileName}", UriKind.Absolute));
        image.Freeze();
        return image;
    }

    internal static void Initialize()
    {
        try
        {
            if (File.Exists(PreferenceFile))
            {
                string name = File.ReadAllText(PreferenceFile).Trim();
                CurrentFlavor = Flavors.FirstOrDefault(flavor => flavor.Name == name) ?? Flavors[0];
            }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }

        Apply();
    }

    internal static void SelectFlavor(Flavor flavor)
    {
        CurrentFlavor = flavor;
        Apply();
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(PreferenceFile)!);
            File.WriteAllText(PreferenceFile, flavor.Name);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private static void Apply()
    {
        Color accent = CurrentFlavor.Swatch.Color;
        var background = Color.FromRgb(0xF2, 0xF4, 0xF8);
        var panel = Color.FromRgb(0xFF, 0xFF, 0xFF);
        var border = Color.FromRgb(0xA6, 0xAF, 0xBF);
        var text = Color.FromRgb(0x18, 0x21, 0x36);
        var secondary = Color.FromRgb(0x46, 0x53, 0x6A);
        if (CurrentFlavor == DarkFlavor)
        {
            background = accent;
            panel = Color.FromRgb(0x15, 0x17, 0x22);
            border = Color.FromRgb(0x62, 0x69, 0x82);
            text = Color.FromRgb(0xF3, 0xF3, 0xF5);
            secondary = Color.FromRgb(0xCB, 0xD1, 0xE2);
        }
        else if (CurrentFlavor != Flavors[0])
        {
            background = Tint(panel, accent, 0.33);
            border = Tint(border, accent, 0.72);
        }

        var resources = System.Windows.Application.Current.Resources;
        resources["ThemeBackground"] = CreateBrush(background);
        resources["ThemePanel"] = CreateBrush(panel);
        resources["ThemeBorder"] = CreateBrush(border);
        resources["ThemeText"] = CreateBrush(text);
        resources["ThemePreviewStatus"] = CreateBrush(CurrentFlavor == DarkFlavor ? Color.FromRgb(255,255,255) : text);
        resources["ThemeLogo"] = CurrentFlavor == DarkFlavor ? DarkLogo.Value : LightLogo.Value;
        resources["ThemeSecondary"] = CreateBrush(secondary);
    }

    private static Color Tint(Color surface, Color accent, double strength)
    {
        byte Mix(byte light, byte color) => (byte)Math.Round(light + (color - light) * strength);
        return Color.FromRgb(Mix(surface.R, accent.R), Mix(surface.G, accent.G), Mix(surface.B, accent.B));
    }

    private static SolidColorBrush CreateBrush(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    internal static Window ApplyTo(Window window)
    {
        window.FontFamily = new System.Windows.Media.FontFamily("Segoe UI");
        window.FontWeight = System.Windows.FontWeights.Bold;
        window.SetResourceReference(Window.BackgroundProperty, "ThemeBackground");
        window.SetResourceReference(Window.ForegroundProperty, "ThemeText");
        return window;
    }
}
