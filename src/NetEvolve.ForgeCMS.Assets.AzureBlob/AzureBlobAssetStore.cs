namespace NetEvolve.ForgeCMS.Assets.AzureBlob;

using Azure;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Content;
using Npgsql;

/// <summary>Azure Blob Storage implementation of <see cref="IAssetStore"/>: binary data in blobs, metadata in PostgreSQL.</summary>
/// <remarks>
/// The metadata table must exist first (see <see cref="AzureBlobAssetSchema"/>). Every save writes a new immutable blob named
/// <c>{id}/{version}</c>; the compare-and-set of the version happens in one SQL statement, so a lost race removes its own blob
/// and leaves the stored asset untouched. Credentials belong to the <see cref="BlobContainerClient"/> the host passes in.
/// <para>
/// Removing a blob that is no longer referenced is best effort: a failure is logged as a warning and does not fail the
/// committed save or delete, so the blob stays behind.
/// </para>
/// <para>
/// If writing the metadata row throws (lost connection, timeout, cancellation), the change may still be committed, so the
/// new blob is kept. It stays behind unreferenced if the change was not committed.
/// </para>
/// <para>
/// A replaced or deleted blob is removed at once. A download of the previous version that is still running, and an
/// <see cref="AssetHandle"/> obtained before the change, can then fail; the caller reads the asset again.
/// </para>
/// </remarks>
public sealed partial class AzureBlobAssetStore : IAssetStore
{
    private const string Columns = "id, path, blob_name, content_type, length, version, last_modified";

    private readonly BlobContainerClient _container;
    private readonly NpgsqlDataSource _dataSource;
    private readonly ILogger<AzureBlobAssetStore> _logger;

    /// <summary>Initializes a new instance of the <see cref="AzureBlobAssetStore"/> class.</summary>
    /// <param name="container">The existing blob container; created and authorized by the host.</param>
    /// <param name="dataSource">The database with the metadata table.</param>
    /// <param name="logger">Receives a warning for every blob that could not be removed.</param>
    public AzureBlobAssetStore(
        BlobContainerClient container,
        NpgsqlDataSource dataSource,
        ILogger<AzureBlobAssetStore>? logger = null
    )
    {
        ArgumentNullException.ThrowIfNull(container);
        ArgumentNullException.ThrowIfNull(dataSource);

        _container = container;
        _dataSource = dataSource;
        _logger = logger ?? NullLogger<AzureBlobAssetStore>.Instance;
    }

    /// <inheritdoc/>
    public async ValueTask<AssetHandle?> GetAsync(AssetPath path, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        RequireInitialized(path);

        var row = await FindAsync(path, ct).ConfigureAwait(false);
        if (row is null)
        {
            return null;
        }

        var blob = _container.GetBlobClient(row.BlobName);
        return new AssetHandle(row.Info, async token =>
            await blob.OpenReadAsync(new BlobOpenReadOptions(false), token).ConfigureAwait(false)
        );
    }

    /// <inheritdoc/>
    public async ValueTask<PagedResult<AssetInfo>> ListAsync(AssetQuery query, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(query);

        const string filter =
            "(@prefix::text IS NULL OR starts_with(path, @prefix)) AND (@type::text IS NULL OR lower(content_type) = lower(@type))";
        using var batch = _dataSource.CreateBatch();
        var count = new NpgsqlBatchCommand($"SELECT count(*) FROM asset_blob WHERE {filter}");
        var page = new NpgsqlBatchCommand(
            $"SELECT {Columns} FROM asset_blob WHERE {filter} ORDER BY path COLLATE \"C\" LIMIT @limit OFFSET @offset"
        );
        foreach (var command in new[] { count, page })
        {
            _ = command.Parameters.Add(new NpgsqlParameter<string?>("prefix", query.PathPrefix));
            _ = command.Parameters.Add(new NpgsqlParameter<string?>("type", query.ContentType));
        }

        _ = page.Parameters.AddWithValue("limit", query.PageSize);
        _ = page.Parameters.AddWithValue("offset", (long)(query.Page - 1) * query.PageSize);
        batch.BatchCommands.Add(count);
        batch.BatchCommands.Add(page);

        using var reader = await batch.ExecuteReaderAsync(ct).ConfigureAwait(false);
        _ = await reader.ReadAsync(ct).ConfigureAwait(false);
        var total = (int)reader.GetInt64(0);
        _ = await reader.NextResultAsync(ct).ConfigureAwait(false);
        var items = new List<AssetInfo>();
        while (await reader.ReadAsync(ct).ConfigureAwait(false))
        {
            items.Add(Read(reader).Info);
        }

        return new PagedResult<AssetInfo>(items, total, query.Page, query.PageSize);
    }

    /// <inheritdoc/>
    public async ValueTask<AssetInfo> SaveAsync(
        AssetPath path,
        Stream content,
        string contentType,
        AssetVersion? expectedVersion,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        RequireInitialized(path);
        ArgumentNullException.ThrowIfNull(content);
        ArgumentException.ThrowIfNullOrWhiteSpace(contentType);

        var current = await FindAsync(path, ct).ConfigureAwait(false);
        if (expectedVersion is null ? current is not null : current is null)
        {
            throw current is null ? new AssetNotFoundException(path) : new AssetConflictException(path);
        }

        if (current is not null && current.Info.Version != expectedVersion)
        {
            throw new AssetConflictException(path);
        }

        var id = current?.Info.Id ?? AssetId.New();
        var version = Guid.NewGuid().ToString("N");
        var blobName = $"{id.Value:N}/{version}";
        var blob = _container.GetBlobClient(blobName);
        AssetInfo info;
        var stored = false;
        // Removable only while the row cannot reference the blob: once a row write throws, its outcome is unknown.
        var unreferenced = true;
        try
        {
            _ = await blob.UploadAsync(
                    content,
                    new BlobUploadOptions { HttpHeaders = new BlobHttpHeaders { ContentType = contentType } },
                    ct
                )
                .ConfigureAwait(false);
            var length = (await blob.GetPropertiesAsync(cancellationToken: ct).ConfigureAwait(false))
                .Value
                .ContentLength;
            info = new AssetInfo
            {
                Id = id,
                Path = path,
                ContentType = contentType,
                Length = length,
                Version = new AssetVersion(version),
                LastModified = DateTimeOffset.UtcNow,
            };
            unreferenced = false;
            stored = await WriteRowAsync(info, blobName, expectedVersion, ct).ConfigureAwait(false);
            unreferenced = !stored;
        }
        finally
        {
            if (unreferenced)
            {
                await TryDeleteBlobAsync(blobName, CancellationToken.None).ConfigureAwait(false);
            }
        }

        if (!stored)
        {
            throw new AssetConflictException(path);
        }

        if (current is not null)
        {
            await TryDeleteBlobAsync(current.BlobName, CancellationToken.None).ConfigureAwait(false);
        }

        return info;
    }

    /// <inheritdoc/>
    public async ValueTask DeleteAsync(AssetPath path, AssetVersion expectedVersion, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        RequireInitialized(path);

        using var command = _dataSource.CreateCommand(
            "DELETE FROM asset_blob WHERE path = $1 AND version = $2 RETURNING blob_name"
        );
        _ = command.Parameters.Add(new NpgsqlParameter { Value = path.Value });
        _ = command.Parameters.Add(new NpgsqlParameter { Value = expectedVersion.Value });
        var blobName = (string?)await command.ExecuteScalarAsync(ct).ConfigureAwait(false);
        if (blobName is null)
        {
            var exists = await FindAsync(path, ct).ConfigureAwait(false) is not null;
            throw exists ? new AssetConflictException(path) : new AssetNotFoundException(path);
        }

        await TryDeleteBlobAsync(blobName, CancellationToken.None).ConfigureAwait(false);
    }

    // The metadata row decides what exists: a failed removal only leaves an unreferenced blob, so it must neither fail a
    // committed change nor replace the error of a failed one.
    private async Task TryDeleteBlobAsync(string blobName, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        try
        {
            _ = await _container
                .GetBlobClient(blobName)
                .DeleteIfExistsAsync(cancellationToken: ct)
                .ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            LogBlobNotRemoved(_logger, ex, blobName);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Blob '{BlobName}' could not be removed and is left behind.")]
    private static partial void LogBlobNotRemoved(ILogger logger, Exception exception, string blobName);

    private static void RequireInitialized(AssetPath path) =>
        ArgumentException.ThrowIfNullOrEmpty(path.Value, nameof(path));

    private async Task<bool> WriteRowAsync(
        AssetInfo info,
        string blobName,
        AssetVersion? expected,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        var sql = expected is null
            ? """
                INSERT INTO asset_blob (path, id, blob_name, content_type, length, version, last_modified)
                VALUES (@path, @id, @blob, @type, @length, @version, @modified)
                ON CONFLICT (path) DO NOTHING
                """
            : """
                UPDATE asset_blob SET blob_name = @blob, content_type = @type, length = @length, version = @version,
                    last_modified = @modified
                WHERE path = @path AND version = @expected
                """;
        using var command = _dataSource.CreateCommand(sql);
        _ = command.Parameters.AddWithValue("path", info.Path.Value);
        _ = command.Parameters.AddWithValue("blob", blobName);
        _ = command.Parameters.AddWithValue("type", info.ContentType);
        _ = command.Parameters.AddWithValue("length", info.Length);
        _ = command.Parameters.AddWithValue("version", info.Version.Value);
        _ = command.Parameters.AddWithValue("modified", info.LastModified);
        if (expected is null)
        {
            _ = command.Parameters.AddWithValue("id", info.Id.Value);
        }
        else
        {
            _ = command.Parameters.AddWithValue("expected", expected.Value.Value);
        }

        return await command.ExecuteNonQueryAsync(ct).ConfigureAwait(false) == 1;
    }

    private async Task<Row?> FindAsync(AssetPath path, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var command = _dataSource.CreateCommand($"SELECT {Columns} FROM asset_blob WHERE path = $1");
        _ = command.Parameters.Add(new NpgsqlParameter { Value = path.Value });
        using var reader = await command.ExecuteReaderAsync(ct).ConfigureAwait(false);
        return await reader.ReadAsync(ct).ConfigureAwait(false) ? Read(reader) : null;
    }

    private static Row Read(NpgsqlDataReader reader) =>
        new(
            new AssetInfo
            {
                Id = new AssetId(reader.GetGuid(0)),
                Path = new AssetPath(reader.GetString(1)),
                ContentType = reader.GetString(3),
                Length = reader.GetInt64(4),
                Version = new AssetVersion(reader.GetString(5)),
                LastModified = reader.GetFieldValue<DateTimeOffset>(6),
            },
            reader.GetString(2)
        );

    private sealed record Row(AssetInfo Info, string BlobName);
}
