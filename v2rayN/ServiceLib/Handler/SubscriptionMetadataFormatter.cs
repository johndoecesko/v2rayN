using System.Globalization;

namespace ServiceLib.Handler;

/// <summary>
/// Display strings for subscription traffic/expiry metadata stored on <see cref="SubItem"/>.
/// </summary>
public static class SubscriptionMetadataFormatter
{
    /// <summary>Warn when less than this share of the traffic quota is left.</summary>
    public const double LowTrafficRatio = 0.1;

    /// <summary>Warn when the subscription expires within this many days.</summary>
    public const int ExpiryWarningDays = 3;

    public static bool HasUsageInfo(SubItem? item)
    {
        return item is not null
               && (item.UploadBytes is not null || item.DownloadBytes is not null
                   || item.TotalBytes is not null || item.ExpireAt is not null);
    }

    public static long GetUsedBytes(SubItem item)
    {
        return Math.Max(0, item.UploadBytes ?? 0) + Math.Max(0, item.DownloadBytes ?? 0);
    }

    /// <summary>Remaining bytes, or null when the quota is unknown or unlimited (0).</summary>
    public static long? GetRemainingBytes(SubItem item)
    {
        if (item.TotalBytes is not > 0)
        {
            return null;
        }
        return Math.Max(0, item.TotalBytes.Value - GetUsedBytes(item));
    }

    /// <summary>Whole days left until expiry (partial days round up), negative/zero when expired.</summary>
    public static int? GetDaysLeft(SubItem item, DateTimeOffset now)
    {
        if (item.ExpireAt is not > 0)
        {
            return null;
        }
        var seconds = item.ExpireAt.Value - now.ToUnixTimeSeconds();
        return seconds <= 0 ? 0 : (int)Math.Min(int.MaxValue, Math.Ceiling(seconds / 86400d));
    }

    public static bool IsExpired(SubItem item, DateTimeOffset now)
    {
        return item.ExpireAt is > 0 && item.ExpireAt.Value <= now.ToUnixTimeSeconds();
    }

    /// <summary>True when less than 10% of the quota is left or the subscription expires within 3 days.</summary>
    public static bool IsWarning(SubItem? item, DateTimeOffset now)
    {
        if (item is null)
        {
            return false;
        }
        var remaining = GetRemainingBytes(item);
        if (remaining is not null && remaining.Value < item.TotalBytes!.Value * LowTrafficRatio)
        {
            return true;
        }
        return item.ExpireAt is > 0
               && item.ExpireAt.Value - now.ToUnixTimeSeconds() < ExpiryWarningDays * 86400L;
    }

    /// <summary>Subscription list line, e.g. "Used 12.3 / 100 GB · until 31.12.2026".</summary>
    public static string FormatUsage(SubItem? item, DateTimeOffset now)
    {
        if (!HasUsageInfo(item))
        {
            return string.Empty;
        }

        var parts = new List<string>();
        if (item.UploadBytes is not null || item.DownloadBytes is not null || item.TotalBytes is not null)
        {
            var used = GetUsedBytes(item);
            string traffic;
            if (item.TotalBytes is > 0)
            {
                var unit = GetUnitIndex(Math.Max(used, item.TotalBytes.Value));
                traffic = $"{FormatNumber(used, unit)} / {FormatNumber(item.TotalBytes.Value, unit)} {GetUnitName(unit)}";
            }
            else
            {
                var unit = GetUnitIndex(used);
                traffic = $"{FormatNumber(used, unit)} {GetUnitName(unit)} / ∞";
            }
            parts.Add(string.Format(ResUI.SubUsageFormat, traffic));
        }

        if (item.ExpireAt is > 0)
        {
            parts.Add(IsExpired(item, now)
                ? ResUI.SubExpired
                : string.Format(ResUI.SubExpiresFormat, FormatDate(item.ExpireAt.Value)));
        }

        return string.Join(" · ", parts);
    }

    /// <summary>Compact dashboard text, e.g. "87.7 GB left · 19 d".</summary>
    public static string FormatRemaining(SubItem? item, DateTimeOffset now)
    {
        if (!HasUsageInfo(item))
        {
            return string.Empty;
        }
        if (IsExpired(item, now))
        {
            return ResUI.SubExpired;
        }

        var parts = new List<string>();
        var remaining = GetRemainingBytes(item);
        if (remaining is not null)
        {
            parts.Add(string.Format(ResUI.SubRemainingFormat, FormatBytes(remaining.Value)));
        }
        else if (item.TotalBytes == 0)
        {
            parts.Add(ResUI.SubUnlimited);
        }

        var days = GetDaysLeft(item, now);
        if (days is not null)
        {
            parts.Add(string.Format(ResUI.SubDaysLeftFormat, days.Value));
        }

        return string.Join(" · ", parts);
    }

    public static string FormatBytes(long bytes)
    {
        var unit = GetUnitIndex(bytes);
        return $"{FormatNumber(bytes, unit)} {GetUnitName(unit)}";
    }

    private static int GetUnitIndex(long bytes)
    {
        var unit = 0;
        double size = bytes;
        while (size >= 1024 && unit < 5)
        {
            size /= 1024;
            unit++;
        }
        return unit;
    }

    private static string FormatNumber(long bytes, int unit)
    {
        var size = bytes / Math.Pow(1024, unit);
        return size.ToString(size >= 100 ? "0" : "0.#", CultureInfo.InvariantCulture);
    }

    private static string GetUnitName(int unit)
    {
        var names = (ResUI.SubTrafficUnits ?? string.Empty).Split('|');
        string[] fallback = ["B", "KB", "MB", "GB", "TB", "PB"];
        return names.Length == fallback.Length ? names[unit] : fallback[unit];
    }

    private static string FormatDate(long unixSeconds)
    {
        try
        {
            return DateTimeOffset.FromUnixTimeSeconds(unixSeconds).ToLocalTime()
                .ToString("d", CultureInfo.CurrentUICulture);
        }
        catch (ArgumentOutOfRangeException)
        {
            return unixSeconds.ToString(CultureInfo.InvariantCulture);
        }
    }
}
