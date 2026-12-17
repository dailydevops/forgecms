namespace NetEvolve.ForgeCMS.Abstractions.Diagnostics;

/// <summary>How serious a content diagnostic is.</summary>
public enum ContentDiagnosticSeverity
{
    /// <summary>The content is served anyway, or the broken part is left out; the site keeps working. The only severity in milestone 1.</summary>
    Warning = 0,
}
