namespace NetEvolve.ForgeCMS.Tests.Unit.Admin.Import;

using NetEvolve.ForgeCMS.Abstractions.Import;
using NetEvolve.ForgeCMS.Tests.Unit.Import;

/// <summary>An import service double: records every run and answers with a configurable report.</summary>
internal sealed class FakeImportService : IImportService
{
    public IReadOnlyList<IContentImporter> Importers { get; set; } = [new FakeImporter("jekyll", ".zip", ".tar")];

    public List<(
        string Id,
        int Length,
        string Name,
        IReadOnlyDictionary<string, string> Options,
        bool DryRun
    )> Calls { get; } = [];

    public Exception? Failure { get; set; }

    /// <summary>Called inside every run with the dry-run flag and the token of the run.</summary>
    public Action<bool, CancellationToken>? Before { get; set; }

    public long MaxUploadBytes { get; set; } = IImportService.DefaultMaxUploadBytes;

    public ImportReport Report { get; set; } =
        new(
            true,
            [
                new("docs/a.md", ImportItemStatus.Created),
                new("docs/b.md", ImportItemStatus.Skipped),
                new("bad.md", ImportItemStatus.Failed),
            ],
            [
                new(
                    ImportProblemSeverity.Warning,
                    "An item with this path exists and differs; it is not overwritten.",
                    "docs/b.md"
                ),
                new(ImportProblemSeverity.Error, "The front matter is not valid.", "bad.md"),
                new(ImportProblemSeverity.Info, "<script>alert(1)</script>"),
            ]
        );

    public IReadOnlyList<IContentImporter> GetImporters() => Importers;

    public ValueTask<ImportReport> RunAsync(
        string importerId,
        Stream source,
        string sourceName,
        IReadOnlyDictionary<string, string>? options,
        bool dryRun,
        IProgress<ImportProgress>? progress,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        Calls.Add((importerId, (int)source.Length, sourceName, options ?? new Dictionary<string, string>(), dryRun));
        Before?.Invoke(dryRun, ct);
        progress?.Report(new ImportProgress(1, "docs/a.md"));
        return Failure is { } failure ? throw failure : ValueTask.FromResult(Report with { DryRun = dryRun });
    }
}
