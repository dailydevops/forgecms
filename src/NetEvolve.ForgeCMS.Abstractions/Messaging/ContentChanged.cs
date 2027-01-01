namespace NetEvolve.ForgeCMS.Abstractions.Messaging;

using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.Pulse.Extensibility;

/// <summary>Published when a ContentVersion changed.</summary>
public sealed record ContentChanged : IEvent
{
    /// <summary>Gets the identifier of the affected ContentVersion.</summary>
    public required ContentId ContentId { get; init; }

    /// <summary>Gets the path of the affected ContentVersion.</summary>
    public required ContentPath Path { get; init; }

    /// <summary>Gets the kind of change.</summary>
    public required ChangeKind Kind { get; init; }

    /// <summary>Gets the new version, or <see langword="null"/> when the ContentVersion was deleted.</summary>
    public ContentVersion? Version { get; init; }

    /// <summary>
    /// Gets the stable subject identifier of the actor who caused the change, or <see langword="null"/> when no
    /// actor is known, for example for a change found by the file watcher.
    /// </summary>
    public string? SubjectId { get; init; }

    /// <summary>
    /// Gets a value indicating whether this event repeats a change that another instance made and already recorded,
    /// or only clears caches after notifications may have been lost. Handlers react as for any change, but must not
    /// record it, for example in the audit log.
    /// </summary>
    public bool IsReplayed { get; init; }

    /// <inheritdoc/>
    public string Id { get; init; } = Guid.NewGuid().ToString("N");

    /// <inheritdoc/>
    public string? CorrelationId { get; set; }

    /// <inheritdoc/>
    public string? CausationId { get; set; }

    /// <inheritdoc/>
    public DateTimeOffset? PublishedAt { get; set; }
}
