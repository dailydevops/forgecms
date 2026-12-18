namespace NetEvolve.ForgeCMS.Tests.Integration.Export;

using NetEvolve.ForgeCMS.Tests.Integration.Routing;

/// <summary>The static export is a snapshot: it contains only what is due at export time (WP-206).</summary>
public class ScheduledExportTests
{
    private static readonly DateTimeOffset Due = new(2099, 3, 1, 9, 0, 0, TimeSpan.Zero);

    [Test]
    public async Task Export_ContainsAScheduledPageOnlyOnceItIsDue(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var pages = new List<SeedPage>(StandardSite.Pages())
        {
            new(
                "posts/soon.md",
                "Soon",
                "x",
                StandardSite.Meta(("publishAt", "2099-03-01T09:00:00Z")),
                StandardSite.Day
            ),
        };
        await using var host = await ExportHost.StartStandardAsync(pages: pages, serve: true, cancellationToken: ct);

        var before = await host.ExportAsync(directory: Path.Combine(host.Work, "before"), cancellationToken: ct);
        _ = await host.Parts.Index.ReEvaluateAsync(Due, ct);
        var after = await host.ExportAsync(directory: Path.Combine(host.Work, "after"), cancellationToken: ct);

        _ = await Assert.That(before.Failed).IsEmpty();
        _ = await Assert.That(before.Exported).DoesNotContain("/posts/soon");
        _ = await Assert.That(after.Exported).Contains("/posts/soon");
    }
}
