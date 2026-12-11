using System.Globalization;

namespace ServiceLib.Handler;

/// <summary>
/// Subscription metadata sent by panels (Remnawave, Marzban, 3x-ui, ...) in response headers.
/// </summary>
public sealed class SubscriptionMetadata
{
    public long? UploadBytes { get; set; }
    public long? DownloadBytes { get; set; }

    /// <summary>Traffic quota in bytes; 0 means unlimited.</summary>
    public long? TotalBytes { get; set; }

    /// <summary>Expiry as unix seconds; null when absent or 0 (no expiry).</summary>
    public long? ExpireAt { get; set; }

    public string? ProfileTitle { get; set; }
    public int? UpdateIntervalHours { get; set; }
    public string? SupportUrl { get; set; }
    public string? WebPageUrl { get; set; }

    public bool HasUserInfo => UploadBytes is not null || DownloadBytes is not null || TotalBytes is not null || ExpireAt is not null;

    public bool IsEmpty => !HasUserInfo
                           && ProfileTitle is null
                           && UpdateIntervalHours is null
                           && SupportUrl is null
                           && WebPageUrl is null;
}

/// <summary>
/// Pure parsing of subscription metadata headers. Never throws on malformed input.
/// </summary>
public static class SubscriptionMetadataParser
{
    public const string UserInfoHeader = "subscription-userinfo";
    public const string ProfileTitleHeader = "profile-title";
    public const string UpdateIntervalHeader = "profile-update-interval";
    public const string SupportUrlHeader = "support-url";
    public const string WebPageUrlHeader = "profile-web-page-url";

    private const int MaxTitleLength = 128;
    private const int MaxUrlLength = 2048;

    /// <summary>Longest update interval adopted from a provider: 30 days.</summary>
    public const int MaxUpdateIntervalHours = 24 * 30;

    private static readonly string[] _allowedUrlSchemes = ["http", "https", "tg"];

    public static SubscriptionMetadata Parse(IEnumerable<KeyValuePair<string, string>>? headers)
    {
        var metadata = new SubscriptionMetadata();
        if (headers is null)
        {
            return metadata;
        }

        ParseUserInfo(GetHeader(headers, UserInfoHeader), metadata);
        metadata.ProfileTitle = ParseProfileTitle(GetHeader(headers, ProfileTitleHeader));
        metadata.UpdateIntervalHours = ParseUpdateIntervalHours(GetHeader(headers, UpdateIntervalHeader));
        metadata.SupportUrl = ParseUrl(GetHeader(headers, SupportUrlHeader));
        metadata.WebPageUrl = ParseUrl(GetHeader(headers, WebPageUrlHeader));
        return metadata;
    }

    /// <summary>
    /// Parses "upload=1; download=2; total=3; expire=4" (any order, any spacing, unknown keys ignored).
    /// </summary>
    public static void ParseUserInfo(string? value, SubscriptionMetadata metadata)
    {
        if (value.IsNullOrEmpty())
        {
            return;
        }

        foreach (var part in value.Split(new[] { ';', ',' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var index = part.IndexOf('=');
            if (index <= 0)
            {
                continue;
            }
            var key = part[..index].Trim();
            var number = ParseNonNegativeLong(part[(index + 1)..]);
            if (number is null)
            {
                continue;
            }

            if (key.Equals("upload", StringComparison.OrdinalIgnoreCase))
            {
                metadata.UploadBytes = number;
            }
            else if (key.Equals("download", StringComparison.OrdinalIgnoreCase))
            {
                metadata.DownloadBytes = number;
            }
            else if (key.Equals("total", StringComparison.OrdinalIgnoreCase))
            {
                metadata.TotalBytes = number;
            }
            else if (key.Equals("expire", StringComparison.OrdinalIgnoreCase))
            {
                metadata.ExpireAt = number > 0 ? number : null;
            }
        }
    }

    /// <summary>
    /// Plain title or "base64:&lt;utf-8 base64&gt;". Control characters are removed.
    /// </summary>
    public static string? ParseProfileTitle(string? value)
    {
        var title = value?.Trim();
        if (title.IsNullOrEmpty())
        {
            return null;
        }

        if (title.StartsWith("base64:", StringComparison.OrdinalIgnoreCase))
        {
            title = DecodeBase64(title["base64:".Length..]);
            if (title is null)
            {
                return null;
            }
        }

        var sb = new StringBuilder(title.Length);
        foreach (var c in title)
        {
            if (!char.IsControl(c))
            {
                sb.Append(c);
            }
        }
        title = sb.ToString().Trim();
        if (title.Length > MaxTitleLength)
        {
            title = title[..MaxTitleLength].TrimEnd();
        }
        return title.IsNullOrEmpty() ? null : title;
    }

    /// <summary>Interval in hours (fractions are rounded up), limited to <see cref="MaxUpdateIntervalHours"/>.</summary>
    public static int? ParseUpdateIntervalHours(string? value)
    {
        var text = value?.Trim();
        if (text.IsNullOrEmpty())
        {
            return null;
        }
        if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var hours)
            || double.IsNaN(hours) || double.IsInfinity(hours) || hours <= 0)
        {
            return null;
        }
        return (int)Math.Min(Math.Ceiling(hours), MaxUpdateIntervalHours);
    }

    /// <summary>Absolute http(s) or tg:// URL, otherwise null (nothing else is ever opened).</summary>
    public static string? ParseUrl(string? value)
    {
        var text = value?.Trim();
        if (text.IsNullOrEmpty() || text.Length > MaxUrlLength || text.Any(c => char.IsControl(c)))
        {
            return null;
        }
        if (!Uri.TryCreate(text, UriKind.Absolute, out var uri)
            || !_allowedUrlSchemes.Contains(uri.Scheme, StringComparer.OrdinalIgnoreCase))
        {
            return null;
        }
        return uri.AbsoluteUri;
    }

    private static string? GetHeader(IEnumerable<KeyValuePair<string, string>> headers, string name)
    {
        foreach (var header in headers)
        {
            if (string.Equals(header.Key?.Trim(), name, StringComparison.OrdinalIgnoreCase))
            {
                return header.Value;
            }
        }
        return null;
    }

    private static long? ParseNonNegativeLong(string text)
    {
        text = text.Trim();
        if (long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number))
        {
            return number >= 0 ? number : null;
        }
        if (double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var dbl)
            && !double.IsNaN(dbl) && !double.IsInfinity(dbl) && dbl >= 0 && dbl < long.MaxValue)
        {
            return (long)dbl;
        }
        return null;
    }

    private static string? DecodeBase64(string text)
    {
        var data = text.Trim().Replace('-', '+').Replace('_', '/');
        data = data.TrimEnd('=');
        if (data.Length == 0)
        {
            return null;
        }
        data = data.PadRight(data.Length + ((4 - (data.Length % 4)) % 4), '=');
        try
        {
            var bytes = Convert.FromBase64String(data);
            return new UTF8Encoding(false, true).GetString(bytes);
        }
        catch (Exception ex) when (ex is FormatException or ArgumentException)
        {
            return null;
        }
    }
}
