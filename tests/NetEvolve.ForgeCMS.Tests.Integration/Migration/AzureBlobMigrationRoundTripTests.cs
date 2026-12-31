namespace NetEvolve.ForgeCMS.Tests.Integration.Migration;

using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Migration;
using NetEvolve.ForgeCMS.Tests.Integration.Assets.AzureBlob;
using NetEvolve.ForgeCMS.Tests.Integration.FlatFile.Content;

/// <summary>Flat file to Azure Blob to flat file keeps the assets identical.</summary>
[NotInParallel("azure-blob")]
[Timeout(300_000)]
[ClassDataSource<AzureBlobFixture>(Shared = SharedType.PerTestSession)]
public sealed class AzureBlobMigrationRoundTripTests(AzureBlobFixture azure)
{
    [Test]
    public async Task AssetRoundTrip_FlatFileToAzureBlobToFlatFile_IsIdentical(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var first = new FlatFileFixture();
        using var second = new FlatFileFixture();
        var flatA = first.Services.GetRequiredService<IAssetStore>();
        var flatB = second.Services.GetRequiredService<IAssetStore>();
        var blob = azure.CreateStore();
        byte[] png = [1, 2, 3, 4, 5, 0, 255];
        var txt = "synthetic"u8.ToArray();
        _ = await flatA.SaveAsync(new AssetPath("media/a.png"), new MemoryStream(png), "image/png", null, ct);
        _ = await flatA.SaveAsync(new AssetPath("media/sub/b.txt"), new MemoryStream(txt), "text/plain", null, ct);

        var there = await AssetMigrator.CopyAsync(flatA, blob, dryRun: false, ct);
        var back = await AssetMigrator.CopyAsync(blob, flatB, dryRun: false, ct);

        _ = await Assert.That(there.Copied).IsEqualTo(2);
        _ = await Assert.That(there.Verified).IsTrue();
        _ = await Assert.That(back.Copied).IsEqualTo(2);
        _ = await Assert.That(back.Verified).IsTrue();
        _ = await Assert.That(back.TargetCount).IsEqualTo(2);
        _ = await Assert.That(await ReadAsync(flatB, "media/a.png", ct)).IsEquivalentTo(png);
        _ = await Assert.That(await ReadAsync(flatB, "media/sub/b.txt", ct)).IsEquivalentTo(txt);
    }

    private static async Task<byte[]> ReadAsync(IAssetStore store, string path, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var handle = await store.GetAsync(new AssetPath(path), ct);
        _ = await Assert.That(handle).IsNotNull();
        await using var stream = await handle!.OpenReadAsync(ct);
        using var buffer = new MemoryStream();
        await stream.CopyToAsync(buffer, ct);
        return buffer.ToArray();
    }
}
