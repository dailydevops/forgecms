namespace NetEvolve.ForgeCMS.Abstractions.Diagnostics;

/// <summary>How serious a content diagnostic is.</summary>
public enum ContentDiagnosticSeverity
{
    /// <summary>The content is served anyway, or the broken part is left out; the site keeps working. Every diagnostic of the stores and the core uses it.</summary>
    Warning = 0,

    /// <summary>The content is wrong and should not be saved as it is. Only the draft check (<see cref="IContentDraftCheck"/>) reports it; stored content never produces it.</summary>
    Error = 1,
}
