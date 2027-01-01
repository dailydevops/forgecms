namespace NetEvolve.ForgeCMS.Import;

using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;
using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.ContentTypes;
using NetEvolve.ForgeCMS.Abstractions.Import;
using NetEvolve.ForgeCMS.Messaging;
using NetEvolve.ForgeCMS.Uploads;

/// <summary>Runs the registered importers with a sink that never overwrites and, in a dry run, never writes.</summary>
internal sealed partial class ImportService : IImportService
{
    internal const int MaxOptions = 20;
    internal const int MaxKeyLength = 64;
    internal const int MaxValueLength = 256;

    private readonly IContentStore _store;
    private readonly IAssetStore? _assets;
    private readonly UploadValidator _validator;
    private readonly IReadOnlyList<IContentImporter> _importers;
    private readonly IServiceProvider? _services;
    private readonly ContentCheck _check;

    public ImportService(
        IContentStore store,
        IEnumerable<IContentImporter> importers,
        UploadValidator validator,
        IAssetStore? assets = null,
        IOptions<ForgeCmsOptions>? settings = null,
        IServiceProvider? services = null,
        ContentTypeRegistry? contentTypes = null,
        ISiteConfigurationProvider? site = null
    )
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(importers);
        _store = store;
        _assets = assets;
        _services = services;
        _check = new(contentTypes, site);
        _validator = validator;
        MaxUploadBytes = settings?.Value.Import.MaxUploadBytes ?? IImportService.DefaultMaxUploadBytes;
        _importers = [.. importers];
        var duplicate = _importers.GroupBy(i => i.Id, StringComparer.Ordinal).FirstOrDefault(g => g.Count() > 1);
        if (duplicate is not null)
        {
            throw new InvalidOperationException($"The importer id '{duplicate.Key}' is registered more than once.");
        }
    }

    public long MaxUploadBytes { get; }

    public IReadOnlyList<IContentImporter> GetImporters() => _importers;

    public async ValueTask<ImportReport> RunAsync(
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
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(sourceName);
        var importer = _importers.FirstOrDefault(i => string.Equals(i.Id, importerId, StringComparison.Ordinal))
            ?? throw new ImportRejectedException(ImportRejectionReason.UnknownImporter);
        var extension = Path.GetExtension(sourceName);
        if (extension.Length == 0 || !importer.Extensions.Contains(extension, StringComparer.OrdinalIgnoreCase))
        {
            throw new ImportRejectedException(ImportRejectionReason.ExtensionNotAllowed);
        }

        options ??= new Dictionary<string, string>();
        Validate(options);
        // The service is scoped: its provider is the one of the request or circuit, so the events name its actor.
        var changes = new ChangeBatch(_services);
        IImportSink sink = dryRun
            ? new DryRunImportSink(_store, _assets, progress, _validator, _check)
            : new StoreImportSink(
                changes.Track(_store),
                _assets is null ? null : changes.Track(_assets),
                progress,
                _validator,
                _check
            );
        var request = new ImportRequest
        {
            Source = source,
            SourceName = sourceName,
            DryRun = dryRun,
            Options = options,
            Sink = sink,
        };
        _ = await changes.RunAsync(() => importer.ImportAsync(request, progress, ct), ct).ConfigureAwait(false);
        // The sink is the record of truth: an importer cannot report an item it did not hand over, or hide one it did.
        return sink.CreateReport();
    }

    private static void Validate(IReadOnlyDictionary<string, string> options)
    {
        if (options.Count > MaxOptions)
        {
            throw new ImportRejectedException(ImportRejectionReason.InvalidOptions);
        }

        foreach (var (key, value) in options)
        {
            if (
                key.Length is 0 or > MaxKeyLength
                || !KeyPattern().IsMatch(key)
                || value is null
                || value.Length > MaxValueLength
                || value.Any(char.IsControl)
            )
            {
                throw new ImportRejectedException(ImportRejectionReason.InvalidOptions);
            }
        }
    }

    [GeneratedRegex("^[A-Za-z0-9._-]+$", RegexOptions.CultureInvariant)]
    private static partial Regex KeyPattern();
}
