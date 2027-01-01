namespace NetEvolve.ForgeCMS.Tests.Integration.Assets.AzureBlob;

using System.Text;
using Azure;
using Azure.Core;
using Azure.Core.Pipeline;
using Azure.Storage.Blobs;
using Microsoft.Extensions.Logging;
using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Assets.AzureBlob;
using Npgsql;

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

    [Test]
    public async Task Overwrite_WhenRemovingTheReplacedBlobFails_ReportsTheCommittedChange(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        _ = fixture.CreateStore();
        var path = new AssetPath("docs/a.txt");
        var store = StoreFailing(RequestMethod.Delete);
        var first = await store.SaveAsync(path, new MemoryStream([1]), "text/plain", null, ct);

        var second = await store.SaveAsync(path, new MemoryStream([2]), "text/plain", first.Version, ct);

        _ = await Assert.That((await store.GetAsync(path, ct))!.Info.Version).IsEqualTo(second.Version);
    }

    [Test]
    public async Task Delete_WhenRemovingTheBlobFails_ReportsTheCommittedChange(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        _ = fixture.CreateStore();
        var path = new AssetPath("a.bin");
        var store = StoreFailing(RequestMethod.Delete);
        var saved = await store.SaveAsync(path, new MemoryStream([1]), "application/octet-stream", null, ct);

        await store.DeleteAsync(path, saved.Version, ct);

        _ = await Assert.That(await store.GetAsync(path, ct)).IsNull();
    }

    [Test]
    public async Task Save_WhenReadingTheUploadFails_RemovesTheUpload(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        _ = fixture.CreateStore();
        var store = StoreFailing(RequestMethod.Head);

        _ = await Assert
            .That(async () =>
                await store.SaveAsync(new AssetPath("a.bin"), new MemoryStream([1]), "text/plain", null, ct)
            )
            .Throws<RequestFailedException>()
            .WithMessage("injected HEAD failure", StringComparison.Ordinal);

        await foreach (var blob in fixture.Container.GetBlobsAsync(cancellationToken: ct))
        {
            throw new InvalidOperationException($"Blob '{blob.Name}' was not removed.");
        }
    }

    [Test]
    public async Task Save_WhenTheCleanupFailsToo_ReportsTheOriginalError(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        _ = fixture.CreateStore();
        var store = StoreFailing(RequestMethod.Head, RequestMethod.Delete);

        _ = await Assert
            .That(async () =>
                await store.SaveAsync(new AssetPath("a.bin"), new MemoryStream([1]), "text/plain", null, ct)
            )
            .Throws<RequestFailedException>()
            .WithMessage("injected HEAD failure", StringComparison.Ordinal);
    }

    [Test]
    public async Task Save_WhenTheRowWriteThrowsAfterTheCommit_KeepsTheReferencedBlob(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var store = fixture.CreateStore();
        var path = new AssetPath("docs/a.txt");
        var first = await store.SaveAsync(path, new MemoryStream([1]), "text/plain", null, ct);
        var builder = new NpgsqlDataSourceBuilder(fixture.DatabaseConnectionString);
        using var loggerFactory = new FailAfterUpdateLoggerFactory();
        _ = builder.UseLoggerFactory(loggerFactory);
        await using var dataSource = builder.Build();
        var failing = new AzureBlobAssetStore(fixture.Container, dataSource);

        _ = await Assert
            .That(async () => await failing.SaveAsync(path, new MemoryStream([2]), "text/plain", first.Version, ct))
            .Throws<Exception>();

        var handle = await store.GetAsync(path, ct);
        _ = await Assert.That(handle!.Info.Version).IsNotEqualTo(first.Version);
        await using var content = await handle.OpenReadAsync(ct);
        _ = await Assert.That(content.ReadByte()).IsEqualTo(2);
    }

    private AzureBlobAssetStore StoreFailing(params RequestMethod[] methods)
    {
        var options = new BlobClientOptions();
        options.AddPolicy(new FailingPolicy(methods), HttpPipelinePosition.PerCall);
        var container = new BlobContainerClient(fixture.StorageConnectionString, fixture.Container.Name, options);
        return new AzureBlobAssetStore(container, fixture.Database);
    }

    // Npgsql reports a command as completed only after the server has answered, so throwing here is a failure after the commit.
    private sealed class FailAfterUpdateLoggerFactory : ILoggerFactory, ILogger
    {
        public ILogger CreateLogger(string categoryName) => this;

        public void AddProvider(ILoggerProvider provider) { }

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter
        )
        {
            if (
                eventId.Id == NpgsqlEventId.CommandExecutionCompleted
                && formatter(state, exception).Contains("UPDATE asset_blob", StringComparison.Ordinal)
            )
            {
                throw new IOException("injected failure after commit");
            }
        }

        public void Dispose() { }
    }

    private sealed class FailingPolicy(RequestMethod[] methods) : HttpPipelineSynchronousPolicy
    {
        public override void OnSendingRequest(HttpMessage message)
        {
            if (methods.Contains(message.Request.Method))
            {
                throw new RequestFailedException($"injected {message.Request.Method} failure");
            }
        }
    }
}
