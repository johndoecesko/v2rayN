using Avalonia.Data.Converters;

namespace v2rayN.Desktop.Converters;

/// <summary>
/// Latency badge tiers for the server list: Good &lt; 200 ms, Fair 200–499 ms,
/// Poor ≥ 500 ms or timeout (delay &lt; 0), Untested when there is no result (0).
/// </summary>
public static class LatencyTiers
{
    public const string Good = "Good";
    public const string Fair = "Fair";
    public const string Poor = "Poor";
    public const string Untested = "Untested";

    public static string Get(int delay)
    {
        return delay switch
        {
            0 => Untested,
            < 0 => Poor,
            < 200 => Good,
            < 500 => Fair,
            _ => Poor,
        };
    }
}

/// <summary>
/// <c>Classes.Good="{Binding Delay, Converter={StaticResource LatencyTierConverter}, ConverterParameter=Good}"</c>:
/// true when the delay falls in the tier named by the parameter.
/// </summary>
public class LatencyTierConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var delay = value is int i ? i : (value?.ToString()).ToInt();
        return string.Equals(LatencyTiers.Get(delay), parameter as string, StringComparison.Ordinal);
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        return null;
    }
}

/// <summary>
/// Badge text from <c>DelayVal</c>: "84 мс", «нет ответа» for timeouts, "—" when not tested;
/// non-numeric test messages (e.g. "Skip") are shown as they are.
/// </summary>
public class LatencyTextConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var text = value?.ToString();
        if (text.IsNullOrEmpty())
        {
            return "—";
        }
        if (!int.TryParse(text, out var delay))
        {
            return text;
        }
        return delay switch
        {
            0 => "—",
            < 0 => ResUI.LatencyTimeout,
            _ => string.Format(ResUI.LatencyMs, delay),
        };
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        return null;
    }
}
