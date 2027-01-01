namespace NetEvolve.ForgeCMS.Import;

using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Import;
using NetEvolve.ForgeCMS.Migration;
using NetEvolve.ForgeCMS.Uploads;

/// <summary>
/// The sink of the import service. It looks every item up in the store (read only), never overwrites an existing one and
/// records one <see cref="ImportItem"/> per path. A subclass decides whether a new item is written.
/// </summary>
internal abstract class ImportSink : IImportSink
{
    private readonly IProgress<ImportProgress>? _progress;
    private readonly List<ImportItem> _items = [];
    private readonly List<ImportProblem> _problems = [];
    private readonly HashSet<string> _seen = new(StringComparer.Ordinal);

    private readonly IAssetStore? _assets;
    private readonly UploadValidator _validator;
    private readonly HashSet<string> _seenAssets = new(StringComparer.Ordinal);

    private readonly ContentCheck _check;

    protected ImportSink(
        IContentStore store,
        IAssetStore? assets,
        IProgress<ImportProgress>? progress,
        UploadValidator validator,
        ContentCheck check
    )
    {
        _check = check;
        Store = store;
        _assets = assets;
        _validator = validator;
        _progress = progress;
    }

    protected IContentStore Store { get; }

    protected abstract bool DryRun { get; }

    /// <summary>Writes a new item. Called only for a path that does not exist; the dry-run sink does not override it.</summary>
    protected virtual ValueTask SaveAsync(ContentItem item, CancellationToken ct) => ValueTask.CompletedTask;

    public async ValueTask<ImportItem> WriteAsync(ContentItem item, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(item);
        ct.ThrowIfCancellationRequested();
        var path = item.Path.Value;
        ImportItem result;
        if (!_seen.Add(path))
        {
            result = Skip(path, "The source contains this path more than once; the first item is used.");
        }
        else
        {
            try
            {
                var existing = await Store.GetAsync(item.Path, ct).ConfigureAwait(false);
                if (existing is not null)
                {
                    result = Same(existing, item)
                        ? Record(path, ImportItemStatus.Skipped)
                        : Skip(path, "An item with this path exists and differs; it is not overwritten.");
                }
                else if (_check.Problem(item) is { } problem)
                {
                    result = Record(path, ImportItemStatus.Failed);
                    _problems.Add(new(ImportProblemSeverity.Error, problem, path));
                }
                else
                {
                    await SaveAsync(item, ct).ConfigureAwait(false);
                    result = Record(path, ImportItemStatus.Created);
                }
            }
            catch (ContentConflictException)
            {
                result = Skip(path, "An item with this path was created meanwhile; it is not overwritten.");
            }
            catch (Exception ex) when (ex is not OperationCanceledException and not OutOfMemoryException)
            {
                // No detail: store exceptions can carry connection data.
                result = Record(path, ImportItemStatus.Failed);
                _problems.Add(new(ImportProblemSeverity.Error, "The item could not be written.", path));
            }
        }

        _progress?.Report(new ImportProgress(_items.Count, path));
        return result;
    }

    /// <summary>Writes a new asset. Called only for a path that does not exist; the dry-run sink does not override it.</summary>
    protected virtual ValueTask SaveAssetAsync(IAssetStore assets, ImportAsset asset, CancellationToken ct) =>
        ValueTask.CompletedTask;

    public async ValueTask<ImportItem> WriteAssetAsync(ImportAsset asset, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(asset);
        ct.ThrowIfCancellationRequested();
        var path = asset.Path.Value;
        ImportItem result;
        if (_assets is null)
        {
            result = Skip(path, "No asset store is configured; the file is not imported.");
        }
        else if (!_seenAssets.Add(path))
        {
            result = Skip(path, "The source contains this file more than once; the first one is used.");
        }
        else
        {
            try
            {
                result = await _assets.GetAsync(asset.Path, ct).ConfigureAwait(false) is not null
                    ? Skip(path, "An asset with this path exists; it is not overwritten.")
                    : await CreateAssetAsync(_assets, asset, ct).ConfigureAwait(false);
            }
            catch (AssetConflictException)
            {
                result = Skip(path, "An asset with this path was created meanwhile; it is not overwritten.");
            }
            catch (UploadRejectedException ex)
            {
                // The reason is a fixed key; nothing of the file or of a scanner reaches the report.
                result = Record(path, ImportItemStatus.Failed);
                _problems.Add(
                    new(ImportProblemSeverity.Error, $"The file was refused by the upload check ({ex.Reason}).", path)
                );
            }
            catch (Exception ex) when (ex is not OperationCanceledException and not OutOfMemoryException)
            {
                // No detail: store exceptions can carry connection data.
                result = Record(path, ImportItemStatus.Failed);
                _problems.Add(new(ImportProblemSeverity.Error, "The file could not be written.", path));
            }
        }

        _progress?.Report(new ImportProgress(_items.Count, path));
        return result;
    }

    private async ValueTask<ImportItem> CreateAssetAsync(IAssetStore assets, ImportAsset asset, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        // The check of SaveAsset, in the dry run too: only the verified bytes and the type of their signature reach the store.
        var upload = await _validator.ValidateAsync(asset.Path, asset.Content, ct).ConfigureAwait(false);
        var verified = upload.OpenRead();
        await using (verified.ConfigureAwait(false))
        {
            await SaveAssetAsync(assets, asset with { Content = verified, ContentType = upload.ContentType }, ct)
                .ConfigureAwait(false);
        }

        return Record(asset.Path.Value, ImportItemStatus.Created);
    }

    public void Fail(string path, string message)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(message);
        _ = Record(path, ImportItemStatus.Failed);
        _problems.Add(new(ImportProblemSeverity.Error, message, path));
        _progress?.Report(new ImportProgress(_items.Count, path));
    }

    public void AddProblem(ImportProblem problem)
    {
        ArgumentNullException.ThrowIfNull(problem);
        _problems.Add(problem);
    }

    public ImportReport CreateReport() => new(DryRun, [.. _items], [.. _problems]);

    private ImportItem Record(string path, ImportItemStatus status)
    {
        var item = new ImportItem(path, status);
        _items.Add(item);
        return item;
    }

    private ImportItem Skip(string path, string message)
    {
        _problems.Add(new(ImportProblemSeverity.Warning, message, path));
        return Record(path, ImportItemStatus.Skipped);
    }

    // Identical means the same collection, title, body, flags, date, order and metadata; ids, versions and owners are store business.
    private static bool Same(ContentItem a, ContentItem b) =>
        a.Collection == b.Collection
        && a.Title == b.Title
        && a.Body == b.Body
        && a.Draft == b.Draft
        && a.Date == b.Date
        && a.Order == b.Order
        && ContentMigrator.Canonical(a.Metadata) == ContentMigrator.Canonical(b.Metadata);
}
