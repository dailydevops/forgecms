namespace NetEvolve.ForgeCMS.Abstractions.Import;

/// <summary>What an importer is asked to import. The framework builds it; the source is untrusted.</summary>
public sealed class ImportRequest
{
    /// <summary>Gets the content of the uploaded source file. The importer must read it defensively and must not close it.</summary>
    public required Stream Source { get; init; }

    /// <summary>
    /// Gets the name of the uploaded file, for messages only. It is client input: an importer must never use it as, or to build, a file
    /// system path.
    /// </summary>
    public required string SourceName { get; init; }

    /// <summary>Gets a value indicating whether this is a dry run. The <see cref="Sink"/> already writes nothing then; the flag is informational.</summary>
    public bool DryRun { get; init; }

    /// <summary>Gets the options the operator entered (for example <c>collection</c>). Keys and values are validated by the framework.</summary>
    public IReadOnlyDictionary<string, string> Options { get; init; } = new Dictionary<string, string>();

    /// <summary>Gets the sink the importer writes to.</summary>
    public required IImportSink Sink { get; init; }
}
