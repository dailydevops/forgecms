namespace NetEvolve.ForgeCMS.Tests.Integration.Assets.AzureBlob;

using System.Reflection;
using Aspire.Hosting;
using Aspire.Hosting.Testing;
using Azure.Storage.Blobs;
using NetEvolve.ForgeCMS.Assets.AzureBlob;
using Npgsql;
using TUnit.Core.Interfaces;

/// <summary>
/// PostgreSQL and the Floci Azure storage emulator, started through the Aspire testing API and shared by the test session.
/// The <c>content</c> database holds the asset metadata, the <c>storage</c> resource the blobs.
/// </summary>
public sealed class AzureBlobFixture : IAsyncInitializer, IAsyncDisposable
{
    private IDistributedApplicationTestingBuilder? _builder;
    private DistributedApplication? _app;
    private int _containers;

    /// <summary>Gets the database with the migrated asset metadata table.</summary>
    public NpgsqlDataSource Database { get; private set; } = null!;

    /// <summary>Gets the connection string of the database.</summary>
    public string DatabaseConnectionString { get; private set; } = null!;

    /// <summary>Gets the blob service of the emulator.</summary>
    public BlobServiceClient Blobs { get; private set; } = null!;

    /// <summary>Gets the connection string of the emulator.</summary>
    public string StorageConnectionString { get; private set; } = null!;

    /// <summary>Gets the container of the store created last.</summary>
    public BlobContainerClient Container { get; private set; } = null!;

    /// <summary>Creates a fresh store over an empty metadata table and a new container.</summary>
    /// <returns>The store under test.</returns>
    public AzureBlobAssetStore CreateStore()
    {
        using var truncate = Database.CreateCommand("TRUNCATE asset_blob");
        _ = truncate.ExecuteNonQuery();
        Container = Blobs.GetBlobContainerClient($"assets-{Interlocked.Increment(ref _containers)}");
        _ = Container.CreateIfNotExists();
        return new AzureBlobAssetStore(Container, Database);
    }

    /// <inheritdoc/>
    public async Task InitializeAsync()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(5));
        var token = timeout.Token;
        var entryPoint = Assembly.Load("ForgeCMS.AppHost").EntryPoint!.DeclaringType!;
        _builder = await DistributedApplicationTestingBuilder.CreateAsync(entryPoint, token).ConfigureAwait(false);

        // Only PostgreSQL and the Floci storage of the AppHost are needed; the other resources never start here.
        var needed = new[] { "postgres", "content", "floci", "storage" };
        foreach (
            var resource in _builder
                .Resources.Where(r =>
                    !needed.Contains(r.Name) && !r.Name.StartsWith("postgres-", StringComparison.Ordinal)
                )
                .ToList()
        )
        {
            _ = _builder.Resources.Remove(resource);
        }

        _app = await _builder.BuildAsync(token).ConfigureAwait(false);
        await _app.StartAsync(token).ConfigureAwait(false);
        _ = await _app.ResourceNotifications.WaitForResourceHealthyAsync("content", token).ConfigureAwait(false);
        _ = await _app.ResourceNotifications.WaitForResourceHealthyAsync("storage", token).ConfigureAwait(false);

        DatabaseConnectionString = (await _app.GetConnectionStringAsync("content", token).ConfigureAwait(false))!;
        Database = NpgsqlDataSource.Create(DatabaseConnectionString);
        StorageConnectionString = (await _app.GetConnectionStringAsync("storage", token).ConfigureAwait(false))!;
        Blobs = new BlobServiceClient(StorageConnectionString);
        await AzureBlobAssetSchema.EnsureAsync(Database, token).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        if (Database is not null)
        {
            await Database.DisposeAsync().ConfigureAwait(false);
        }

        if (_app is not null)
        {
            await _app.DisposeAsync().ConfigureAwait(false);
        }

        if (_builder is not null)
        {
            await _builder.DisposeAsync().ConfigureAwait(false);
        }
    }
}
