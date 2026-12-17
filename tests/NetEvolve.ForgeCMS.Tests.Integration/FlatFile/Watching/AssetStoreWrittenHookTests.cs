namespace NetEvolve.ForgeCMS.Tests.Integration.FlatFile.Watching;

using System.Text;
using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.FlatFile.Assets;
using NetEvolve.ForgeCMS.Tests.Integration.FlatFile.Content;

public class AssetStoreWrittenHookTests
{
    [Test]
    public async Task SaveAndDelete_RaiseWrittenWithThePath_WhileTheWriteLockIsHeld(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var fixture = new FlatFileFixture();
        var store = (FlatFileAssetStore)fixture.Services.GetRequiredService<IAssetStore>();
        var seen = new List<(string Path, int LockCount)>();
        store.Written += path => seen.Add((path, store.WriteLock.CurrentCount));
        var path = new AssetPath("media/h.png");

        var info = await store.SaveAsync(path, new MemoryStream(Encoding.UTF8.GetBytes("x")), "image/png", null, ct);
        await store.DeleteAsync(path, info.Version, ct);

        _ = await Assert.That(seen.Select(s => s.Path)).IsEquivalentTo(["media/h.png", "media/h.png"]);
        _ = await Assert.That(seen.All(s => s.LockCount == 0)).IsTrue();
    }

    [Test]
    public async Task FailedSave_RaisesNothing(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var fixture = new FlatFileFixture();
        var store = (FlatFileAssetStore)fixture.Services.GetRequiredService<IAssetStore>();
        var seen = 0;
        store.Written += _ => seen++;

        _ = await Assert
            .That(async () =>
                await store.SaveAsync(new AssetPath("media/h.png"), new MemoryStream([1]), "text/x-unlisted", null, ct)
            )
            .Throws<ArgumentException>();

        _ = await Assert.That(seen).IsEqualTo(0);
    }
}
