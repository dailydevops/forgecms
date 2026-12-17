namespace NetEvolve.ForgeCMS.Abstractions.Messaging;

using NetEvolve.Pulse.Extensibility;

/// <summary>Published when the site configuration changed.</summary>
public sealed record SiteConfigurationChanged : IEvent
{
    /// <summary>Gets the kind of change.</summary>
    public required ChangeKind Kind { get; init; }

    /// <inheritdoc/>
    public string Id { get; init; } = Guid.NewGuid().ToString("N");

    /// <inheritdoc/>
    public string? CorrelationId { get; set; }

    /// <inheritdoc/>
    public string? CausationId { get; set; }

    /// <inheritdoc/>
    public DateTimeOffset? PublishedAt { get; set; }
}
