namespace NetEvolve.ForgeCMS.Abstractions.Audit;

/// <summary>The kind of thing a change touched.</summary>
public enum AuditTargetType
{
    /// <summary>A content item.</summary>
    Content,

    /// <summary>An asset.</summary>
    Asset,

    /// <summary>The site configuration.</summary>
    Settings,

    /// <summary>A migration run between two stores.</summary>
    Migration,
}
