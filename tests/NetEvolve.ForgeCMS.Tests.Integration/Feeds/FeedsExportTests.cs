namespace NetEvolve.ForgeCMS.Tests.Integration.Feeds;

using NetEvolve.ForgeCMS.Tests.Integration.Export;

public class FeedsExportTests
{
    [Test]
    public async Task Export_WritesTheFeedsAndTheSitemap(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await ExportHost.StartStandardAsync(cancellationToken: ct);

        var result = await host.ExportAsync(cancellationToken: ct);

        _ = await Assert.That(result.Failed).IsEmpty();
        _ = await Assert
            .That(result.Exported)
            .Contains("/feed.xml")
            .And.Contains("/rss.xml")
            .And.Contains("/sitemap.xml");
        var atom = await File.ReadAllTextAsync(Path.Combine(host.Output, "feed.xml"), ct);
        var rss = await File.ReadAllTextAsync(Path.Combine(host.Output, "rss.xml"), ct);
        var map = await File.ReadAllTextAsync(Path.Combine(host.Output, "sitemap.xml"), ct);
        _ = await Assert.That(FeedsHost.ReadFeed(atom).Items.Count()).IsEqualTo(5);
        _ = await Assert.That(FeedsHost.ReadFeed(rss).Items.Count()).IsEqualTo(5);
        _ = await Assert.That(FeedsHost.ValidateSitemap(map)).IsEmpty();
    }
}
