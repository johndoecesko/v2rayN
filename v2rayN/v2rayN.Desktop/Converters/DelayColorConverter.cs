using Avalonia.Data.Converters;

namespace v2rayN.Desktop.Converters;

/// <summary>
/// Plain foreground colour for a delay value. The server list now uses the latency pill
/// (<see cref="LatencyTierConverter"/>); this converter follows the same thresholds.
/// </summary>
public class DelayColorConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var delay = (value?.ToString()).ToInt();

        return LatencyTiers.Get(delay) switch
        {
            LatencyTiers.Good => new SolidColorBrush(Color.Parse("#16A34A")),
            LatencyTiers.Fair => new SolidColorBrush(Color.Parse("#D97706")),
            LatencyTiers.Poor => new SolidColorBrush(Color.Parse("#DC2626")),
            _ => new SolidColorBrush(Color.Parse("#5A6A85")),
        };
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        return null;
    }
}
