namespace NetEvolve.ForgeCMS.Tests.Unit.Import.MarkdownSites;

using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Import;

/// <summary>A sink that keeps every item and never writes anywhere.</summary>
internal sealed class RecordingSink : IImportSink
{
    private readonly List<ImportItem> _items = [];
    private readonly List<ImportProblem> _problems = [];

    public List<ContentItem> Written { get; } = [];

    public ValueTask<ImportItem> WriteAsync(ContentItem item, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        Written.Add(item);
        var result = new ImportItem(item.Path.Value, ImportItemStatus.Created);
        _items.Add(result);
        return ValueTask.FromResult(result);
    }

    public ValueTask<ImportItem> WriteAssetAsync(ImportAsset asset, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var result = new ImportItem(asset.Path.Value, ImportItemStatus.Created);
        _items.Add(result);
        return ValueTask.FromResult(result);
    }

    public void Fail(string path, string message)
    {
        _items.Add(new ImportItem(path, ImportItemStatus.Failed));
        _problems.Add(new ImportProblem(ImportProblemSeverity.Error, message, path));
    }

    public void AddProblem(ImportProblem problem) => _problems.Add(problem);

    public ImportReport CreateReport() => new(false, [.. _items], [.. _problems]);
}
