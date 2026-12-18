namespace NetEvolve.ForgeCMS.Tests.Unit.Admin.Assets;

using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Authorization;
using NetEvolve.ForgeCMS.Admin.Assets;
using NetEvolve.ForgeCMS.Tests.Unit.Admin.Roles;

/// <summary>The error branches of the asset actions: failing stores, a failing actor service, missing limits.</summary>
public class AssetActionsFailureTests
{
    private static FaultyAssetStore Fault(AssetHost host)
    {
        var faulty = new FaultyAssetStore(host.Roles.Assets);
        _ = host.Roles.Context.Services.AddSingleton<IAssetStore>(faulty);
        return faulty;
    }

    private static async Task<AssetActionResult> Upload(AssetHost host)
    {
        var (actions, scope) = host.Actions();
        using var guard = scope;
        var result = await actions.UploadAsync("a.png", AssetHost.Png.Length, AssetHost.Open(AssetHost.Png), default);
        return result;
    }

    private static AssetInfo Info(string path = "media/a.png") =>
        new()
        {
            Id = AssetId.New(),
            Path = new AssetPath(path),
            ContentType = "image/png",
            Length = 1,
            Version = new AssetVersion("v1"),
            LastModified = DateTimeOffset.UnixEpoch,
        };

    [Test]
    public async Task Upload_StoreThatAlwaysConflicts_GivesUpWithNameTaken()
    {
        // The core hides a conflict from an author as a missing permission, so the editor sees the real one.
        using var host = new AssetHost(RoleHost.EditorClaim);
        var store = Fault(host);
        store.OnSave = new AssetConflictException(new AssetPath("media/a.png"));

        var result = await Upload(host);

        _ = await Assert.That(result.ErrorKey).IsEqualTo("NameTaken");
    }

    [Test]
    public async Task Upload_CoreRefusesThePermission_IsNotPermitted()
    {
        using var host = new AssetHost(RoleHost.AuthorClaim);
        Fault(host).OnSave = new PermissionDeniedException();

        var result = await Upload(host);

        _ = await Assert.That(result.ErrorKey).IsEqualTo("NotPermitted");
    }

    [Test]
    public async Task Upload_UnexpectedStoreFailure_IsAGenericMessage()
    {
        using var host = new AssetHost(RoleHost.AuthorClaim);
        Fault(host).OnSave = new InvalidOperationException("secret internal detail");

        var result = await Upload(host);

        _ = await Assert.That(result.ErrorKey).IsEqualTo("UploadFailed");
    }

    [Test]
    public async Task Upload_Cancelled_IsNotSwallowed()
    {
        using var host = new AssetHost(RoleHost.AuthorClaim);
        Fault(host).OnSave = new OperationCanceledException();

        _ = await Assert.ThrowsAsync<OperationCanceledException>(async () => await Upload(host));
    }

    [Test]
    public async Task Rights_ActorServiceThatFails_MeansNoRights()
    {
        using var host = new AssetHost(RoleHost.AdminClaim);
        _ = host.Roles.Context.Services.AddScoped<ICurrentActorService>(_ => new ThrowingActors());
        var (actions, scope) = host.Actions();
        using var guard = scope;

        var rights = await actions.ReadRightsAsync(default);
        var result = await actions.UploadAsync("a.png", 1, AssetHost.Open(AssetHost.Png), default);

        _ = await Assert.That(rights).IsEqualTo((false, false));
        _ = await Assert.That(result.ErrorKey).IsEqualTo("NotPermitted");
    }

    [Test]
    public async Task Rights_CancelledActorService_IsNotSwallowed()
    {
        using var host = new AssetHost(RoleHost.AdminClaim);
        _ = host.Roles.Context.Services.AddScoped<ICurrentActorService>(_ => new CancellingActors());
        var (actions, scope) = host.Actions();
        using var guard = scope;

        _ = await Assert.ThrowsAsync<OperationCanceledException>(async () => await actions.ReadRightsAsync(default));
    }

    [Test]
    public async Task Replace_WithoutRegisteredLimits_IsRefused()
    {
        using var host = new AssetHost(RoleHost.EditorClaim);
        host.RemoveLimits();
        var (actions, scope) = host.Actions();
        using var guard = scope;

        var result = await actions.ReplaceAsync(Info(), 1, AssetHost.Open(AssetHost.Png), default);

        _ = await Assert.That(result.ErrorKey).IsEqualTo("UploadsUnavailable");
    }

    [Test]
    public async Task Replace_DeclaredSizeOverTheLimit_IsRefusedBeforeReading()
    {
        using var host = new AssetHost(RoleHost.EditorClaim, limit: 64);
        var opened = false;
        var (actions, scope) = host.Actions();
        using var guard = scope;

        var result = await actions.ReplaceAsync(
            Info(),
            1000,
            _ =>
            {
                opened = true;
                return new MemoryStream(AssetHost.Png);
            },
            default
        );

        _ = await Assert.That(result.ErrorKey).IsEqualTo("RejectedTooLarge");
        _ = await Assert.That(opened).IsFalse();
    }

    private sealed class ThrowingActors : ICurrentActorService
    {
        public ValueTask<CmsActor?> GetActorAsync(CancellationToken ct) => throw new InvalidOperationException("boom");
    }

    private sealed class CancellingActors : ICurrentActorService
    {
        public ValueTask<CmsActor?> GetActorAsync(CancellationToken ct) => throw new OperationCanceledException();
    }
}
