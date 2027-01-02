namespace NetEvolve.ForgeCMS.Abstractions.Messaging;

using NetEvolve.Pulse.Extensibility;

/// <summary>Published when the site configuration changed.</summary>
public sealed record SiteConfigurationChanged : IEvent
{
    /// <summary>Gets the kind of change.</summary>
    public required ChangeKind Kind { get; init; }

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
