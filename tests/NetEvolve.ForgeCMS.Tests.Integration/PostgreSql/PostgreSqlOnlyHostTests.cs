namespace NetEvolve.ForgeCMS.Tests.Integration.PostgreSql;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using NetEvolve.ForgeCMS;
using NetEvolve.ForgeCMS.Abstractions.Authorization;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Messaging;
using NetEvolve.ForgeCMS.Abstractions.Routing;
using NetEvolve.ForgeCMS.Abstractions.Search;
using NetEvolve.ForgeCMS.Export;
using NetEvolve.ForgeCMS.PostgreSql.Configuration;
using NetEvolve.ForgeCMS.PostgreSql.Content;
using NetEvolve.ForgeCMS.PostgreSql.Notifications;
using NetEvolve.ForgeCMS.PostgreSql.Schema;
using NetEvolve.ForgeCMS.Routing;
using NetEvolve.ForgeCMS.Tests.Contracts.Authorization;
using NetEvolve.ForgeCMS.Tests.Integration.Audit;
using NetEvolve.ForgeCMS.Tests.Integration.Routing.Theme;
using NetEvolve.ForgeCMS.Theming;
using NetEvolve.Pulse;
using NetEvolve.Pulse.Extensibility;
using Npgsql;

/// <summary>A host with PostgreSQL as its only store serves, saves and searches pages.</summary>
[ClassDataSource<PostgreSqlFixture>(Shared = SharedType.PerTestSession)]
public sealed class PostgreSqlOnlyHostTests(PostgreSqlFixture postgres)
{
    [Test]
    [Timeout(120_000)]
    public async Task SavedPagesAreServedAndFound_AlsoAfterARestart(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var database = await PostgreSqlTestDatabase.CreateAsync(postgres, ct);
        await SaveConfigurationAsync(database.DataSource, ct);

        await using (var app = await StartAsync(database.DataSource, ct))
        {
            var (beforeStatus, _) = await GetAsync(app, "/docs/hello", ct);
            var saved = await SaveAsync(app, Page("docs/hello.md", "Hello PostgreSQL", "a needle in the body"), ct);
            _ = await SaveAsync(app, Page("docs/secret.md", "Secret", "a needle too") with { Draft = true }, ct);

            var (servedStatus, servedBody) = await GetAsync(app, "/docs/hello", ct);
            var (draftStatus, _) = await GetAsync(app, "/docs/secret", ct);

            _ = await Assert.That(beforeStatus).IsEqualTo(404);
            _ = await Assert.That(servedStatus).IsEqualTo(200);
            _ = await Assert.That(servedBody).Contains("Hello PostgreSQL");
            _ = await Assert.That(draftStatus).IsEqualTo(404);
            await WaitForHitAsync(app.Services.GetRequiredService<ISearchIndex>(), "needle", ct);

            _ = await SaveAsync(app, saved with { Title = "Changed title" }, ct);
            _ = await Assert.That((await GetAsync(app, "/docs/hello", ct)).Body).Contains("Changed title");
            var history = await app
                .Services.GetRequiredService<IContentRevisionStore>()
                .ListAsync(saved.Path, 1, 10, ct);
            _ = await Assert.That(history.TotalCount).IsEqualTo(2);
            await app.StopAsync(ct);
        }

        await using var restarted = await StartAsync(database.DataSource, ct);
        var (againStatus, againBody) = await GetAsync(restarted, "/docs/hello", ct);
        _ = await Assert.That(againStatus).IsEqualTo(200);
        _ = await Assert.That(againBody).Contains("Changed title");
        await restarted.StopAsync(ct);
    }

    [Test]
    [Timeout(120_000)]
    public async Task MetadataCannotPublishBelowACascadedDraft(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var database = await PostgreSqlTestDatabase.CreateAsync(postgres, ct);
        await SaveConfigurationAsync(database.DataSource, ct);
        await using var app = await StartAsync(database.DataSource, ct);
        var section = Page("docs/wip/_index.md", "Work in progress", string.Empty) with
        {
            Metadata = new Dictionary<string, object?>
            {
                ["cascade"] = new Dictionary<string, object?> { ["draft"] = true },
            },
        };
        _ = await SaveAsync(app, section, ct);

        var saved = await SaveAsync(
            app,
            Page("docs/wip/a.md", "Hidden", "body") with
            {
                Metadata = new Dictionary<string, object?> { ["draft"] = false },
            },
            ct
        );
        var (status, _) = await GetAsync(app, "/docs/wip/a", ct);

        _ = await Assert.That(status).IsEqualTo(404);
        _ = await Assert.That(saved.Metadata.ContainsKey("draft")).IsFalse();
        await app.StopAsync(ct);
    }

    [Test]
    [Timeout(120_000)]
    public async Task ASaveOnOneInstance_IsServedByTheOther(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var database = await PostgreSqlTestDatabase.CreateAsync(postgres, ct);
        await SaveConfigurationAsync(database.DataSource, ct);
        await using var writer = await StartAsync(database.DataSource, ct, shared: true);
        var seen = new TaskCompletionSource<RouteResolution>(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var reader = await StartAsync(database.DataSource, ct, shared: true, seen);
        var (before, _) = await GetAsync(reader, "/docs/shared", ct);

        _ = await SaveAsync(writer, Page("docs/shared.md", "From the other instance", "body"), ct);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));
        var (status, body) = await GetAsync(reader, "/docs/shared", timeout.Token);
        while (status != 200)
        {
            await Task.Delay(50, timeout.Token);
            (status, body) = await GetAsync(reader, "/docs/shared", timeout.Token);
        }

        _ = await Assert.That(await seen.Task.WaitAsync(timeout.Token)).IsTypeOf<PageRoute>();
        _ = await Assert.That(before).IsEqualTo(404);
        _ = await Assert.That(body).Contains("From the other instance");
        await writer.StopAsync(ct);
        await reader.StopAsync(ct);
    }

    [Test]
    [Timeout(120_000)]
    public async Task AHostThatNeverStarted_ExportsThePublishedPagesOnly(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var database = await PostgreSqlTestDatabase.CreateAsync(postgres, ct);
        await SaveConfigurationAsync(database.DataSource, ct);
        await using (var app = await StartAsync(database.DataSource, ct))
        {
            _ = await SaveAsync(app, Page("docs/hello.md", "Hello export", "public body"), ct);
            _ = await SaveAsync(app, Page("docs/secret.md", "Draft page", "draft body") with { Draft = true }, ct);
            var section = Page("docs/wip/_index.md", "Work in progress", string.Empty) with
            {
                Metadata = new Dictionary<string, object?>
                {
                    ["cascade"] = new Dictionary<string, object?> { ["draft"] = true },
                },
            };
            _ = await SaveAsync(app, section, ct);
            _ = await SaveAsync(app, Page("docs/wip/a.md", "Below a draft", "cascaded body"), ct);
            var later = Page("docs/later.md", "Scheduled page", "scheduled body") with
            {
                Metadata = new Dictionary<string, object?> { ["publishAt"] = "2099-01-01T00:00:00Z" },
            };
            _ = await SaveAsync(app, later, ct);
            await app.StopAsync(ct);
        }

        var directory = Directory.CreateTempSubdirectory("forgecms-export").FullName;
        try
        {
            var probe = new StartProbe();
            await using var export = Build(database.DataSource, probe: probe);

            var result = await export.ExportForgeCmsAsync(directory, cancellationToken: ct);

            _ = await Assert.That(result.Failed).IsEmpty();
            _ = await Assert
                .That(await File.ReadAllTextAsync(Path.Combine(directory, "docs", "hello", "index.html"), ct))
                .Contains("Hello export");
            _ = await Assert
                .That(await File.ReadAllTextAsync(Path.Combine(directory, "docs", "hello", "index.html"), ct))
                .Contains("public body");
            _ = await Assert.That(File.Exists(Path.Combine(directory, "docs", "later", "index.html"))).IsFalse();
            _ = await Assert.That(File.Exists(Path.Combine(directory, "docs", "secret", "index.html"))).IsFalse();
            _ = await Assert.That(File.Exists(Path.Combine(directory, "docs", "wip", "a", "index.html"))).IsFalse();
            foreach (var file in Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories))
            {
                var text = await File.ReadAllTextAsync(file, ct);
                _ = await Assert.That(text).DoesNotContain("Draft page");
                _ = await Assert.That(text).DoesNotContain("Below a draft");
                _ = await Assert.That(text).DoesNotContain("draft body");
                _ = await Assert.That(text).DoesNotContain("cascaded body");
                _ = await Assert.That(text).DoesNotContain("scheduled body");
            }

            _ = await Assert.That(probe.Started).IsFalse();
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    [Test]
    public async Task TheRouteIndexOfAHostThatNeverStarted_Throws(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton(postgres.Content)
            .AddSingleton<ISiteConfigurationProvider>(new PostgreSqlSiteConfigurationProvider(postgres.Content));
        _ = services.AddForgeCms().AddPostgreSqlContentStore();
        await using var provider = services.BuildServiceProvider();
        var index = provider.GetRequiredService<IContentRouteIndex>();

        _ = await Assert
            .That(async () => await index.ResolveAsync("/docs/hello", ct))
            .Throws<InvalidOperationException>()
            .WithMessageContaining("not been built", StringComparison.Ordinal);
    }

    // Records whether the export ran any part of a hosted service.
    private sealed class StartProbe : IHostedLifecycleService
    {
        public bool Started { get; private set; }

        public Task StartingAsync(CancellationToken cancellationToken) => Record();

        public Task StartAsync(CancellationToken cancellationToken) => Record();

        public Task StartedAsync(CancellationToken cancellationToken) => Record();

        public Task StoppingAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public Task StoppedAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        private Task Record()
        {
            Started = true;
            return Task.CompletedTask;
        }
    }

    // What the index answers while the event of the other instance is handled.
    private sealed class RouteAtEventTime(IContentRouteIndex index, TaskCompletionSource<RouteResolution> seen)
        : IEventHandler<ContentChanged>
    {
        public async Task HandleAsync(ContentChanged message, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            _ = seen.TrySetResult(await index.ResolveAsync("/docs/shared", cancellationToken));
        }
    }

    private static Task SaveConfigurationAsync(NpgsqlDataSource dataSource, CancellationToken ct) =>
        new PostgreSqlSiteConfigurationProvider(dataSource).SaveAsync(
            new SiteConfiguration(
                "PostgreSQL only",
                new Uri("https://example.org"),
                [new CollectionDefinition("docs", "docs", new UrlPattern("/docs/{path}"), null, "PageLayout")]
            ),
            ct
        );

    private static ContentItem Page(string path, string title, string body) =>
        new()
        {
            Id = ContentId.New(),
            Collection = "docs",
            Path = new ContentPath(path),
            Title = title,
            Body = body,
        };

    private static async Task<WebApplication> StartAsync(
        NpgsqlDataSource dataSource,
        CancellationToken ct,
        bool shared = false,
        TaskCompletionSource<RouteResolution>? seen = null
    )
    {
        ct.ThrowIfCancellationRequested();
        var app = Build(dataSource, shared, seen);
        await app.StartAsync(ct);
        return app;
    }

    private static WebApplication Build(
        NpgsqlDataSource dataSource,
        bool shared = false,
        TaskCompletionSource<RouteResolution>? seen = null,
        IHostedLifecycleService? probe = null
    )
    {
        var builder = WebApplication.CreateBuilder();
        _ = builder.WebHost.UseTestServer();
        _ = builder.Logging.ClearProviders();
        _ = builder
            .Services.AddSingleton(dataSource)
            .AddSingleton<ICmsAuthorizer>(FixedRightsAuthorizer.AllowAll)
            .AddSingleton<ICurrentActorService>(new FixedActorService())
            .AddSingleton<RenderCounter>();
        _ = builder
            .Services.AddForgeCms()
            .UseTempAuditDirectory()
            .AddForgeCmsTheme<TestTheme>()
            .AddPostgreSqlContentStore()
            .AddPostgreSqlSiteConfiguration()
            .AddPostgreSqlSearchIndex();
        if (shared)
        {
            _ = builder.Services.AddForgePostgreSqlCacheInvalidation();
        }

        if (seen is not null)
        {
            _ = builder.Services.AddSingleton<IEventHandler<ContentChanged>>(sp => new RouteAtEventTime(
                sp.GetRequiredService<IContentRouteIndex>(),
                seen
            ));
        }

        if (probe is not null)
        {
            _ = builder.Services.AddSingleton<IHostedService>(probe);
        }

        var app = builder.Build();
        _ = app.MapForgeCms();
        return app;
    }

    private static async Task<(int Status, string Body)> GetAsync(WebApplication app, string path, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var context = await app.GetTestServer().SendAsync(c => c.Request.Path = path, ct);
        using var reader = new StreamReader(context.Response.Body);
        return (context.Response.StatusCode, await reader.ReadToEndAsync(ct));
    }

    private static async Task<ContentItem> SaveAsync(WebApplication app, ContentItem item, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var scope = app.Services.CreateAsyncScope();
        return await scope
            .ServiceProvider.GetRequiredService<IMediator>()
            .SendAsync<SaveContent, ContentItem>(new(item, item.Version), ct);
    }

    private static async Task WaitForHitAsync(ISearchIndex index, string term, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        _ = SearchQuery.TryCreate(term, 1, 10, out var query, out _);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));
        while ((await index.SearchAsync(query!, timeout.Token)).TotalCount != 1)
        {
            await Task.Delay(50, timeout.Token);
        }
    }
}
