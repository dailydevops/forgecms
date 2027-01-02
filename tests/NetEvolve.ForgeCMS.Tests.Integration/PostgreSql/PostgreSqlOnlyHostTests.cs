namespace NetEvolve.ForgeCMS.Tests.Integration.PostgreSql;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NetEvolve.ForgeCMS;
using NetEvolve.ForgeCMS.Abstractions.Authorization;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Messaging;
using NetEvolve.ForgeCMS.Abstractions.Search;
using NetEvolve.ForgeCMS.PostgreSql.Configuration;
using NetEvolve.ForgeCMS.PostgreSql.Content;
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
        await new PostgreSqlSiteConfigurationProvider(database.DataSource).SaveAsync(
            new SiteConfiguration(
                "PostgreSQL only",
                new Uri("https://example.org"),
                [new CollectionDefinition("docs", "docs", new UrlPattern("/docs/{path}"), null, "PageLayout")]
            ),
            ct
        );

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

    private static ContentItem Page(string path, string title, string body) =>
        new()
        {
            Id = ContentId.New(),
            Collection = "docs",
            Path = new ContentPath(path),
            Title = title,
            Body = body,
        };

    private static async Task<WebApplication> StartAsync(NpgsqlDataSource dataSource, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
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
        var app = builder.Build();
        _ = app.MapForgeCms();
        await app.StartAsync(ct);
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
