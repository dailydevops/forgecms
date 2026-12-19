namespace NetEvolve.ForgeCMS.Tests.Integration.Search;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using NetEvolve.ForgeCMS.Abstractions.Diagnostics;
using NetEvolve.ForgeCMS.Search;
using NetEvolve.ForgeCMS.Tests.Integration.Routing;

public class SearchAddressTests
{
    [Test]
    public async Task ConfiguredAddress_IsServed_AndTheDefaultAddressIsUnknown(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await SearchHost.StartAsync(ct, o => o.Search.Address = "/find/it");

        var found = await host.GetAsync("/find/it", "q=needle", cancellationToken: ct);
        var old = await host.GetAsync("/search", "q=needle", cancellationToken: ct);
        var page = await host.GetAsync("/about", cancellationToken: ct);

        _ = await Assert.That(found.Status).IsEqualTo(200);
        _ = await Assert.That(found.Body).Contains("data-error=\"none\"");
        _ = await Assert.That(old.Status).IsEqualTo(404);
        _ = await Assert.That(page.Body).Contains("action=\"/find/it\"");
    }

    [Test]
    [Arguments("/Search")]
    [Arguments("/SEARCH")]
    [Arguments("/search/")]
    [Arguments("/search/x")]
    [Arguments("//search")]
    public async Task OnlyTheExactAddress_IsTheSearchPage(string path, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await SearchHost.StartAsync(ct);

        var response = await host.GetAsync(path, "q=needle", cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(404);
        _ = await Assert.That(response.Body).DoesNotContain("data-error");
    }

    [Test]
    public async Task DisabledSearch_AnswersExactlyLikeAnUnknownAddress(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await SearchHost.StartAsync(ct, o => o.Search.Enabled = false);

        var search = await host.GetAsync("/search", "q=needle", cancellationToken: ct);
        var unknown = await host.GetAsync("/unknown", "q=needle", cancellationToken: ct);

        _ = await Assert.That(search.Status).IsEqualTo(404);
        _ = await Assert.That(search.Status).IsEqualTo(unknown.Status);
        _ = await Assert.That(search.Header("Cache-Control")).IsEqualTo(unknown.Header("Cache-Control"));
        _ = await Assert.That(search.Header("X-Robots-Tag")).IsEqualTo(unknown.Header("X-Robots-Tag"));
        _ = await Assert
            .That(search.Body.Replace("/search", "/unknown", StringComparison.Ordinal))
            .IsEqualTo(unknown.Body);
    }

    [Test]
    [Arguments("search")]
    [Arguments("")]
    [Arguments("/")]
    [Arguments("/search/")]
    [Arguments("/media/search")]
    [Arguments("/_framework/search")]
    [Arguments("/Search")]
    [Arguments("/sea rch")]
    [Arguments("/a//b")]
    [Arguments("/.hidden")]
    [Arguments("/search?x=1")]
    public async Task InvalidAddress_StopsTheStart(string address, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        _ = await Assert
            .That(async () => await SearchHost.StartAsync(ct, o => o.Search.Address = address))
            .Throws<OptionsValidationException>();
    }

    [Test]
    public async Task InvalidAddress_StopsTheStart_EvenWhenTheSearchIsOff(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        _ = await Assert
            .That(async () => await SearchHost.StartAsync(ct, o =>
                {
                    o.Search.Enabled = false;
                    o.Search.Address = "nope";
                }))
            .Throws<OptionsValidationException>();
    }

    [Test]
    public async Task ContentAtTheAddress_Wins_TheFormIsGone_AndTheDiagnosticNamesAddressAndFile(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var pages = StandardSite
            .Pages()
            .Append(new SeedPage("pages/find.md", "Real content", "real", StandardSite.Meta(("permalink", "/search"))))
            .ToList();
        await using var host = await SearchHost.StartAsync(ct, pages: pages);

        var served = await host.GetAsync("/search", "q=needle", cancellationToken: ct);
        var other = await host.GetAsync("/about", cancellationToken: ct);
        var entries = await ShadowsAsync(host, ct);

        _ = await Assert.That(served.Status).IsEqualTo(200);
        _ = await Assert.That(served.Body).Contains("Real content");
        _ = await Assert.That(served.Body).DoesNotContain("data-error");
        _ = await Assert.That(other.Body).DoesNotContain("search-form");
        var entry = entries.Single();
        _ = await Assert.That(entry.Severity).IsEqualTo(ContentDiagnosticSeverity.Warning);
        _ = await Assert.That(entry.SourcePath).IsEqualTo("pages/find.md");
        _ = await Assert
            .That(entry.Arguments)
            .IsEqualTo(ContentDiagnosticArguments.Of(("address", "/search"), ("file", "pages/find.md")));
        _ = await Assert
            .That(
                host.Parts.Logs.Entries.Count(e =>
                    e.Message.Contains("hides the search page", StringComparison.Ordinal)
                )
            )
            .IsEqualTo(1);
    }

    [Test]
    public async Task NoShadow_NoEntry_AndAnOldEntryDisappears(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await SearchHost.StartAsync(ct);

        _ = await Assert.That(await ShadowsAsync(host, ct)).IsEmpty();
    }

    [Test]
    public async Task ADraftAtTheAddress_DoesNotHideTheSearch(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var pages = StandardSite
            .Pages()
            .Append(
                new SeedPage("pages/d.md", "Draft", "x", StandardSite.Meta(("permalink", "/search"), ("draft", true)))
            )
            .ToList();
        await using var host = await SearchHost.StartAsync(ct, pages: pages);

        var response = await host.GetAsync("/search", "q=needle", cancellationToken: ct);

        _ = await Assert.That(response.Body).Contains("data-error=\"none\"");
        _ = await Assert.That(await ShadowsAsync(host, ct)).IsEmpty();
    }

    [Test]
    public async Task TheBackgroundBuild_ReportsTheShadow(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var pages = StandardSite
            .Pages()
            .Append(new SeedPage("pages/find.md", "Real content", "real", StandardSite.Meta(("permalink", "/search"))))
            .ToList();
        var built = new BuildSignal();
        await using var host = await SearchHost.StartAsync(ct, pages: pages, fill: false, build: true, services: s =>
            s.AddSingleton<ISearchIndexObserver>(built)
        );

        await built.Finished.Task.WaitAsync(TimeSpan.FromSeconds(30), ct);
        var entries = host
            .Services.GetRequiredService<IContentDiagnostics>()
            .GetEntries()
            .Where(e => e.Code == ContentDiagnosticCodes.SearchShadowed)
            .ToList();

        _ = await Assert.That(entries.Count).IsEqualTo(1);
    }

    private static async Task<IReadOnlyList<ContentDiagnosticEntry>> ShadowsAsync(
        RoutingHost host,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        using var scope = host.Services.CreateScope();
        var sink = host.Services.GetRequiredService<IContentDiagnosticsSink>();
        await SearchShadows.ReportAsync(
            scope.ServiceProvider.GetRequiredService<SearchSettings>(),
            scope.ServiceProvider.GetService<NetEvolve.ForgeCMS.Documents.DocumentRegistry>(),
            host.Parts.Index,
            sink,
            ct
        );
        return
        [
            .. host
                .Services.GetRequiredService<IContentDiagnostics>()
                .GetEntries()
                .Where(e => e.Code == ContentDiagnosticCodes.SearchShadowed),
        ];
    }

    private sealed class BuildSignal : ISearchIndexObserver
    {
        internal TaskCompletionSource Finished { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public void BuildFinished(int documents, TimeSpan duration, bool succeeded) => Finished.TrySetResult();

        public void ItemsApplied(int count) { }
    }
}
