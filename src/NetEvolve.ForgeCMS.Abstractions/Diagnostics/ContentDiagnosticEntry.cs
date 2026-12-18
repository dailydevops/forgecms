namespace NetEvolve.ForgeCMS.Abstractions.Diagnostics;

/// <summary>One content problem. Text values are plain data, never markup; the collector limits and cleans them.</summary>
/// <param name="Severity">The severity; <see cref="ContentDiagnosticSeverity.Warning"/> for stored content; the draft check also reports <see cref="ContentDiagnosticSeverity.Error"/>.</param>
/// <param name="Code">A stable code, see <see cref="ContentDiagnosticCodes"/>.</param>
/// <param name="SourcePath">The path of the affected file or folder, relative to the content root.</param>
/// <param name="Line">The 1-based line in the file, or <see langword="null"/> when unknown.</param>
/// <param name="Column">The 1-based column in the file, or <see langword="null"/> when unknown.</param>
/// <param name="Message">A human-readable message.</param>
public sealed record ContentDiagnosticEntry(
    ContentDiagnosticSeverity Severity,
    string Code,
    string SourcePath,
    int? Line,
    int? Column,
    string Message
)
{
    private readonly ContentDiagnosticArguments _arguments = ContentDiagnosticArguments.Empty;

    /// <summary>
    /// The named values behind <see cref="Message"/> (see the table of the codes in the documentation); empty when the
    /// reporter gives none. A consumer that does not know the code, or misses an argument, shows <see cref="Message"/>.
    /// </summary>
    public ContentDiagnosticArguments Arguments
    {
        get => _arguments;
        init => _arguments = value ?? ContentDiagnosticArguments.Empty;
    }
}
