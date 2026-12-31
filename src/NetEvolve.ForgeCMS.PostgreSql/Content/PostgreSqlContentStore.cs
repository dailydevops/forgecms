namespace NetEvolve.ForgeCMS.PostgreSql.Content;

using System.Text.Json;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Content;
using Npgsql;
using NpgsqlTypes;

/// <summary>PostgreSQL implementation of <see cref="IContentStore"/> on plain Npgsql with parameterized SQL.</summary>
/// <remarks>
/// The database must be migrated first (see <see cref="Schema.PostgreSqlSchema"/>). Versions are random tokens that change on
/// every save; the compare-and-set happens in one statement. Titles are sorted by their upper-cased form in the <c>C</c>
/// collation: this matches <see cref="StringComparison.OrdinalIgnoreCase"/> for ASCII text, other scripts may differ in rare cases.
/// <see cref="ContentItem.Language"/> is derived from the path and the language list of the site configuration, as the file system store does.
/// </remarks>
public sealed class PostgreSqlContentStore : IContentStore, IContentRevisionStore
{
    private const string Columns =
        "id, collection, path, title, date, draft, sort_order, owner_id, metadata, body, version";

    private readonly NpgsqlDataSource _dataSource;
    private readonly string[] _slugCollections;
    private readonly int _maxRevisions;
    private readonly ISiteConfigurationProvider? _configuration;

    /// <summary>Initializes a new instance of the <see cref="PostgreSqlContentStore"/> class.</summary>
    /// <param name="dataSource">The migrated database.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <exception cref="ArgumentOutOfRangeException"><see cref="PostgreSqlContentOptions.MaxRevisions"/> is less than 1.</exception>
    /// <param name="configuration">The site configuration whose language list the item languages are derived from, or <see langword="null"/> for none (<see cref="ContentItem.Language"/> stays <see langword="null"/>).</param>
    public PostgreSqlContentStore(
        NpgsqlDataSource dataSource,
        PostgreSqlContentOptions? options = null,
        ISiteConfigurationProvider? configuration = null
    )
    {
        ArgumentNullException.ThrowIfNull(dataSource);

        _dataSource = dataSource;
        _slugCollections = [.. options?.SlugCollections ?? []];
        _maxRevisions = options?.MaxRevisions ?? 20;
        ArgumentOutOfRangeException.ThrowIfLessThan(_maxRevisions, 1, nameof(options));
        _configuration = configuration;
    }

    /// <inheritdoc/>
    public async ValueTask<ContentItem?> GetAsync(ContentPath path, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        using var command = _dataSource.CreateCommand($"SELECT {Columns} FROM content_item WHERE path = $1");
        _ = command.Parameters.Add(new NpgsqlParameter { Value = path.Value });
        using var reader = await command.ExecuteReaderAsync(ct).ConfigureAwait(false);
        return await reader.ReadAsync(ct).ConfigureAwait(false) ? Read(reader, _configuration) : null;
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
            items.Add(Read(reader, _configuration));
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

        var now = DateTimeOffset.UtcNow;
        var changed = false;
        using (var connection = await _dataSource.OpenConnectionAsync(ct).ConfigureAwait(false))
        using (var transaction = await connection.BeginTransactionAsync(ct).ConfigureAwait(false))
        {
            using var command = new NpgsqlCommand(sql, connection, transaction);
            var parameters = command.Parameters;
            AddItemParameters(parameters, item, version);
            if (expectedVersion is { } expected)
            {
                _ = parameters.AddWithValue("expected", expected.Value);
            }

            if (await command.ExecuteNonQueryAsync(ct).ConfigureAwait(false) > 0)
            {
                // The revision and its pruning belong to the save: one transaction, so a failure leaves neither.
                using var revision = new NpgsqlCommand(RevisionSql, connection, transaction);
                AddItemParameters(revision.Parameters, item, version);
                _ = revision.Parameters.AddWithValue("revision", Guid.NewGuid().ToString("N"));
                _ = revision.Parameters.AddWithValue("created", now);
                _ = revision.Parameters.Add(new NpgsqlParameter<string?>("author", item.LastModifiedById));
                _ = revision.Parameters.AddWithValue("max", _maxRevisions);
                _ = await revision.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
                await transaction.CommitAsync(ct).ConfigureAwait(false);
                changed = true;
            }
        }

        if (!changed)
        {
            throw await MismatchAsync(item.Path, expectedVersion is not null, ct).ConfigureAwait(false);
        }

        return item with
        {
            Language = LanguageOf(_configuration?.Current, item.Path.Value),
            Version = new ContentVersion(version),
        };
    }

    /// <inheritdoc/>
    public async ValueTask DeleteAsync(ContentPath path, ContentVersion expectedVersion, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var deleted = false;
        using (var connection = await _dataSource.OpenConnectionAsync(ct).ConfigureAwait(false))
        using (var transaction = await connection.BeginTransactionAsync(ct).ConfigureAwait(false))
        {
            using var command = new NpgsqlCommand(
                "DELETE FROM content_item WHERE path = @path AND version = @version",
                connection,
                transaction
            );
            _ = command.Parameters.AddWithValue("path", path.Value);
            _ = command.Parameters.AddWithValue("version", expectedVersion.Value);
            if (await command.ExecuteNonQueryAsync(ct).ConfigureAwait(false) > 0)
            {
                // The revisions go with the item, in the same transaction.
                using var revisions = new NpgsqlCommand(
                    "DELETE FROM content_revision WHERE path = @path",
                    connection,
                    transaction
                );
                _ = revisions.Parameters.AddWithValue("path", path.Value);
                _ = await revisions.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
                await transaction.CommitAsync(ct).ConfigureAwait(false);
                deleted = true;
            }
        }

        if (!deleted)
        {
            throw await MismatchAsync(path, true, ct).ConfigureAwait(false);
        }
    }

    private const string RevisionSql = """
        INSERT INTO content_revision (id, path, created_at, author_id, item_id, collection, title, date, draft, sort_order, owner_id, metadata, body, version)
        VALUES (@revision, @path, @created, @author, @id, @collection, @title, @date, @draft, @order, @owner, @metadata, @body, @version);
        DELETE FROM content_revision WHERE path = @path AND seq NOT IN (
            SELECT seq FROM content_revision WHERE path = @path ORDER BY created_at DESC, seq DESC LIMIT @max)
        """;

    private const string RevisionColumns =
        "item_id, collection, path, title, date, draft, sort_order, owner_id, metadata, body, version, id, created_at, author_id";

    /// <inheritdoc/>
    public async ValueTask<PagedResult<ContentRevisionSummary>> ListAsync(
        ContentPath path,
        int page,
        int pageSize,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        ArgumentOutOfRangeException.ThrowIfLessThan(page, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(pageSize, 1);

        using var batch = _dataSource.CreateBatch();
        var count = new NpgsqlBatchCommand("SELECT count(*) FROM content_revision WHERE path = @path");
        var list = new NpgsqlBatchCommand(
            "SELECT id, created_at, author_id FROM content_revision WHERE path = @path ORDER BY created_at DESC, seq DESC LIMIT @limit OFFSET @offset"
        );
        foreach (var command in new[] { count, list })
        {
            _ = command.Parameters.AddWithValue("path", path.Value);
        }

        _ = list.Parameters.AddWithValue("limit", pageSize);
        _ = list.Parameters.AddWithValue("offset", (long)(page - 1) * pageSize);
        batch.BatchCommands.Add(count);
        batch.BatchCommands.Add(list);

        using var reader = await batch.ExecuteReaderAsync(ct).ConfigureAwait(false);
        _ = await reader.ReadAsync(ct).ConfigureAwait(false);
        var total = (int)reader.GetInt64(0);
        _ = await reader.NextResultAsync(ct).ConfigureAwait(false);
        var items = new List<ContentRevisionSummary>();
        while (await reader.ReadAsync(ct).ConfigureAwait(false))
        {
            items.Add(ReadSummary(reader, path));
        }

        return new PagedResult<ContentRevisionSummary>(items, total, page, pageSize);
    }

    /// <inheritdoc/>
    public async ValueTask<ContentRevision?> GetAsync(ContentPath path, string revisionId, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(revisionId);

        using var command = _dataSource.CreateCommand(
            $"SELECT {RevisionColumns} FROM content_revision WHERE path = $1 AND id = $2"
        );
        _ = command.Parameters.Add(new NpgsqlParameter { Value = path.Value });
        _ = command.Parameters.Add(new NpgsqlParameter { Value = revisionId });
        using var reader = await command.ExecuteReaderAsync(ct).ConfigureAwait(false);
        if (!await reader.ReadAsync(ct).ConfigureAwait(false))
        {
            return null;
        }

        return ReadRevision(reader, path, _configuration);
    }

    private static ContentRevisionSummary ReadSummary(NpgsqlDataReader reader, ContentPath path) =>
        new(
            reader.GetString(0),
            path,
            reader.GetFieldValue<DateTimeOffset>(1).ToUniversalTime(),
            reader.IsDBNull(2) ? null : reader.GetString(2)
        );

    private static ContentRevision ReadRevision(
        NpgsqlDataReader reader,
        ContentPath path,
        ISiteConfigurationProvider? configuration
    )
    {
        var author = reader.IsDBNull(13) ? null : reader.GetString(13);
        return new ContentRevision(
            reader.GetString(11),
            path,
            Read(reader, configuration) with
            {
                LastModifiedById = author,
            },
            reader.GetFieldValue<DateTimeOffset>(12).ToUniversalTime(),
            author
        );
    }

    private static void AddItemParameters(NpgsqlParameterCollection parameters, ContentItem item, string version)
    {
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

    private static ContentItem Read(NpgsqlDataReader reader, ISiteConfigurationProvider? configuration) =>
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
            Language = LanguageOf(configuration?.Current, reader.GetString(2)),
            Version = new ContentVersion(reader.GetString(10)),
        };

    // The same rules as the file system store (FileLanguages.Locate): a language folder above the collection folder or a
    // language suffix before ".md" names the language, otherwise it is the default language. Only a site with several
    // languages has item languages; a path outside every collection or with conflicting folder and suffix has none.
    internal static string? LanguageOf(SiteConfiguration? configuration, string path)
    {
        if (configuration is not { IsMultilingual: true })
        {
            return null;
        }

        SiteLanguage? ByMarker(string marker) =>
            configuration.Languages.FirstOrDefault(l =>
                string.Equals(l.Prefix, marker, StringComparison.OrdinalIgnoreCase)
            );
        CollectionDefinition? Match(string p) =>
            configuration
                .Collections.Where(c => p.StartsWith(c.Folder + "/", StringComparison.Ordinal))
                .OrderByDescending(c => c.Folder.Length)
                .FirstOrDefault();

        SiteLanguage? folder = null;
        var neutral = path;
        var collection = Match(path);
        if (
            collection is null
            && path.IndexOf('/', StringComparison.Ordinal) is var slash and > 0
            && ByMarker(path[..slash]) is { } found
        )
        {
            collection = Match(path[(slash + 1)..]);
            if (collection is not null)
            {
                folder = found;
                neutral = path[(slash + 1)..];
            }
        }

        if (collection is null)
        {
            return null;
        }

        SiteLanguage? suffix = null;
        if (neutral.EndsWith(".md", StringComparison.Ordinal))
        {
            var name = neutral[(neutral.LastIndexOf('/', StringComparison.Ordinal) + 1)..^3];
            var dot = name.LastIndexOf('.', StringComparison.Ordinal);
            suffix = dot > 0 ? ByMarker(name[(dot + 1)..]) : null;
        }

        return suffix is not null && folder is not null && suffix != folder
            ? null
            : (suffix ?? folder ?? configuration.FindLanguage(configuration.Language))?.Tag;
    }

    private static Dictionary<string, object?> ReadMetadata(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.EnumerateObject().ToDictionary(p => p.Name, p => ToObject(p.Value));
    }

    internal static object? ToObject(JsonElement element) =>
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
