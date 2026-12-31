namespace NetEvolve.ForgeCMS.Abstractions.Import;

/// <summary>How serious an <see cref="ImportProblem"/> is.</summary>
public enum ImportProblemSeverity
{
    /// <summary>A note; nothing needs to be done.</summary>
    Info,

    /// <summary>The import went on, but an item was left out or changed on the way.</summary>
    Warning,

    /// <summary>An item could not be imported.</summary>
    Error,
}
