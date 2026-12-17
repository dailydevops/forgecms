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
    public async Task Title_IsThePlainPageTitle(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        _ = await Assert.That(PageTitles.Plain(" About ", false)).IsEqualTo("About");
        _ = await Assert.That(PageTitles.Plain("About", true)).IsEmpty();
    }

    [Test]
    [Arguments(null)]
    [Arguments("")]
    [Arguments("   ")]
    public async Task Title_WithoutPageTitle_IsEmpty(string? page, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        _ = await Assert.That(PageTitles.Plain(page, false)).IsEmpty();
    }
}
