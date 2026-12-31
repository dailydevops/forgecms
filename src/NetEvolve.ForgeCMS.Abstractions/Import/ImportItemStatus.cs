namespace NetEvolve.ForgeCMS.Abstractions.Import;

/// <summary>What happened, or in a dry run would happen, to one imported item.</summary>
public enum ImportItemStatus
{
    /// <summary>The item did not exist and was, or would be, created.</summary>
    Created,

    /// <summary>The item existed and was, or would be, updated. The framework never overwrites, so its sinks do not report this value.</summary>
    Updated,

    /// <summary>The item was left as it is: it exists already, or the source holds the path twice.</summary>
    Skipped,

    /// <summary>The item could not be read from the source or written.</summary>
    Failed,
}
