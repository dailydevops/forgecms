namespace NetEvolve.ForgeCMS.Tests.Integration.FlatFile.Watching;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using NetEvolve.ForgeCMS;
using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Authorization;
using NetEvolve.ForgeCMS.Abstractions.Messaging;
using NetEvolve.ForgeCMS.Abstractions.Routing;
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
/// WP-120g (#338): the asset commands only write below <c>media/</c>, which the route index does not serve (the asset
/// delivery reads the asset store). So no <see cref="AssetChanged"/> handler can see a stale route, and a request
/// right after a command is answered from the store. These tests document that; no refresh is needed.
/// </summary>
public class AssetCommandRouteIndexTests
{
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 0];

    private static readonly byte[] Png2 = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 0, 1, 2, 3];

    private sealed class RouteProbe(IServiceProvider services) : IEventHandler<AssetChanged>
    {
        public List<(ChangeKind Kind, RouteResolution Resolved)> Seen { get; } = [];

        public async Task HandleAsync(AssetChanged message, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var index = services.GetRequiredService<IContentRouteIndex>();
            var resolved = await index.ResolveAsync("/" + message.Path.Value, cancellationToken);
            Seen.Add((message.Kind, resolved));
        }
    }

    private static Task<AssetInfo> UploadAsync(
        WatcherHarness h,
        string path,
        byte[] bytes,
        AssetVersion? expected,
        CancellationToken ct
    ) =>
        h.SendAsync<SaveAsset, AssetInfo>(
            new SaveAsset(new AssetPath(path), new MemoryStream(bytes), "image/png", expected),
            ct
        );

    [Test]
    public async Task UploadReplaceDelete_RouteIndexNeverServesTheMediaAddress_AtTheEvent(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        RouteProbe? probe = null;
        await using var h = new WatcherHarness(configure: s =>
            s.AddSingleton<IEventHandler<AssetChanged>>(sp => probe = new RouteProbe(sp))
        );
        _ = await h.StartAsync(ct);

        var created = await UploadAsync(h, "media/pic.png", Png, null, ct);
        var updated = await UploadAsync(h, "media/pic.png", Png2, created.Version, ct);
        await h.SendAsync(new DeleteAsset(updated.Path, updated.Version), ct);

        _ = await Assert
            .That(probe!.Seen.Select(s => s.Kind))
            .IsEquivalentTo([ChangeKind.Created, ChangeKind.Updated, ChangeKind.Deleted]);
        _ = await Assert.That(probe.Seen.All(s => s.Resolved is RouteNotFound)).IsTrue();
    }

    [Test]
    public async Task PageLocalAsset_CannotBeWrittenOrDeletedByTheAssetCommands(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var h = new WatcherHarness();
        h.Fixture.Write("docs/guide/index.md", "---\ntitle: G\n---\nx\n");
        h.Fixture.Write("docs/guide/pic.png", "bytes");
        _ = await h.StartAsync(ct);

        _ = await Assert
            .That(async () => await UploadAsync(h, "docs/guide/new.png", Png, null, ct))
            .Throws<UploadRejectedException>();
        var existing = (
            await h.Services.GetRequiredService<IAssetStore>().GetAsync(new AssetPath("docs/guide/pic.png"), ct)
        )!;
        _ = await Assert
            .That(async () => await h.SendAsync(new DeleteAsset(existing.Info.Path, existing.Info.Version), ct))
            .Throws<InvalidAssetPathException>();
        _ = await Assert.That(h.Assets.Events).IsEmpty();
    }

    private static async Task<WebApplication> StartAppAsync(FlatFileFixture fixture, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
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
        _ = builder.Services.RemoveAll<IHostedService>();
        var app = builder.Build();
        _ = app.MapForgeCms();
        await app.StartAsync(ct);
        return app;
    }

    private sealed record Reply(int Status, byte[] Body);

    private static async Task<Reply> GetAsync(WebApplication app, string path, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var context = await app.GetTestServer().SendAsync(c => c.Request.Path = path, ct);
        using var buffer = new MemoryStream();
        await context.Response.Body.CopyToAsync(buffer, ct);
        return new Reply(context.Response.StatusCode, buffer.ToArray());
    }

    [Test]
    public async Task Request_RightAfterUploadReplaceAndDelete_IsAnsweredFromTheStore(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var fixture = new FlatFileFixture();
        await using var app = await StartAppAsync(fixture, ct);
        var before = await GetAsync(app, "/media/pic.png", ct);

        AssetInfo created;
        AssetInfo updated;
        await using (var scope = app.Services.CreateAsyncScope())
        {
            var mediator = scope.ServiceProvider.GetRequiredService<IMediator>();
            created = await mediator.SendAsync<SaveAsset, AssetInfo>(
                new SaveAsset(new AssetPath("media/pic.png"), new MemoryStream(Png), "image/png", null),
                ct
            );
            var afterCreate = await GetAsync(app, "/media/pic.png", ct);
            updated = await mediator.SendAsync<SaveAsset, AssetInfo>(
                new SaveAsset(new AssetPath("media/pic.png"), new MemoryStream(Png2), "image/png", created.Version),
                ct
            );
            var afterUpdate = await GetAsync(app, "/media/pic.png", ct);
            await mediator.SendAsync(new DeleteAsset(updated.Path, updated.Version), ct);
            var afterDelete = await GetAsync(app, "/media/pic.png", ct);

            _ = await Assert.That(before.Status).IsEqualTo(404);
            _ = await Assert.That(afterCreate.Status).IsEqualTo(200);
            _ = await Assert.That(afterCreate.Body).IsEquivalentTo(Png);
            _ = await Assert.That(afterUpdate.Status).IsEqualTo(200);
            _ = await Assert.That(afterUpdate.Body).IsEquivalentTo(Png2);
            _ = await Assert.That(afterDelete.Status).IsEqualTo(404);
        }
    }
}
