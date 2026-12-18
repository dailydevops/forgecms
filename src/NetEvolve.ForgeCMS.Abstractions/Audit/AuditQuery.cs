namespace NetEvolve.ForgeCMS.Abstractions.Audit;

using NetEvolve.ForgeCMS.Abstractions.Authorization;

/// <summary>Query for <see cref="IAuditStore.ReadAsync"/>. A page is always bounded.</summary>
public sealed record AuditQuery
{
    /// <summary>The largest page size.</summary>
    public const int MaxPageSize = 200;

    /// <summary>The largest number of entries a query can skip.</summary>
    public const int MaxSkip = 1_000_000;

    /// <summary>Initializes a new instance of the <see cref="AuditQuery"/> class.</summary>
    /// <param name="pageSize">The page size, from 1 to <see cref="MaxPageSize"/>.</param>
    /// <param name="skip">The number of newest entries to skip, from 0 to <see cref="MaxSkip"/>.</param>
    /// <param name="from">Only entries at or after this time, or <see langword="null"/>.</param>
    /// <param name="to">Only entries before this time, or <see langword="null"/>.</param>
    /// <param name="subjectId">Only entries of this subject, or <see langword="null"/> for all.</param>
    /// <param name="targetType">Only entries of this target type, or <see langword="null"/> for all.</param>
    /// <exception cref="ArgumentOutOfRangeException">A number is out of range, the target type is not defined, or <paramref name="to"/> is not after <paramref name="from"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="subjectId"/> is not valid.</exception>
    public AuditQuery(
        int pageSize,
        int skip = 0,
        DateTimeOffset? from = null,
        DateTimeOffset? to = null,
        string? subjectId = null,
        AuditTargetType? targetType = null
    )
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(pageSize, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(pageSize, MaxPageSize);
        ArgumentOutOfRangeException.ThrowIfNegative(skip);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(skip, MaxSkip);
        if (from is not null && to is not null && to <= from)
        {
            throw new ArgumentOutOfRangeException(nameof(to), "The end of the time range must be after its start.");
        }

        if (targetType is { } type && !Enum.IsDefined(type))
        {
            throw new ArgumentOutOfRangeException(nameof(targetType));
        }

        if (subjectId is not null && !CmsActor.IsValidSubjectId(subjectId))
        {
            throw new ArgumentException("The subject identifier is not valid.", nameof(subjectId));
        }

        PageSize = pageSize;
        Skip = skip;
        From = from?.ToUniversalTime();
        To = to?.ToUniversalTime();
        SubjectId = subjectId;
        TargetType = targetType;
    }

    /// <summary>Gets the page size.</summary>
    public int PageSize { get; }

    /// <summary>Gets the number of newest entries to skip.</summary>
    public int Skip { get; }

    /// <summary>Gets the start of the time range (inclusive), or <see langword="null"/>.</summary>
    public DateTimeOffset? From { get; }

    /// <summary>Gets the end of the time range (exclusive), or <see langword="null"/>.</summary>
    public DateTimeOffset? To { get; }

    /// <summary>Gets the subject filter, or <see langword="null"/>.</summary>
    public string? SubjectId { get; }

    /// <summary>Gets the target type filter, or <see langword="null"/>.</summary>
    public AuditTargetType? TargetType { get; }
}
