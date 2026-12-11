namespace ServiceLib.Tests.Handler;

public class SubscriptionMetadataFormatterTests
{
    private const long GB = 1024L * 1024 * 1024;
    private static readonly DateTimeOffset Now = new(2026, 12, 11, 12, 0, 0, TimeSpan.Zero);

    private static long DaysFromNow(double days) => Now.ToUnixTimeSeconds() + (long)(days * 86400);

    [Test]
    public async Task NoMetadata_ShouldProduceEmptyTextAndNoWarning()
    {
        var item = new SubItem { Remarks = "sub", Url = "https://example.com/sub" };

        await SubscriptionMetadataFormatter.HasUsageInfo(item).Should().BeFalse();
        await SubscriptionMetadataFormatter.FormatUsage(item, Now).Should().BeEqualTo(string.Empty);
        await SubscriptionMetadataFormatter.FormatRemaining(item, Now).Should().BeEqualTo(string.Empty);
        await SubscriptionMetadataFormatter.IsWarning(item, Now).Should().BeFalse();
        await SubscriptionMetadataFormatter.FormatRemaining(null, Now).Should().BeEqualTo(string.Empty);
        await SubscriptionMetadataFormatter.IsWarning(null, Now).Should().BeFalse();
    }

    [Test]
    public async Task RemainingBytes_ShouldSubtractUploadAndDownload()
    {
        var item = new SubItem { UploadBytes = 2 * GB, DownloadBytes = 10 * GB, TotalBytes = 100 * GB };

        await (SubscriptionMetadataFormatter.GetRemainingBytes(item) == 88 * GB).Should().BeTrue();
        await SubscriptionMetadataFormatter.IsWarning(item, Now).Should().BeFalse();
    }

    [Test]
    public async Task RemainingBytes_ShouldBeNullForUnlimitedAndClampAtZero()
    {
        await (SubscriptionMetadataFormatter.GetRemainingBytes(new SubItem { DownloadBytes = GB, TotalBytes = 0 }) is null).Should().BeTrue();
        await (SubscriptionMetadataFormatter.GetRemainingBytes(new SubItem { DownloadBytes = 5 * GB, TotalBytes = GB }) == 0).Should().BeTrue();
    }

    [Test]
    public async Task IsWarning_ShouldTriggerBelowTenPercentTraffic()
    {
        var item = new SubItem { DownloadBytes = 91 * GB, TotalBytes = 100 * GB, ExpireAt = DaysFromNow(30) };

        await SubscriptionMetadataFormatter.IsWarning(item, Now).Should().BeTrue();
    }

    [Test]
    public async Task IsWarning_ShouldTriggerWithinThreeDaysOfExpiryOrWhenExpired()
    {
        await SubscriptionMetadataFormatter.IsWarning(new SubItem { ExpireAt = DaysFromNow(2.5) }, Now).Should().BeTrue();
        await SubscriptionMetadataFormatter.IsWarning(new SubItem { ExpireAt = DaysFromNow(-1) }, Now).Should().BeTrue();
        await SubscriptionMetadataFormatter.IsWarning(new SubItem { ExpireAt = DaysFromNow(3.5) }, Now).Should().BeFalse();
    }

    [Test]
    public async Task DaysLeft_ShouldRoundPartialDaysUp()
    {
        await (SubscriptionMetadataFormatter.GetDaysLeft(new SubItem { ExpireAt = DaysFromNow(0.2) }, Now) == 1).Should().BeTrue();
        await (SubscriptionMetadataFormatter.GetDaysLeft(new SubItem { ExpireAt = DaysFromNow(19) }, Now) == 19).Should().BeTrue();
        await (SubscriptionMetadataFormatter.GetDaysLeft(new SubItem { ExpireAt = DaysFromNow(-2) }, Now) == 0).Should().BeTrue();
        await SubscriptionMetadataFormatter.IsExpired(new SubItem { ExpireAt = DaysFromNow(-2) }, Now).Should().BeTrue();
    }

    [Test]
    public async Task Texts_ShouldContainTrafficNumbers()
    {
        var item = new SubItem { UploadBytes = 0, DownloadBytes = (long)(12.3 * GB), TotalBytes = 100 * GB, ExpireAt = DaysFromNow(19) };

        var usage = SubscriptionMetadataFormatter.FormatUsage(item, Now);
        await usage.Should().Contain("12.3 / 100 ");
        await usage.Should().Contain(" · ");

        var remaining = SubscriptionMetadataFormatter.FormatRemaining(item, Now);
        await remaining.Should().Contain("87.7 ");
        await remaining.Should().Contain("19");
    }

    [Test]
    public async Task ApplyMetadata_ShouldAdoptIntervalAndTitleOnlyWhenUserHasNotSetThem()
    {
        var metadata = new SubscriptionMetadata
        {
            UploadBytes = 1,
            DownloadBytes = 2,
            TotalBytes = 3,
            ExpireAt = 4,
            ProfileTitle = "Provider",
            UpdateIntervalHours = 12,
            SupportUrl = "https://example.com/help",
        };

        var fresh = new SubItem { Url = "https://example.com/sub", Remarks = "https://example.com/sub", AutoUpdateInterval = 0 };
        SubscriptionHandler.ApplyMetadata(fresh, metadata, 1000);
        await fresh.Remarks.Should().BeEqualTo("Provider");
        await fresh.AutoUpdateInterval.Should().BeEqualTo(12 * 60);
        await (fresh.TotalBytes == 3).Should().BeTrue();
        await (fresh.ExpireAt == 4).Should().BeTrue();
        await (fresh.MetaUpdatedAt == 1000).Should().BeTrue();
        await fresh.SupportUrl.Should().BeEqualTo("https://example.com/help");
        await fresh.HasSupportUrl.Should().BeTrue();

        var configured = new SubItem { Url = "https://example.com/sub", Remarks = "Мой", AutoUpdateInterval = 30 };
        SubscriptionHandler.ApplyMetadata(configured, metadata, 1000);
        await configured.Remarks.Should().BeEqualTo("Мой");
        await configured.AutoUpdateInterval.Should().BeEqualTo(30);
        await configured.ProfileTitle.Should().BeEqualTo("Provider");
    }

    [Test]
    public async Task UserAgentCandidates_ShouldKeepConfiguredFirstWithoutDuplicates()
    {
        var candidates = SubscriptionHandler.GetUserAgentCandidates("clash.meta");

        await candidates[0].Should().BeEqualTo("clash.meta");
        await candidates.Count.Should().BeEqualTo(3);
        await candidates.Should().Contain("v2rayNG/1.9.0");
        await candidates.Should().Contain("sing-box/1.12.0");

        var defaults = SubscriptionHandler.GetUserAgentCandidates(null);
        await defaults.Count.Should().BeEqualTo(4);
        await defaults[0].Should().BeEqualTo(Utils.GetVersion(false));
    }
}
