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

    /// <inheritdoc/>
    public string Id { get; init; } = Guid.NewGuid().ToString("N");

    /// <inheritdoc/>
    public string? CorrelationId { get; set; }

    /// <inheritdoc/>
    public string? CausationId { get; set; }

    /// <inheritdoc/>
    public DateTimeOffset? PublishedAt { get; set; }
}
