using System.Globalization;
using System.Windows.Data;

namespace IIgsWallpaperStudio;

public sealed class SaturationPosition : IValueConverter
{
    // Each half of the slider occupies the same physical distance.
    public static double ToPercent(double position) => position > 0 ? position / 2 : position;
    public static double FromPercent(double percent) => percent > 0 ? percent * 2 : percent;

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        => ToPercent((double)value).ToString("0", culture);

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => int.TryParse(value as string, NumberStyles.Integer, culture, out int percent)
            ? FromPercent(percent) : System.Windows.Data.Binding.DoNothing;
}
