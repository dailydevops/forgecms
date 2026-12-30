namespace NetEvolve.ForgeCMS.Tests.Integration.Assets.AzureBlob;

using System.Text;
using NetEvolve.ForgeCMS.Abstractions.Assets;

/// <summary>Behavior of <c>AzureBlobAssetStore</c> beyond the shared contract: where data and metadata live.</summary>
[NotInParallel("azure-blob")]
[Timeout(300_000)]
[ClassDataSource<AzureBlobFixture>(Shared = SharedType.PerTestSession)]
public sealed class AzureBlobAssetStoreTests(AzureBlobFixture fixture)
{
    [Test]
    public async Task Save_StoresBinaryInBlobAndMetadataInPostgreSql(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var store = fixture.CreateStore();
        var saved = await store.SaveAsync(
            new AssetPath("docs/a.txt"),
            new MemoryStream(Encoding.UTF8.GetBytes("hello")),
            "text/plain",
            null,
            ct
        );

        await using var command = fixture.Database.CreateCommand(
            "SELECT content_type, length FROM asset_blob WHERE path = 'docs/a.txt'"
        );
        await using var reader = await command.ExecuteReaderAsync(ct);
        _ = await Assert.That(await reader.ReadAsync(ct)).IsTrue();
        _ = await Assert.That(reader.GetString(0)).IsEqualTo("text/plain");
        _ = await Assert.That(reader.GetInt64(1)).IsEqualTo(5L);
        _ = await Assert.That(saved.Length).IsEqualTo(5L);
    }

    [Test]
    public async Task Overwrite_RemovesTheReplacedBlob(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var store = fixture.CreateStore();
        var path = new AssetPath("docs/a.txt");
        var first = await store.SaveAsync(path, new MemoryStream([1]), "text/plain", null, ct);
        _ = await store.SaveAsync(path, new MemoryStream([2]), "text/plain", first.Version, ct);

        var container = fixture.Container;
        var names = new List<string>();
        await foreach (var blob in container.GetBlobsAsync(cancellationToken: ct))
        {
            names.Add(blob.Name);
        }

        _ = await Assert.That(names.Count).IsEqualTo(1);
    }

    [Test]
    public async Task Delete_RemovesTheBlob(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var store = fixture.CreateStore();
        var saved = await store.SaveAsync(
            new AssetPath("a.bin"),
            new MemoryStream([1]),
            "application/octet-stream",
            null,
            ct
        );
        await store.DeleteAsync(saved.Path, saved.Version, ct);

        var container = fixture.Container;
        await foreach (var blob in container.GetBlobsAsync(cancellationToken: ct))
        {
            throw new InvalidOperationException($"Blob '{blob.Name}' was not deleted.");
        }
    }
}
