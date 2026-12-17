namespace NetEvolve.ForgeCMS.Tests.Integration.Export;

using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Routing;
using NetEvolve.ForgeCMS.Tests.Integration.Routing;

/// <summary>The export follows the running site for items hidden by a draft cascade or a duplicate address (WP-120g).</summary>
public class HiddenItemExportTests
{
    private static readonly string[] Folders = ["a", "b"];

    private static SeedPage Visible(int n) =>
        new($"posts/v{n}.md", $"Visible {n}", "x", null, StandardSite.Day.AddDays(n));

    private static IEnumerable<SeedPage> Cascaded(int count) =>
        Enumerable
            .Range(1, count)
            .Select(n => new SeedPage(
                $"posts/wip/h{n}.md",
                $"Hidden {n}",
                "x",
                null,
                StandardSite.Day.AddDays(100 + n)
            ))
            .Append(
                new SeedPage(
                    "posts/wip/_index.md",
                    "WIP",
                    "x",
                    StandardSite.Meta(("cascade", new Dictionary<string, object?> { ["draft"] = true }))
                )
            );

    private static IEnumerable<SeedPage> Duplicates(int count) =>
        Enumerable
            .Range(1, count)
            .SelectMany(n =>
                Folders.Select(f => new SeedPage(
                    $"posts/{f}/d{n}.md",
                    $"Duplicate {n}{f}",
                    "x",
                    null,
                    StandardSite.Day.AddDays(100 + n)
                ))
            );

    private static string Page(ExportHost host, string number) =>
        Path.Combine(host.Output, "posts", "page", number, "index.html");

    [Test]
    public async Task Export_HiddenByCascade_WritesOnlyTheListedOverviewPages(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await ExportHost.StartStandardAsync(
            pages: [Visible(1), Visible(2), Visible(3), .. Cascaded(4)],
            serve: true,
            cancellationToken: ct
        );
        using var client = host.App.GetTestServer().CreateClient();

        var result = await host.ExportAsync(cancellationToken: ct);

        _ = await Assert.That(result.Failed).IsEmpty();
        _ = await Assert.That(result.Exported).Contains("/posts/").And.Contains("/posts/page/2");
        _ = await Assert.That(result.Exported).DoesNotContain("/posts/page/3");
        _ = await Assert.That(File.Exists(Page(host, "2"))).IsTrue();
        _ = await Assert.That(File.Exists(Page(host, "3"))).IsFalse();
        var beyond = await client.GetAsync(new Uri("/posts/page/3", UriKind.Relative), ct);
        _ = await Assert.That((int)beyond.StatusCode).IsEqualTo(404);
    }

    [Test]
    public async Task Export_HiddenByDuplicateAddress_WritesOnlyTheListedOverviewPages(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await ExportHost.StartStandardAsync(
            pages: [Visible(1), Visible(2), Visible(3), .. Duplicates(2)],
            cancellationToken: ct
        );

        var result = await host.ExportAsync(cancellationToken: ct);

        _ = await Assert.That(result.Failed).IsEmpty();
        _ = await Assert.That(result.Exported).Contains("/posts/page/2").And.DoesNotContain("/posts/page/3");
        _ = await Assert.That(File.Exists(Page(host, "3"))).IsFalse();
    }

    [Test]
    public async Task Export_HiddenItems_GetNoFileAndNoFailure_LikeTheRunningSite(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await ExportHost.StartStandardAsync(
            pages: [Visible(1), .. Cascaded(2), .. Duplicates(1)],
            serve: true,
            cancellationToken: ct
        );
        using var client = host.App.GetTestServer().CreateClient();

        var result = await host.ExportAsync(cancellationToken: ct);

        _ = await Assert.That(result.Failed).IsEmpty();
        foreach (var address in new[] { "/posts/h1", "/posts/h2", "/posts/d1" })
        {
            var served = await client.GetAsync(new Uri(address, UriKind.Relative), ct);
            _ = await Assert.That((int)served.StatusCode).IsEqualTo(404);
            _ = await Assert.That(result.Exported).DoesNotContain(address);
            _ = await Assert.That(Directory.Exists(Path.Combine(host.Output, "posts", address[7..]))).IsFalse();
        }
    }

    [Test]
    public async Task Export_OverviewWithNoListedItems_WritesPageOneOnly(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await ExportHost.StartStandardAsync(
            pages: [Visible(1), Visible(2), Visible(3)],
            configureServices: (s, p) =>
            {
                p.CountingIndex.ChangeListed = _ => new ListedItems([], 0);
                _ = s.AddSingleton<IContentRouteIndex>(p.CountingIndex);
            },
            cancellationToken: ct
        );

        var result = await host.ExportAsync(cancellationToken: ct);

        _ = await Assert.That(result.Failed).IsEmpty();
        _ = await Assert.That(result.Exported).Contains("/posts/").And.DoesNotContain("/posts/page/2");
        _ = await Assert.That(File.Exists(Page(host, "2"))).IsFalse();
    }

    [Test]
    public async Task Export_QueryPagingWithHiddenItemsOnly_DoesNotWarnWhenOnePageIsListed(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await ExportHost.StartStandardAsync(
            PagingStyle.Query,
            [Visible(1), Visible(2), .. Cascaded(4)],
            cancellationToken: ct
        );

        var result = await host.ExportAsync(cancellationToken: ct);

        _ = await Assert.That(result.Failed).IsEmpty();
        _ = await Assert.That(result.Skipped).DoesNotContain("posts");
    }

    [Test]
    public async Task Export_QueryPagingWithMoreListedPages_StillWarnsAndSkips(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await ExportHost.StartStandardAsync(
            PagingStyle.Query,
            [Visible(1), Visible(2), Visible(3), .. Cascaded(4)],
            cancellationToken: ct
        );

        var result = await host.ExportAsync(cancellationToken: ct);

        _ = await Assert.That(result.Exported).Contains("/posts/");
        _ = await Assert.That(result.Skipped).Contains("posts");
    }
}
