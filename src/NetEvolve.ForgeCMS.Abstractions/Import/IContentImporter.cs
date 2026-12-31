namespace NetEvolve.ForgeCMS.Abstractions.Import;

/// <summary>
/// Reads an external source (an uploaded file) and hands its items to <see cref="ImportRequest.Sink"/>. An importer is registered with
/// <see cref="ImportBuilderExtensions.AddImporter{TImporter}"/> and runs behind the import wizard of the admin. The source is untrusted.
/// </summary>
public interface IContentImporter
{
    /// <summary>Gets the stable identifier: lower-case letters, digits and hyphens, for example <c>jekyll-markdown</c>.</summary>
    string Id { get; }

    /// <summary>Gets the resource key of the display name. The wizard looks it up in its own resources (the built-in importers) and shows the key itself when no text is found, so another importer returns a readable name.</summary>
    string NameKey { get; }

    /// <summary>Gets the file name extensions the importer accepts, each with the leading dot and lower-case, for example <c>.zip</c>.</summary>
    IReadOnlyCollection<string> Extensions { get; }

    /// <summary>Imports the source.</summary>
    /// <param name="request">The request.</param>
    /// <param name="progress">Receives one report per item, or is <see langword="null"/>.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The report, normally <see cref="IImportSink.CreateReport"/> of the request's sink.</returns>
    ValueTask<ImportReport> ImportAsync(
        ImportRequest request,
        IProgress<ImportProgress>? progress,
        CancellationToken ct
    );
}
