namespace NetEvolve.ForgeCMS.Assets.AzureBlob;

using Npgsql;

/// <summary>Creates the PostgreSQL table with the asset metadata of <see cref="AzureBlobAssetStore"/>.</summary>
public static class AzureBlobAssetSchema
{
    // ponytail: one idempotent script, no version table; add a migration runner when a second schema change arrives.
    private const string Create = """
        CREATE TABLE IF NOT EXISTS asset_blob (
            path          text        PRIMARY KEY,
            id            uuid        NOT NULL,
            blob_name     text        NOT NULL,
            content_type  text        NOT NULL,
            length        bigint      NOT NULL,
            version       text        NOT NULL,
            last_modified timestamptz NOT NULL
        )
        """;

    /// <summary>Creates the <c>asset_blob</c> table when it does not exist yet.</summary>
    /// <param name="dataSource">The database.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>A task that completes when the table exists.</returns>
    public static async Task EnsureAsync(NpgsqlDataSource dataSource, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(dataSource);

        var command = dataSource.CreateCommand(Create);
        await using var scope = command.ConfigureAwait(false);
        _ = await command.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
    }
}
