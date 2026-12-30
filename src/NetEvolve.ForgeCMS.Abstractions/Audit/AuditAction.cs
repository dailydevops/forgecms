namespace NetEvolve.ForgeCMS.Abstractions.Audit;

/// <summary>What happened to the target.</summary>
public enum AuditAction
{
    /// <summary>The target was created.</summary>
    Created,

    /// <summary>The target was updated.</summary>
    Updated,

    /// <summary>The target was deleted.</summary>
    Deleted,

    /// <summary>A migration copied content or assets between stores.</summary>
    Migrated,
}
