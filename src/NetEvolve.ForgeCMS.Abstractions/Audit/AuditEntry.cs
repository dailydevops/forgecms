namespace NetEvolve.ForgeCMS.Abstractions.Audit;

using NetEvolve.ForgeCMS.Abstractions.Authorization;

/// <summary>
/// One recorded change. The entry holds technical identifiers only: no IP address, no user agent, no name, no
/// e-mail address and no content. The subject identifier is a pseudonymous personal data item.
/// Every text is validated by the constructor and refused when it is too long or contains control or line separator characters.
/// </summary>
public sealed record AuditEntry
{
    /// <summary>The longest entry id in characters.</summary>
    public const int MaxIdLength = 64;

    /// <summary>The longest target in characters.</summary>
    public const int MaxTargetLength = 1024;

    /// <summary>The longest target id in characters.</summary>
    public const int MaxTargetIdLength = 128;

    /// <summary>The longest version in characters.</summary>
    public const int MaxVersionLength = 256;

    /// <summary>Initializes a new instance of the <see cref="AuditEntry"/> class.</summary>
    /// <param name="id">The unique entry id.</param>
    /// <param name="timestamp">The time of the change; converted to UTC.</param>
    /// <param name="subjectId">The stable subject identifier (<see cref="CmsActor.IsValidSubjectId"/>), or <see langword="null"/> when no actor is known.</param>
    /// <param name="source">Where the change came from.</param>
    /// <param name="action">What happened.</param>
    /// <param name="targetType">The kind of the target.</param>
    /// <param name="target">The path of the target, for example a content path.</param>
    /// <param name="targetId">The identifier of the target, or <see langword="null"/> when it has none.</param>
    /// <param name="version">The new version, or <see langword="null"/> when there is none (a deletion, a settings change).</param>
    /// <exception cref="ArgumentException">A text is empty, too long, contains control or line separator characters, or the subject is not valid.</exception>
    /// <exception cref="ArgumentOutOfRangeException">An enumeration value is not defined.</exception>
    public AuditEntry(
        string id,
        DateTimeOffset timestamp,
        string? subjectId,
        AuditSource source,
        AuditAction action,
        AuditTargetType targetType,
        string target,
        string? targetId,
        string? version
    )
    {
        Id = AuditText.Require(id, MaxIdLength, nameof(id));
        Timestamp = timestamp.ToUniversalTime();
        if (subjectId is not null && !CmsActor.IsValidSubjectId(subjectId))
        {
            throw new ArgumentException("The subject identifier is not valid.", nameof(subjectId));
        }

        SubjectId = subjectId;
        Source = Defined(source, nameof(source));
        Action = Defined(action, nameof(action));
        TargetType = Defined(targetType, nameof(targetType));
        Target = AuditText.Require(target, MaxTargetLength, nameof(target));
        TargetId = AuditText.Optional(targetId, MaxTargetIdLength, nameof(targetId));
        Version = AuditText.Optional(version, MaxVersionLength, nameof(version));
    }

    /// <summary>Gets the unique entry id.</summary>
    public string Id { get; }

    /// <summary>Gets the time of the change in UTC.</summary>
    public DateTimeOffset Timestamp { get; }

    /// <summary>Gets the stable subject identifier, or <see langword="null"/> when no actor is known.</summary>
    public string? SubjectId { get; }

    /// <summary>Gets where the change came from.</summary>
    public AuditSource Source { get; }

    /// <summary>Gets what happened.</summary>
    public AuditAction Action { get; }

    /// <summary>Gets the kind of the target.</summary>
    public AuditTargetType TargetType { get; }

    /// <summary>Gets the path of the target.</summary>
    public string Target { get; }

    /// <summary>Gets the identifier of the target, or <see langword="null"/>.</summary>
    public string? TargetId { get; }

    /// <summary>Gets the new version, or <see langword="null"/>.</summary>
    public string? Version { get; }

    private static T Defined<T>(T value, string name)
        where T : struct, Enum => Enum.IsDefined(value) ? value : throw new ArgumentOutOfRangeException(name);
}
