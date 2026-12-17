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
);
