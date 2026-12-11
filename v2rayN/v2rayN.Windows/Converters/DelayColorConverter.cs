using System.Windows.Media;

namespace v2rayN.Converters;

public class DelayColorConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture)
    {
        var delay = (value?.ToString()).ToInt();

        // Same tiers as the Avalonia latency pill: green < 200 ms, amber 200-499 ms,
        // red >= 500 ms or timeout (< 0), grey when not tested (0).
        return delay switch
        {
            0 => new SolidColorBrush(Color.FromRgb(0x5A, 0x6A, 0x85)),
            < 0 => new SolidColorBrush(Color.FromRgb(0xDC, 0x26, 0x26)),
            < 200 => new SolidColorBrush(Color.FromRgb(0x16, 0xA3, 0x4A)),
            < 500 => new SolidColorBrush(Color.FromRgb(0xD9, 0x77, 0x06)),
            _ => new SolidColorBrush(Color.FromRgb(0xDC, 0x26, 0x26))
        };
    }

    public object? ConvertBack(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture)
    {
        return null;
    }
}
