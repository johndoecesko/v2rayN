namespace ServiceLib.Tests.Handler;

public class SubscriptionMetadataParserTests
{
    private static Dictionary<string, string> Headers(params (string Key, string Value)[] items)
    {
        // Deliberately case-sensitive: the parser must not rely on the dictionary comparer.
        var headers = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (key, value) in items)
        {
            headers[key] = value;
        }
        return headers;
    }

    [Test]
    public async Task Parse_ShouldReadStandardUserInfo()
    {
        var metadata = SubscriptionMetadataParser.Parse(Headers(
            ("subscription-userinfo", "upload=1024; download=2048; total=107374182400; expire=1798675200")));

        await (metadata.UploadBytes == 1024).Should().BeTrue();
        await (metadata.DownloadBytes == 2048).Should().BeTrue();
        await (metadata.TotalBytes == 107374182400).Should().BeTrue();
        await (metadata.ExpireAt == 1798675200).Should().BeTrue();
        await metadata.HasUserInfo.Should().BeTrue();
        await metadata.IsEmpty.Should().BeFalse();
    }

    [Test]
    [Arguments("Subscription-Userinfo", "expire=1798675200;total=300;download=200;upload=100")]
    [Arguments("SUBSCRIPTION-USERINFO", "  upload = 100 ;download=200;  total=300 ; expire=1798675200  ")]
    [Arguments("subscription-userinfo", "upload=100, download=200, total=300, expire=1798675200")]
    [Arguments("subscription-userinfo", "UPLOAD=100;Download=200;Total=300;Expire=1798675200;foo=bar;;")]
    public async Task Parse_ShouldAcceptAnyOrderCaseAndSpacing(string name, string value)
    {
        var metadata = SubscriptionMetadataParser.Parse(Headers((name, value)));

        await (metadata.UploadBytes == 100).Should().BeTrue();
        await (metadata.DownloadBytes == 200).Should().BeTrue();
        await (metadata.TotalBytes == 300).Should().BeTrue();
        await (metadata.ExpireAt == 1798675200).Should().BeTrue();
    }

    [Test]
    public async Task Parse_ShouldLeaveMissingFieldsNull()
    {
        var metadata = SubscriptionMetadataParser.Parse(Headers(("subscription-userinfo", "upload=5; download=7")));

        await (metadata.UploadBytes == 5).Should().BeTrue();
        await (metadata.DownloadBytes == 7).Should().BeTrue();
        await (metadata.TotalBytes is null).Should().BeTrue();
        await (metadata.ExpireAt is null).Should().BeTrue();
        await metadata.ProfileTitle.Should().BeNull();
        await (metadata.UpdateIntervalHours is null).Should().BeTrue();
        await metadata.SupportUrl.Should().BeNull();
        await metadata.WebPageUrl.Should().BeNull();
    }

    [Test]
    public async Task Parse_ShouldTreatZeroExpireAsNoExpiryAndKeepZeroTotalAsUnlimited()
    {
        var metadata = SubscriptionMetadataParser.Parse(Headers(("subscription-userinfo", "upload=0; download=0; total=0; expire=0")));

        await (metadata.TotalBytes == 0).Should().BeTrue();
        await (metadata.ExpireAt is null).Should().BeTrue();
        await metadata.HasUserInfo.Should().BeTrue();
    }

    [Test]
    public async Task Parse_ShouldAcceptFloatingPointNumbers()
    {
        var metadata = SubscriptionMetadataParser.Parse(Headers(("subscription-userinfo", "upload=1.5e3; download=10.9; total=2E3")));

        await (metadata.UploadBytes == 1500).Should().BeTrue();
        await (metadata.DownloadBytes == 10).Should().BeTrue();
        await (metadata.TotalBytes == 2000).Should().BeTrue();
    }

    [Test]
    [Arguments("")]
    [Arguments("   ")]
    [Arguments("garbage")]
    [Arguments("upload=abc; download=-5; total=; expire=NaN")]
    [Arguments("=1;==;;;upload")]
    [Arguments("upload=99999999999999999999999999999; total=Infinity")]
    public async Task Parse_ShouldIgnoreGarbageUserInfo(string value)
    {
        var metadata = SubscriptionMetadataParser.Parse(Headers(("subscription-userinfo", value)));

        await metadata.HasUserInfo.Should().BeFalse();
        await metadata.IsEmpty.Should().BeTrue();
    }

    [Test]
    public async Task Parse_ShouldHandleNullAndEmptyHeaders()
    {
        await SubscriptionMetadataParser.Parse(null).IsEmpty.Should().BeTrue();
        await SubscriptionMetadataParser.Parse(new Dictionary<string, string>()).IsEmpty.Should().BeTrue();
        await SubscriptionMetadataParser.Parse(Headers(("content-type", "text/plain"))).IsEmpty.Should().BeTrue();
    }

    [Test]
    public async Task ParseProfileTitle_ShouldReadPlainTitle()
    {
        await SubscriptionMetadataParser.ParseProfileTitle("  My VPN  ").Should().BeEqualTo("My VPN");
    }

    [Test]
    public async Task ParseProfileTitle_ShouldDecodeBase64Title()
    {
        var encoded = Convert.ToBase64String(Encoding.UTF8.GetBytes("Тропа VPN 🚀"));

        await SubscriptionMetadataParser.ParseProfileTitle($"base64:{encoded}").Should().BeEqualTo("Тропа VPN 🚀");
        await SubscriptionMetadataParser.ParseProfileTitle($"BASE64:{encoded.TrimEnd('=')}").Should().BeEqualTo("Тропа VPN 🚀");
    }

    [Test]
    public async Task ParseProfileTitle_ShouldDecodeUrlSafeBase64()
    {
        // "??>" encodes to "Pz8+" (standard) / "Pz8-" (url-safe).
        await SubscriptionMetadataParser.ParseProfileTitle("base64:Pz8-").Should().BeEqualTo("??>");
    }

    [Test]
    [Arguments(null)]
    [Arguments("")]
    [Arguments("   ")]
    [Arguments("base64:")]
    [Arguments("base64:!!!not-base64!!!")]
    [Arguments("base64:/w==")]
    public async Task ParseProfileTitle_ShouldRejectEmptyOrInvalidValues(string? value)
    {
        await SubscriptionMetadataParser.ParseProfileTitle(value).Should().BeNull();
    }

    [Test]
    public async Task ParseProfileTitle_ShouldStripControlCharactersAndLimitLength()
    {
        await SubscriptionMetadataParser.ParseProfileTitle("A\u0001B\tC").Should().BeEqualTo("ABC");
        var title = SubscriptionMetadataParser.ParseProfileTitle(new string('x', 500));
        await (title!.Length <= 128).Should().BeTrue();
    }

    [Test]
    [Arguments("12", 12)]
    [Arguments(" 24 ", 24)]
    [Arguments("1.5", 2)]
    [Arguments("100000", SubscriptionMetadataParser.MaxUpdateIntervalHours)]
    public async Task ParseUpdateIntervalHours_ShouldParseHours(string value, int expected)
    {
        await (SubscriptionMetadataParser.ParseUpdateIntervalHours(value) == expected).Should().BeTrue();
    }

    [Test]
    [Arguments(null)]
    [Arguments("")]
    [Arguments("0")]
    [Arguments("-3")]
    [Arguments("soon")]
    [Arguments("NaN")]
    public async Task ParseUpdateIntervalHours_ShouldRejectInvalidValues(string? value)
    {
        await (SubscriptionMetadataParser.ParseUpdateIntervalHours(value) is null).Should().BeTrue();
    }

    [Test]
    public async Task Parse_ShouldReadUrlsAndRejectUnsafeSchemes()
    {
        var metadata = SubscriptionMetadataParser.Parse(Headers(
            ("Support-Url", "https://t.me/support_bot"),
            ("profile-web-page-url", "https://panel.example.com/sub/abc")));

        await metadata.SupportUrl.Should().BeEqualTo("https://t.me/support_bot");
        await metadata.WebPageUrl.Should().BeEqualTo("https://panel.example.com/sub/abc");

        await (SubscriptionMetadataParser.ParseUrl("tg://resolve?domain=support")?.StartsWith("tg://resolve") == true).Should().BeTrue();
        await SubscriptionMetadataParser.ParseUrl("file:///etc/passwd").Should().BeNull();
        await SubscriptionMetadataParser.ParseUrl("javascript:alert(1)").Should().BeNull();
        await SubscriptionMetadataParser.ParseUrl("/relative/path").Should().BeNull();
        await SubscriptionMetadataParser.ParseUrl("not a url").Should().BeNull();
        await SubscriptionMetadataParser.ParseUrl("").Should().BeNull();
    }

    [Test]
    public async Task Parse_ShouldReadAllHeadersTogether()
    {
        var title = Convert.ToBase64String(Encoding.UTF8.GetBytes("Провайдер"));
        var metadata = SubscriptionMetadataParser.Parse(Headers(
            ("Subscription-Userinfo", "upload=1; download=2; total=3; expire=4"),
            ("Profile-Title", $"base64:{title}"),
            ("Profile-Update-Interval", "6"),
            ("Support-Url", "https://example.com/help")));

        await metadata.ProfileTitle.Should().BeEqualTo("Провайдер");
        await (metadata.UpdateIntervalHours == 6).Should().BeTrue();
        await metadata.SupportUrl.Should().BeEqualTo("https://example.com/help");
        await (metadata.ExpireAt == 4).Should().BeTrue();
    }
}
