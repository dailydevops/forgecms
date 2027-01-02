namespace NetEvolve.ForgeCMS.Tests.Integration.PostgreSql;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NetEvolve.ForgeCMS;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Diagnostics;
using NetEvolve.ForgeCMS.Abstractions.Routing;
using NetEvolve.ForgeCMS.PostgreSql.Configuration;
using NetEvolve.ForgeCMS.PostgreSql.Content;
using NetEvolve.ForgeCMS.Tests.Integration.Routing;

/// <summary>The PostgreSQL route index reports the front matter values it ignores.</summary>
[ClassDataSource<PostgreSqlFixture>(Shared = SharedType.PerTestSession)]
public sealed class PostgreSqlRouteDiagnosticsTests(PostgreSqlFixture postgres)
{
    [Test]
    [Timeout(120_000)]
    public async Task IgnoredPermalinkAliasAndPublishAt_AreReportedForTheirFile(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var database = await PostgreSqlTestDatabase.CreateAsync(postgres, ct);
        var configuration = new PostgreSqlSiteConfigurationProvider(database.DataSource);
        await configuration.SaveAsync(
            new SiteConfiguration(
                "Diagnostics",
                new Uri("https://example.org"),
                [new CollectionDefinition("docs", "docs", new UrlPattern("/docs/{path}"), null, "PageLayout")],
                null,
                "en",
                [new SiteLanguage("en", "English"), new SiteLanguage("de", "Deutsch")],
                MissingTranslationMode.Fallback
            ),
            ct
        );
        await configuration.LoadAsync(ct);
        var store = new PostgreSqlContentStore(database.DataSource);
        await SaveAsync("docs/link.md", "permalink", "no-leading-slash\u001b");
        await SaveAsync("docs/alias.md", "aliases", new List<object?> { "no-leading-slash" });
        await SaveAsync("de/docs/date.md", "publishAt", "tomorrow");

        using var logs = new LogCapture();
        var services = new ServiceCollection()
            .AddLogging(b => b.AddProvider(logs))
            .AddSingleton(database.DataSource)
            .AddSingleton<ISiteConfigurationProvider>(configuration);
        _ = services.AddForgeCms().AddPostgreSqlContentStore();
        await using var provider = services.BuildServiceProvider();

        await provider.GetRequiredService<IContentRouteIndex>().RefreshAsync(ct);

        var entries = provider
            .GetRequiredService<IContentDiagnostics>()
            .GetEntries()
            .Select(e => $"{e.Code} {e.SourcePath}");
        _ = await Assert
            .That(entries)
            .IsEquivalentTo([
                $"{ContentDiagnosticCodes.InvalidPermalink} docs/link.md",
                $"{ContentDiagnosticCodes.InvalidAlias} docs/alias.md",
                $"{ContentDiagnosticCodes.InvalidPublishAt} de/docs/date.md",
            ]);
        var logged = logs.Entries.Where(e => e.Level == LogLevel.Warning).Select(e => e.Message).ToList();
        _ = await Assert.That(logged.Count(m => m.Contains("docs/link.md", StringComparison.Ordinal))).IsEqualTo(1);
        _ = await Assert.That(logged.Any(m => m.Contains('\u001b', StringComparison.Ordinal))).IsFalse();

        async Task SaveAsync(string path, string key, object value) =>
            _ = await store.SaveAsync(
                new ContentItem
                {
                    Id = ContentId.New(),
                    Collection = "docs",
                    Path = new ContentPath(path),
                    Title = "Page",
                    Metadata = new Dictionary<string, object?> { [key] = value },
                },
                null,
                ct
            );
    }
}
