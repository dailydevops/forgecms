namespace NetEvolve.ForgeCMS.PostgreSql.Content;

using System.Text.Json;
using NetEvolve.ForgeCMS.Abstractions.Content;
using Npgsql;
using NpgsqlTypes;

/// <summary>PostgreSQL implementation of <see cref="IContentStore"/> on plain Npgsql with parameterized SQL.</summary>
/// <remarks>
/// The database must be migrated first (see <see cref="Schema.PostgreSqlSchema"/>). Versions are random tokens that change on
/// every save; the compare-and-set happens in one statement. Titles are sorted by their upper-cased form in the <c>C</c>
/// collation: this matches <see cref="StringComparison.OrdinalIgnoreCase"/> for ASCII text, other scripts may differ in rare cases.
/// <see cref="ContentItem.Language"/> is not derived: the store knows no language list.
/// </remarks>
public sealed class PostgreSqlContentStore : IContentStore
{
    private const string Columns =
        "id, collection, path, title, date, draft, sort_order, owner_id, metadata, body, version";

    private readonly NpgsqlDataSource _dataSource;
    private readonly string[] _slugCollections;

    /// <summary>Initializes a new instance of the <see cref="PostgreSqlContentStore"/> class.</summary>
    /// <param name="dataSource">The migrated database.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    public PostgreSqlContentStore(NpgsqlDataSource dataSource, PostgreSqlContentOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(dataSource);

        _dataSource = dataSource;
        _slugCollections = [.. options?.SlugCollections ?? []];
    }

    /// <inheritdoc/>
    public async ValueTask<ContentItem?> GetAsync(ContentPath path, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        using var command = _dataSource.CreateCommand($"SELECT {Columns} FROM content_item WHERE path = $1");
        _ = command.Parameters.Add(new NpgsqlParameter { Value = path.Value });
        using var reader = await command.ExecuteReaderAsync(ct).ConfigureAwait(false);
        return await reader.ReadAsync(ct).ConfigureAwait(false) ? Read(reader) : null;
    }

    /// <inheritdoc/>
    public async ValueTask<PagedResult<ContentItem>> QueryAsync(ContentQuery query, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(query);

        var column = query.Sort.Field switch
        {
            ContentSortField.Order => "sort_order",
            ContentSortField.Date => "date",
            _ => "upper(title) COLLATE \"C\"",
        };
        var direction = query.Sort.Direction == SortDirection.Descending ? "DESC" : "ASC";
        const string filter = """
            collection = @collection
            AND (@drafts OR NOT draft)
            AND (@owner::text IS NULL OR owner_id = @owner)
            AND (@folder::text IS NULL OR (
                left(name, 1) <> '_' AND right(name, 3) = '.md' AND
                CASE WHEN collection = ANY(@slugs)
                    THEN position('/' IN path) > 0 AND split_part(path, '/', 1) = @folder
                    ELSE directory = @folder
                        OR (name = 'index.md' AND position('/' IN directory) > 0
                            AND regexp_replace(directory, '/[^/]*$', '') = @folder)
                END))
            """;

        using var batch = _dataSource.CreateBatch();
        var count = new NpgsqlBatchCommand($"SELECT count(*) FROM content_item WHERE {filter}");
        var page = new NpgsqlBatchCommand(
            $"SELECT {Columns} FROM content_item WHERE {filter} ORDER BY {column} {direction} NULLS LAST, path COLLATE \"C\" ASC LIMIT @limit OFFSET @offset"
        );
        foreach (var command in new[] { count, page })
        {
            _ = command.Parameters.AddWithValue("collection", query.Collection);
            _ = command.Parameters.AddWithValue("drafts", query.IncludeDrafts);
            _ = command.Parameters.Add(new NpgsqlParameter<string?>("owner", query.OwnerId));
            _ = command.Parameters.Add(new NpgsqlParameter<string?>("folder", query.Folder?.Value));
            _ = command.Parameters.AddWithValue("slugs", _slugCollections);
        }

        _ = page.Parameters.AddWithValue("limit", query.PageSize);
        _ = page.Parameters.AddWithValue("offset", (long)(query.Page - 1) * query.PageSize);
        batch.BatchCommands.Add(count);
        batch.BatchCommands.Add(page);

        using var reader = await batch.ExecuteReaderAsync(ct).ConfigureAwait(false);
        _ = await reader.ReadAsync(ct).ConfigureAwait(false);
        var total = (int)reader.GetInt64(0);
        _ = await reader.NextResultAsync(ct).ConfigureAwait(false);
        var items = new List<ContentItem>();
        while (await reader.ReadAsync(ct).ConfigureAwait(false))
        {
            items.Add(Read(reader));
        }

        return new PagedResult<ContentItem>(items, total, query.Page, query.PageSize);
    }

    /// <inheritdoc/>
    public async ValueTask<ContentItem> SaveAsync(
        ContentItem item,
        ContentVersion? expectedVersion,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(item);

        if (item.Version != expectedVersion)
        {
            throw new ArgumentException("item.Version must equal expectedVersion.", nameof(item));
        }

        var version = Guid.NewGuid().ToString("N");
        var sql = expectedVersion is null
            ? """
                INSERT INTO content_item (id, collection, path, title, date, draft, sort_order, owner_id, metadata, body, version)
                VALUES (@id, @collection, @path, @title, @date, @draft, @order, @owner, @metadata, @body, @version)
                ON CONFLICT (path) DO NOTHING
                """
            : """
                UPDATE content_item SET id = @id, collection = @collection, title = @title, date = @date, draft = @draft,
                    sort_order = @order, owner_id = @owner, metadata = @metadata, body = @body, version = @version
                WHERE path = @path AND version = @expected
                """;

        using var command = _dataSource.CreateCommand(sql);
        var parameters = command.Parameters;
        _ = parameters.AddWithValue("id", item.Id.Value);
        _ = parameters.AddWithValue("collection", item.Collection);
        _ = parameters.AddWithValue("path", item.Path.Value);
        _ = parameters.AddWithValue("title", item.Title);
        _ = parameters.Add(
            new NpgsqlParameter<DateTimeOffset?>("date", item.Date?.ToUniversalTime())
            {
                NpgsqlDbType = NpgsqlDbType.TimestampTz,
            }
        );
        _ = parameters.AddWithValue("draft", item.Draft);
        _ = parameters.Add(new NpgsqlParameter<int?>("order", item.Order));
        _ = parameters.Add(new NpgsqlParameter<string?>("owner", item.OwnerId));
        _ = parameters.Add(
            new NpgsqlParameter("metadata", NpgsqlDbType.Jsonb) { Value = JsonSerializer.Serialize(item.Metadata) }
        );
        _ = parameters.AddWithValue("body", item.Body);
        _ = parameters.AddWithValue("version", version);
        if (expectedVersion is { } expected)
        {
            _ = parameters.AddWithValue("expected", expected.Value);
        }

        if (await command.ExecuteNonQueryAsync(ct).ConfigureAwait(false) == 0)
        {
            throw await MismatchAsync(item.Path, expectedVersion is not null, ct).ConfigureAwait(false);
        }

        return item with
        {
            Version = new ContentVersion(version),
        };
    }

    /// <inheritdoc/>
    public async ValueTask DeleteAsync(ContentPath path, ContentVersion expectedVersion, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        using var command = _dataSource.CreateCommand("DELETE FROM content_item WHERE path = $1 AND version = $2");
        _ = command.Parameters.Add(new NpgsqlParameter { Value = path.Value });
        _ = command.Parameters.Add(new NpgsqlParameter { Value = expectedVersion.Value });
        if (await command.ExecuteNonQueryAsync(ct).ConfigureAwait(false) == 0)
        {
            throw await MismatchAsync(path, true, ct).ConfigureAwait(false);
        }
    }

    // A statement that changed no row: the path exists (stale or unexpected version: conflict) or it does not.
    // An insert (no expected version) that changed no row always means the path exists.
    private async Task<Exception> MismatchAsync(ContentPath path, bool hadExpectedVersion, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (!hadExpectedVersion)
        {
            return new ContentConflictException(path);
        }

        using var command = _dataSource.CreateCommand("SELECT EXISTS (SELECT 1 FROM content_item WHERE path = $1)");
        _ = command.Parameters.Add(new NpgsqlParameter { Value = path.Value });
        var exists = (bool)(await command.ExecuteScalarAsync(ct).ConfigureAwait(false))!;
        return exists ? new ContentConflictException(path) : new ContentNotFoundException(path);
    }

    private static ContentItem Read(NpgsqlDataReader reader) =>
        new()
        {
            Id = new ContentId(reader.GetGuid(0)),
            Collection = reader.GetString(1),
            Path = new ContentPath(reader.GetString(2)),
            Title = reader.GetString(3),
            Date = reader.IsDBNull(4) ? null : reader.GetFieldValue<DateTimeOffset>(4),
            Draft = reader.GetBoolean(5),
            Order = reader.IsDBNull(6) ? null : reader.GetInt32(6),
            OwnerId = reader.IsDBNull(7) ? null : reader.GetString(7),
            Metadata = ReadMetadata(reader.GetString(8)),
            Body = reader.GetString(9),
            Version = new ContentVersion(reader.GetString(10)),
        };

    private static Dictionary<string, object?> ReadMetadata(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.EnumerateObject().ToDictionary(p => p.Name, p => ToObject(p.Value));
    }

    private static object? ToObject(JsonElement element) =>
        element.ValueKind switch
        {
            JsonValueKind.String => element.GetString(),
            JsonValueKind.Number => element.TryGetInt64(out var l) ? (object)l : element.GetDouble(),
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            JsonValueKind.Array => element.EnumerateArray().Select(ToObject).ToList(),
            JsonValueKind.Object => element.EnumerateObject().ToDictionary(p => p.Name, p => ToObject(p.Value)),
            _ => null,
        };
}
