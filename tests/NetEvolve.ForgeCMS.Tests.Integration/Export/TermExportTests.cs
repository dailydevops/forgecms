namespace NetEvolve.ForgeCMS.Tests.Integration.Export;

using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Tests.Integration.Routing;

/// <summary>The export writes the overviews, term pages and following pages the site serves (WP-208).</summary>
public class TermExportTests
{
    private static Dictionary<string, object?> Meta(params (string Key, object? Value)[] values) =>
        StandardSite.Meta(values);

    private static SeedPage Post(int n, params (string Key, object? Value)[] front) =>
        new($"posts/p{n}.md", $"Post {n}", "x", Meta(front), StandardSite.Day.AddDays(n));

    private static List<string> Files(string root) =>
        [
            .. Directory
                .EnumerateFiles(root, "*", SearchOption.AllDirectories)
                .Select(f => Path.GetRelativePath(root, f).Replace('\\', '/'))
                .Where(f =>
                    f.StartsWith("tags/", StringComparison.Ordinal)
                    || f.StartsWith("categories/", StringComparison.Ordinal)
                )
                .Order(StringComparer.Ordinal),
        ];

    [Test]
    public async Task Export_WritesOverviewsTermPagesAndFollowingPages(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var tags = new List<object?> { "dotnet" };
        await using var host = await ExportHost.StartStandardAsync(
            pages:
            [
                Post(1, ("tags", tags), ("categories", "News")),
                Post(2, ("tags", tags)),
                Post(3, ("tags", tags)),
                Post(4, ("tags", new List<object?> { "secret" }), ("draft", true)),
            ],
            configureServices: (s, _) => s.Configure<ForgeCmsOptions>(o => o.TermPageSize = 2),
            cancellationToken: ct
        );

        var result = await host.ExportAsync(cancellationToken: ct);

        _ = await Assert.That(result.Failed).IsEmpty();
        _ = await Assert
            .That(Files(host.Output))
            .IsEquivalentTo([
                "categories/index.html",
                "categories/news/index.html",
                "tags/dotnet/index.html",
                "tags/dotnet/page/2/index.html",
                "tags/index.html",
            ]);
        _ = await Assert.That(result.Exported).Contains("/tags/dotnet/page/2/").And.Contains("/tags/");
        var overview = await File.ReadAllTextAsync(Path.Combine(host.Output, "tags", "index.html"), ct);
        var second = await File.ReadAllTextAsync(
            Path.Combine(host.Output, "tags", "dotnet", "page", "2", "index.html"),
            ct
        );
        _ = await Assert
            .That(overview)
            .Contains("<a href=\"/tags/dotnet/\">dotnet</a> (3)")
            .And.DoesNotContain("secret");
        _ = await Assert.That(second).Contains("Page 2 of 2").And.Contains("rel=\"prev\" href=\"/tags/dotnet/\"");
    }

    [Test]
    public async Task Export_RealContentAtATermAddress_IsNotOverwrittenAndTheTermIsNotWritten(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var pages = new List<SeedPage>
        {
            Post(1, ("tags", new List<object?> { "dotnet", "web" })),
            new("pages/tags/dotnet.md", "Real dotnet", "real"),
        };
        await using var host = await ExportHost.StartStandardAsync(pages: pages, cancellationToken: ct);

        var result = await host.ExportAsync(cancellationToken: ct);

        _ = await Assert.That(result.Failed).IsEmpty();
        var real = await File.ReadAllTextAsync(Path.Combine(host.Output, "tags", "dotnet", "index.html"), ct);
        _ = await Assert.That(real).Contains("Real dotnet");
        _ = await Assert.That(real).DoesNotContain("Post 1");
        _ = await Assert.That(Files(host.Output)).Contains("tags/web/index.html");
    }

    [Test]
    public async Task Export_WithoutTerms_WritesNothingForThem(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await ExportHost.StartStandardAsync(cancellationToken: ct);

        var result = await host.ExportAsync(cancellationToken: ct);

        _ = await Assert.That(result.Failed).IsEmpty();
        _ = await Assert.That(Files(host.Output)).IsEmpty();
    }

    [Test]
    public async Task Export_RealContentAtAFollowingPageAddress_IsSkippedWithAWarning(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var pages = new List<SeedPage>
        {
            Post(1, ("tags", "t")),
            Post(2, ("tags", "t")),
            Post(3, ("tags", "t")),
            new("pages/p.md", "Real page", "x", Meta(("permalink", "/tags/t/page/2"))),
        };
        await using var host = await ExportHost.StartStandardAsync(
            pages: pages,
            configureServices: (s, _) => s.Configure<ForgeCmsOptions>(o => o.TermPageSize = 2),
            cancellationToken: ct
        );

        var result = await host.ExportAsync(cancellationToken: ct);

        _ = await Assert.That(result.Skipped).Contains("/tags/t/page/2/");
        // The file at that address is the real page, not the following page of the term.
        var file = await File.ReadAllTextAsync(Path.Combine(host.Output, "tags", "t", "page", "2", "index.html"), ct);
        _ = await Assert.That(file).Contains("Real page").And.DoesNotContain("Page 2 of");
    }

    [Test]
    public async Task Export_AFailingIndex_ListsTheTermAsFailedAndGoesOn(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await ExportHost.StartStandardAsync(
            pages: [Post(1, ("tags", "t"))],
            configureServices: (s, parts) =>
            {
                var index = new WrappedIndex(parts.Index)
                {
                    OverrideResolve = p => p == "/tags/t/" ? throw new InvalidOperationException("boom") : null,
                };
                _ = s.AddSingleton<NetEvolve.ForgeCMS.Abstractions.Routing.IContentRouteIndex>(index);
            },
            cancellationToken: ct
        );

        var result = await host.ExportAsync(cancellationToken: ct);

        _ = await Assert.That(result.Failed).Contains("/tags/t/");
        _ = await Assert.That(Files(host.Output)).Contains("tags/index.html");
    }
}
