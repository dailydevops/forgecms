namespace NetEvolve.ForgeCMS.PostgreSql.Routing;

using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.ContentTypes;
using NetEvolve.ForgeCMS.Abstractions.Diagnostics;
using NetEvolve.ForgeCMS.Abstractions.Routing;
using NetEvolve.ForgeCMS.PostgreSql.Configuration;
using NetEvolve.ForgeCMS.PostgreSql.Content;
using Npgsql;

/// <summary>
/// Supplies the route rules with the content rows of the database, see <see cref="ContentRouteTable"/>. A reload reads
/// all rows (the body only of <c>_index.md</c>) into memory; requests never query for a route.
/// </summary>
// ponytail: every refresh reads all rows and lists all assets; load changes only if sites get large.
internal sealed partial class PostgreSqlRouteSource(
    NpgsqlDataSource dataSource,
    ISiteConfigurationProvider configuration,
    IAssetStore? assets,
    ContentTypeRegistry? contentTypes,
    IContentDiagnosticsSink? sink,
    ILogger logger
) : IDisposable
{
    private const string DiagnosticOwner = "postgresql.routes";

    // The owner of the core's entries for a failed route index refresh (RouteIndexRefresh.DiagnosticOwner in the core).
    private const string RefreshOwner = "core.refresh";

    private const int AssetPageSize = 500;

    private readonly SemaphoreSlim _gate = new(1, 1);
    private IReadOnlyList<Row> _rows = [];
    private IReadOnlyList<string> _assets = [];

    // The problems of single files of the running build; builds do not overlap.
    private readonly List<ContentDiagnosticEntry> _problems = [];

    public void Dispose() => _gate.Dispose();

    // Each call reads again after it got the gate: a read already in flight may predate the change to be seen.
    internal async ValueTask ReloadAsync(Action rebuild, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            // A host that never started (static export) has not loaded the row; a started one keeps its last valid one.
            if (configuration is PostgreSqlSiteConfigurationProvider { IsLoaded: false } provider)
            {
                await provider.LoadAsync(ct).ConfigureAwait(false);
            }

            var rows = await ReadRowsAsync(ct).ConfigureAwait(false);
            _assets = await ListAssetsAsync(ct).ConfigureAwait(false);
            _rows = rows;
            rebuild();
        }
        finally
        {
            _ = _gate.Release();
        }
    }

    internal CollectionContent Read(
        SiteConfiguration site,
        CollectionDefinition collection,
        List<ContentDiagnosticEntry>? report
    )
    {
        var languages = new ContentLanguages(site);
        // The built-in profile folder is not a configured collection.
        var collections = site.Collections.Contains(collection)
            ? site.Collections
            : site.Collections.Append(collection).ToList();
        var found = report ?? _problems;

        var documents = new Dictionary<string, RouteDocument>(StringComparer.Ordinal);
        foreach (var row in _rows)
        {
            if (languages.CollectionOf(collections, row.Path) != collection)
            {
                ReportUnknownLanguageFolder(site, languages, collection, row.Path, found);
                continue;
            }

            if (!ContentPath.TryCreate(row.Path, out _) || !row.Path.EndsWith(".md", StringComparison.Ordinal))
            {
                found.Add(
                    Warning(
                        ContentDiagnosticCodes.InvalidPath,
                        row.Path,
                        $"'{row.Path}' is not a valid content path.",
                        ContentDiagnosticArguments.Of(("file", row.Path))
                    )
                );
                continue;
            }

            if (Matches(row, collection, found))
            {
                documents[row.Path] = ToDocument(row);
            }
        }

        var pages = languages.Active
            ? languages.Pages(collection, documents.Keys, found)
            : [.. documents.Keys.Select(f => new ScannedFile(f, f, null, false))];
        var files = new List<ScannedFile>();
        foreach (var asset in _assets)
        {
            if (languages.CollectionOf(collections, asset) != collection)
            {
                continue;
            }

            var (language, neutral, ignored) = languages.Active
                ? languages.Locate(collection, asset)
                : (null, asset, false);
            if (!ignored)
            {
                var shared = asset.StartsWith(collection.Folder + "/", StringComparison.Ordinal);
                files.Add(new(asset, neutral, language, !shared));
            }
        }

        return new(collection, pages, files, documents);
    }

    internal bool Run(Func<IReadOnlyList<ContentDiagnosticEntry>> build)
    {
        try
        {
            _problems.Clear();
            IReadOnlyList<ContentDiagnosticEntry> found = [.. build(), .. _problems];
            Report(s =>
            {
                s.ReplaceAll(DiagnosticOwner, [.. found]);
                s.ReplaceAll(RefreshOwner, []);
                s.NotifyIndexRebuilt();
            });
            return true;
        }
        catch (Exception ex) when (ex is InvalidOperationException or AggregateException)
        {
            LogRebuildFailed(logger, ex);
            return false;
        }
    }

    private void Report(Action<IContentDiagnosticsSink> report)
    {
        if (sink is null)
        {
            return;
        }

        try
        {
            report(sink);
        }
        catch (Exception ex)
        {
            LogSinkFailed(logger, ex);
        }
    }

    private static void ReportUnknownLanguageFolder(
        SiteConfiguration site,
        ContentLanguages languages,
        CollectionDefinition collection,
        string path,
        List<ContentDiagnosticEntry> found
    )
    {
        var folder = path.Split('/', 2)[0];
        if (
            languages.Active
            && languages.ByMarker(folder) is null
            && ContentLanguages.IsUnknownLanguageFolder(site, folder)
            && path.StartsWith(folder + "/" + collection.Folder + "/", StringComparison.Ordinal)
        )
        {
            found.Add(
                Warning(
                    ContentDiagnosticCodes.UnknownLanguage,
                    path,
                    $"'{path}' lies in the folder '{folder}', which looks like a language but is not configured; the file is not served as a translation.",
                    ContentDiagnosticArguments.Of(("kind", "folder"), ("file", path), ("marker", folder))
                )
            );
        }
    }

    // The same rule as the file store: an item that does not match the content type of its collection is left out.
    private bool Matches(Row row, CollectionDefinition collection, List<ContentDiagnosticEntry> found)
    {
        if (contentTypes is null)
        {
            return true;
        }

        var item = new ContentItem
        {
            Id = new ContentId(row.Id),
            Collection = collection.Name,
            Path = new ContentPath(row.Path),
            Title = row.Title,
            Date = row.Date,
            Order = row.Order,
            Draft = row.Draft,
            OwnerId = row.Owner,
            Metadata = row.Metadata,
        };
        if (contentTypes.Validate(item) is not { Count: > 0 } errors)
        {
            return true;
        }

        var detail = string.Join("; ", errors.Select(e => $"{e.Field}: {e.Message}"));
        found.Add(
            Warning(
                ContentDiagnosticCodes.InvalidFrontMatter,
                row.Path,
                $"'{row.Path}' is skipped: the front matter does not match its content type ({detail})",
                ContentDiagnosticArguments.Of(("file", row.Path), ("detail", detail))
            )
        );
        return false;
    }

    private static ContentDiagnosticEntry Warning(
        string code,
        string path,
        string message,
        ContentDiagnosticArguments arguments
    ) => new(ContentDiagnosticSeverity.Warning, code, path, null, null, message) { Arguments = arguments };

    // The front matter as the file store would write and read it: the rules and the templates read these values.
    private static RouteDocument ToDocument(Row row)
    {
        var values = row
            .Metadata.Where(p => p.Key is not ("id" or "title" or "date" or "order" or "draft" or "owner"))
            .ToDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal);
        var title = row.Title.Length == 0 ? null : row.Title;
        if (title is not null)
        {
            values["title"] = title;
        }

        if (row.Date is { } date)
        {
            values["date"] = date.ToString("o", CultureInfo.InvariantCulture);
        }

        if (row.Order is { } order)
        {
            values["order"] = (long)order;
        }

        // A written "false" overrides a cascaded "draft: true", so it is written only when the item says so itself.
        if (row.Draft)
        {
            values["draft"] = true;
        }
        else if (row.Metadata.GetValueOrDefault("draft") is false)
        {
            values["draft"] = false;
        }

        if (row.Owner is not null)
        {
            values["owner"] = row.Owner;
        }

        return new(row.Id, title, row.Date, row.Order, values, row.Body);
    }

    private async Task<IReadOnlyList<Row>> ReadRowsAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var command = dataSource.CreateCommand(
            """
            SELECT id, path, title, date, draft, sort_order, owner_id, metadata,
                CASE WHEN name = '_index.md' THEN body ELSE '' END
            FROM content_item
            ORDER BY path COLLATE "C"
            """
        );
        using var reader = await command.ExecuteReaderAsync(ct).ConfigureAwait(false);
        var rows = new List<Row>();
        while (await reader.ReadAsync(ct).ConfigureAwait(false))
        {
            rows.Add(ReadRow(reader));
        }

        return rows;
    }

    private static Row ReadRow(NpgsqlDataReader reader)
    {
        using var metadata = JsonDocument.Parse(reader.GetString(7));
        return new(
            reader.GetGuid(0),
            reader.GetString(1),
            reader.GetString(2),
            reader.IsDBNull(3) ? null : reader.GetFieldValue<DateTimeOffset>(3),
            reader.GetBoolean(4),
            reader.IsDBNull(5) ? null : reader.GetInt32(5),
            reader.IsDBNull(6) ? null : reader.GetString(6),
            metadata
                .RootElement.EnumerateObject()
                .ToDictionary(p => p.Name, p => PostgreSqlContentStore.ToObject(p.Value)),
            reader.GetString(8)
        );
    }

    // Page-local files live in the asset store, below the folders of the collections.
    private async Task<IReadOnlyList<string>> ListAssetsAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (assets is null)
        {
            return [];
        }

        var folders = configuration.Current.Collections.Select(c => c.Folder).ToList();
        var paths = new List<string>();
        for (var page = 1; ; page++)
        {
            var result = await assets.ListAsync(new AssetQuery(AssetPageSize, Page: page), ct).ConfigureAwait(false);
            paths.AddRange(
                result
                    .Items.Select(a => a.Path.Value)
                    .Where(p =>
                        !p.EndsWith(".md", StringComparison.Ordinal)
                        && folders.Any(f => p.Contains(f + "/", StringComparison.Ordinal))
                    )
            );
            if (result.Items.Count < AssetPageSize)
            {
                return paths;
            }
        }
    }

    private sealed record Row(
        Guid Id,
        string Path,
        string Title,
        DateTimeOffset? Date,
        bool Draft,
        int? Order,
        string? Owner,
        Dictionary<string, object?> Metadata,
        string Body
    );

    [LoggerMessage(Level = LogLevel.Error, Message = "Rebuilding the route index failed, keeping the old index.")]
    private static partial void LogRebuildFailed(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The diagnostics sink failed; the report is skipped.")]
    private static partial void LogSinkFailed(ILogger logger, Exception exception);
}
