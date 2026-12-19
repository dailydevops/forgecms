namespace NetEvolve.ForgeCMS.Tests.Integration.FlatFile.Routing;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Diagnostics;
using NetEvolve.ForgeCMS.FlatFile.Configuration;
using NetEvolve.ForgeCMS.FlatFile.Content;
using NetEvolve.ForgeCMS.FlatFile.Routing;
using NetEvolve.ForgeCMS.Messaging;
using NetEvolve.ForgeCMS.Tests.Integration.FlatFile.Content;

/// <summary>The route index clears the core's entries for failed refreshes after a successful build only.</summary>
public class RouteIndexRefreshEntriesTests
{
    private sealed class Sink : IContentDiagnosticsSink
    {
        public List<(string Owner, int Count)> Replaced { get; } = [];

        public void ReplaceForSource(
            string owner,
            string sourcePath,
            IReadOnlyCollection<ContentDiagnosticEntry> entries
        ) { }

        public void ReplaceAll(
            string owner,
            IReadOnlyCollection<ContentDiagnosticEntry> entries,
            int droppedByReporter = 0
        ) => Replaced.Add((owner, entries.Count));

        public void NotifyIndexRebuilt() { }
    }

    private sealed class SwitchableConfiguration(SiteConfiguration current) : ISiteConfigurationProvider
    {
        public bool Broken { get; set; }

        public SiteConfiguration Current => Broken ? throw new InvalidOperationException("broken") : current;
    }

    [Test]
    public async Task OwnerLiteral_EqualsTheOwnerOfTheCore() =>
        _ = await Assert.That(ContentDiagnosticReporter.RefreshOwner).IsEqualTo(RouteIndexRefresh.DiagnosticOwner);

    [Test]
    public async Task Rebuild_ClearsTheCoreEntries_OnlyWhenItSucceeds()
    {
        using var fixture = new FlatFileFixture();
        var provider = new SwitchableConfiguration(
            fixture.Services.GetRequiredService<ISiteConfigurationProvider>().Current
        );
        var sink = new Sink();
        var index = new FlatFileContentRouteIndex(
            new PathGuard(fixture.Root),
            provider,
            Options.Create(new FlatFileOptions()),
            NullLogger<FlatFileContentRouteIndex>.Instance,
            null,
            sink
        );
        sink.Replaced.Clear();

        provider.Broken = true;
        var failed = index.Rebuild();
        _ = await Assert.That(failed).IsFalse();
        _ = await Assert.That(sink.Replaced.Any(r => r.Owner == RouteIndexRefresh.DiagnosticOwner)).IsFalse();

        provider.Broken = false;
        var applied = index.Rebuild();
        _ = await Assert.That(applied).IsTrue();
        _ = await Assert
            .That(sink.Replaced.Single(r => r.Owner == RouteIndexRefresh.DiagnosticOwner).Count)
            .IsEqualTo(0);
    }
}
