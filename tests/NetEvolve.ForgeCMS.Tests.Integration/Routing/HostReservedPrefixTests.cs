namespace NetEvolve.ForgeCMS.Tests.Integration.Routing;

using NetEvolve.ForgeCMS.Tests.Integration.Audit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Routing;
using NetEvolve.ForgeCMS.FlatFile.Content;
using NetEvolve.ForgeCMS.FlatFile.Routing;

/// <summary>
/// A permalink below a prefix of <c>ForgeCmsOptions.ReservedPrefixes</c> through the real routing with the flat-file
/// route index: it is ignored like any invalid permalink, the page stays at its derived address.
/// </summary>
public sealed class HostReservedPrefixTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("forgecms-it-").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private async Task<RoutingHost> StartAsync(string permalink, Action<ForgeCmsOptions>? options, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var pages = new List<SeedPage>
        {
            new("pages/about.md", "About", "text", StandardSite.Meta(("permalink", permalink))),
        };
        await File.WriteAllTextAsync(
            Path.Combine(_root, "forgecms.yaml"),
            "site:\n  title: Test\n  baseUrl: https://example.org\ncollections:\n  - name: pages\n    folder: pages\n    urlPattern: \"/{path}\"\n    defaultSlot: PageLayout\n",
            ct
        );
        var folder = Path.Combine(_root, "pages");
        _ = Directory.CreateDirectory(folder);
        await File.WriteAllTextAsync(
            Path.Combine(folder, "about.md"),
            $"---\ntitle: About\npermalink: \"{permalink}\"\n---\ntext",
            ct
        );
        return await RoutingHost.StartAsync(
            StandardSite.Collections(),
            pages,
            options,
            services =>
            {
                _ = services.AddForgeCms().UseTempAuditDirectory().AddFlatFileStore(o => o.ContentRoot = _root);
                _ = services.AddSingleton<IContentRouteIndex>(sp => sp.GetRequiredService<FlatFileContentRouteIndex>());
            },
            cancellationToken: ct
        );
    }

    [Test]
    [Arguments("/api/landing")]
    [Arguments("/API")]
    public async Task Permalink_BelowAHostReservedPrefix_IsIgnoredAndThePageStaysAtItsDerivedAddress(
        string permalink,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(permalink, o => o.ReservedPrefixes.Add("/api"), ct);

        var derived = await host.GetAsync("/about", cancellationToken: ct);
        var atPermalink = await host.GetAsync(permalink, cancellationToken: ct);

        _ = await Assert
            .That(host.Services.GetRequiredService<IContentRouteIndex>())
            .IsTypeOf<FlatFileContentRouteIndex>();
        _ = await Assert.That(derived.Status).IsEqualTo(200);
        _ = await Assert.That(derived.Body).Contains("<h1>About</h1>");
        _ = await Assert.That(atPermalink.Status).IsEqualTo(404);
        _ = await Assert
            .That(
                host.Parts.Logs.Entries.Count(e =>
                    e.Level == LogLevel.Warning
                    && e.Message.Contains("not a valid site address", StringComparison.Ordinal)
                )
            )
            .IsEqualTo(0);
    }

    [Test]
    public async Task Permalink_SimilarToAHostReservedPrefix_IsServed(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync("/apix", o => o.ReservedPrefixes.Add("/api"), ct);

        var moved = await host.GetAsync("/about", cancellationToken: ct);
        var served = await host.GetAsync("/apix", cancellationToken: ct);

        _ = await Assert.That(moved.Status).IsEqualTo(301);
        _ = await Assert.That(served.Status).IsEqualTo(200);
    }

    [Test]
    public async Task Permalink_WithoutTheHostPrefix_IsServedAtThePermalink(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync("/api/landing", null, ct);

        var served = await host.GetAsync("/api/landing", cancellationToken: ct);

        _ = await Assert.That(served.Status).IsEqualTo(200);
    }

    [Test]
    public async Task ReservedPrefixSet_IsRegisteredByTheCoreWithTheValidatedHostPrefixes(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(
            "/x",
            o =>
            {
                o.ReservedPrefixes.Add("/api");
                o.ReservedPrefixes.Add("api");
                o.ReservedPrefixes.Add("/a//b");
                o.ReservedPrefixes.Add("/q?x");
                o.ReservedPrefixes.Add("/f#x");
                o.ReservedPrefixes.Add("/t/");
            },
            ct
        );

        var set = host.Services.GetRequiredService<ReservedPrefixSet>();

        _ = await Assert.That(set.IsReserved("/api/x")).IsTrue();
        _ = await Assert.That(set.IsReserved("/apix")).IsFalse();
        _ = await Assert.That(set.IsReserved("/_forgecms/x")).IsTrue();
        _ = await Assert.That(set.IsReserved("/a//b")).IsFalse();
        _ = await Assert.That(set.IsReserved("/q")).IsFalse();
        _ = await Assert.That(set.IsReserved("/f")).IsFalse();
        _ = await Assert.That(set.IsReserved("/t")).IsFalse();
        _ = await Assert
            .That(
                host.Parts.Logs.Entries.Count(e => e.Message.Contains("is ignored: it must", StringComparison.Ordinal))
            )
            .IsEqualTo(5);
    }

    [Test]
    public async Task ReservedPrefixSet_AcceptsAtMostTheBoundNumberOfHostPrefixes(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(
            "/x",
            o =>
            {
                for (var i = 0; i < 70; i++)
                {
                    o.ReservedPrefixes.Add("/p" + i);
                }
            },
            ct
        );

        var set = host.Services.GetRequiredService<ReservedPrefixSet>();

        _ = await Assert.That(set.IsReserved("/p63")).IsTrue();
        _ = await Assert.That(set.IsReserved("/p64")).IsFalse();
    }
}
