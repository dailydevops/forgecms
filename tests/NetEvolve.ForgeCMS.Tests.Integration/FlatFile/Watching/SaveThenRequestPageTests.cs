namespace NetEvolve.ForgeCMS.Tests.Integration.FlatFile.Watching;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using NetEvolve.ForgeCMS;
using NetEvolve.ForgeCMS.Abstractions.Authorization;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Messaging;
using NetEvolve.ForgeCMS.FlatFile.Content;
using NetEvolve.ForgeCMS.Routing;
using NetEvolve.ForgeCMS.Tests.Contracts.Authorization;
using NetEvolve.ForgeCMS.Tests.Integration.Audit;
using NetEvolve.ForgeCMS.Tests.Integration.FlatFile.Content;
using NetEvolve.ForgeCMS.Tests.Integration.Routing.Theme;
using NetEvolve.ForgeCMS.Theming;
using NetEvolve.Pulse;
using NetEvolve.Pulse.Extensibility;

/// <summary>
/// WP-120e: a page request right after a save or delete command returns, without waiting for the file watcher (which
/// is not running here), never sees a stale route index and never leaves a stale page in the cache.
/// </summary>
public class SaveThenRequestPageTests
{
    private static async Task<(WebApplication App, FlatFileFixture Fixture)> StartAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var fixture = new FlatFileFixture();
        fixture.Write("docs/d.md", "---\ntitle: Old Title\ndraft: true\n---\nbody\n");
        fixture.Write("docs/p.md", "---\ntitle: Present\n---\nbody\n");
        var builder = WebApplication.CreateBuilder();
        _ = builder.WebHost.UseTestServer();
        _ = builder.Logging.ClearProviders();
        _ = builder
            .Services.AddSingleton<ICmsAuthorizer>(FixedRightsAuthorizer.AllowAll)
            .AddSingleton<ICurrentActorService>(new FixedActorService())
            .AddSingleton<RenderCounter>();
        _ = builder
            .Services.AddForgeCms()
            .UseTempAuditDirectory()
            .AddForgeCmsTheme<TestTheme>()
            .AddFlatFileStore(o =>
            {
                o.ContentRoot = fixture.Root;
                o.WatchForChanges = false;
            });
        // The publishing scheduler rebuilds the index on every change event; without it only the command refreshes it.
        _ = builder.Services.RemoveAll<IHostedService>();
        var app = builder.Build();
        _ = app.MapForgeCms();
        await app.StartAsync(ct);
        return (app, fixture);
    }

    private sealed record Reply(int Status, string Body);

    private static async Task<Reply> GetAsync(WebApplication app, string path, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var context = await app.GetTestServer().SendAsync(c => c.Request.Path = path, ct);
        using var reader = new StreamReader(context.Response.Body);
        return new Reply(context.Response.StatusCode, await reader.ReadToEndAsync(ct));
    }

    private static async Task<TResult> SendAsync<TCommand, TResult>(
        WebApplication app,
        TCommand command,
        CancellationToken ct
    )
        where TCommand : ICommand<TResult>
    {
        ct.ThrowIfCancellationRequested();
        using var scope = app.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<IMediator>().SendAsync<TCommand, TResult>(command, ct);
    }

    [Test]
    public async Task Publish_PageIsServedRightAfterTheCommandReturns(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var (app, fixture) = await StartAsync(ct);
        await using var host = app;
        using var files = fixture;
        var before = await GetAsync(app, "/docs/d", ct);
        var store = app.Services.GetRequiredService<IContentStore>();
        var current = (await store.GetAsync(new ContentPath("docs/d.md"), ct))!;

        _ = await SendAsync<SaveContent, ContentItem>(
            app,
            new(current with { Draft = false, Title = "New Title" }, current.Version),
            ct
        );
        var after = await GetAsync(app, "/docs/d", ct);

        _ = await Assert.That(before.Status).IsEqualTo(404);
        _ = await Assert.That(after.Status).IsEqualTo(200);
        _ = await Assert.That(after.Body).Contains("New Title");
    }

    [Test]
    public async Task Update_NoStalePageStaysInTheCache(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var (app, fixture) = await StartAsync(ct);
        await using var host = app;
        using var files = fixture;
        var first = await GetAsync(app, "/docs/p", ct);
        var store = app.Services.GetRequiredService<IContentStore>();
        var current = (await store.GetAsync(new ContentPath("docs/p.md"), ct))!;

        _ = await SendAsync<SaveContent, ContentItem>(
            app,
            new(current with { Title = "Changed Title" }, current.Version),
            ct
        );
        var second = await GetAsync(app, "/docs/p", ct);

        _ = await Assert.That(first.Body).Contains("Present");
        _ = await Assert.That(second.Body).Contains("Changed Title");
    }

    [Test]
    public async Task Delete_PageIsGoneRightAfterTheCommandReturns(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var (app, fixture) = await StartAsync(ct);
        await using var host = app;
        using var files = fixture;
        var before = await GetAsync(app, "/docs/p", ct);
        var store = app.Services.GetRequiredService<IContentStore>();
        var current = (await store.GetAsync(new ContentPath("docs/p.md"), ct))!;

        await using (var scope = app.Services.CreateAsyncScope())
        {
            await scope
                .ServiceProvider.GetRequiredService<IMediator>()
                .SendAsync(new DeleteContent(current.Path, current.Version!.Value), ct);
        }

        var after = await GetAsync(app, "/docs/p", ct);

        _ = await Assert.That(before.Status).IsEqualTo(200);
        _ = await Assert.That(after.Status).IsEqualTo(404);
    }
}
