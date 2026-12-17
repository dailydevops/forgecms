namespace NetEvolve.ForgeCMS.Tests.Unit.Routing;

using NetEvolve.ForgeCMS.Rendering;

public class ForgeCmsOptionsDefaultsTests
{
    [Test]
    public async Task Options_HaveTheDecidedDefaults(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var options = new ForgeCmsOptions();

        _ = await Assert.That(options.PageCacheDuration).IsNull();
        _ = await Assert.That(options.ClientCacheMaxAge).IsEqualTo(TimeSpan.Zero);
        _ = await Assert.That(options.ReservedPrefixes).IsEmpty();
    }

    [Test]
    public async Task Title_Format_IsPageTitleEnDashSiteTitle(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        _ = await Assert.That(PageTitles.Compose(" About ", "Site", false)).IsEqualTo("About \u2013 Site");
        _ = await Assert.That(PageTitles.Compose("About", "Site", true)).IsEqualTo("Site");
    }

    [Test]
    [Arguments(null)]
    [Arguments("")]
    [Arguments("   ")]
    public async Task Title_WithoutPageTitle_IsTheSiteTitle(string? page, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        _ = await Assert.That(PageTitles.Compose(page, "Site", false)).IsEqualTo("Site");
    }
}
