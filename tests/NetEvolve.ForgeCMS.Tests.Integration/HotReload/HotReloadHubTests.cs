namespace NetEvolve.ForgeCMS.Tests.Integration.HotReload;

using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Messaging;
using NetEvolve.ForgeCMS.HotReload;

public class HotReloadHubTests
{
    private static ContentChanged Changed() =>
        new()
        {
            ContentId = ContentId.New(),
            Path = new ContentPath("pages/a.md"),
            Kind = ChangeKind.Updated,
        };

    [Test]
    public async Task Broadcast_ToASlowClient_KeepsAtMostOnePendingMessageAndNeverBlocks(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var hub = new HotReloadHub();
        using var slow = hub.TryJoin()!;
        using var fast = hub.TryJoin()!;

        for (var i = 0; i < 1000; i++)
        {
            hub.Broadcast();
        }

        _ = await Assert.That(slow.Reader.TryRead(out _)).IsTrue();
        _ = await Assert.That(slow.Reader.TryRead(out _)).IsFalse();
        _ = await Assert.That(fast.Reader.TryRead(out _)).IsTrue();
    }

    [Test]
    public async Task TryJoin_BeyondTheLimit_ReturnsNullUntilASlotIsFree(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var hub = new HotReloadHub();
        var joined = Enumerable.Range(0, HotReloadHub.MaxConnections).Select(_ => hub.TryJoin()!).ToArray();

        _ = await Assert.That(hub.TryJoin()).IsNull();
        joined[0].Dispose();
        joined[0].Dispose();
        using var again = hub.TryJoin();

        _ = await Assert.That(again).IsNotNull();
        _ = await Assert.That(hub.TryJoin()).IsNull();
        foreach (var c in joined)
        {
            c.Dispose();
        }
    }

    [Test]
    public async Task Dispose_CompletesTheConnectionsAndRefusesNewOnes(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var hub = new HotReloadHub();
        using var connection = hub.TryJoin()!;

        hub.Dispose();

        _ = await Assert.That(await connection.Reader.WaitToReadAsync(ct)).IsFalse();
        _ = await Assert.That(hub.TryJoin()).IsNull();
        hub.Broadcast();
    }

    [Test]
    public async Task Handler_NeverThrows_EvenWhenCancelledOrTheHubIsDisposed(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var hub = new HotReloadHub();
        var handler = new HotReloadHandler(hub);
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        hub.Dispose();

        await handler.HandleAsync(Changed(), cancelled.Token);
        await handler.HandleAsync(
            new AssetChanged
            {
                AssetId = NetEvolve.ForgeCMS.Abstractions.Assets.AssetId.New(),
                Path = new("media/a.png"),
                Kind = ChangeKind.Created,
            },
            cancelled.Token
        );
        await handler.HandleAsync(new SiteConfigurationChanged { Kind = ChangeKind.Updated }, cancelled.Token);

        _ = await Assert.That(hub.ConnectionCount).IsEqualTo(0);
    }
}
