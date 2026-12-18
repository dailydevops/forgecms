namespace NetEvolve.ForgeCMS.Abstractions.Messaging;

using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.Pulse.Extensibility;

/// <summary>Approves an item in review (right <c>Publish</c>) and publishes it, or schedules it with <paramref name="PublishAt"/>. Also possible with the review step off, for items that still carry <c>status: review</c>. Refused as <see cref="InvalidReviewTransitionException"/> when the item is not in review.</summary>
/// <param name="Path">The path of the item.</param>
/// <param name="ExpectedVersion">The version the caller last saw.</param>
/// <param name="PublishAt">The instant to publish, or <see langword="null"/> to publish at once. An instant that is not in the future publishes at once; an invalid value is refused with <see cref="ArgumentException"/>.</param>
public sealed record ApproveContent(
    ContentPath Path,
    ContentVersion ExpectedVersion,
    DateTimeOffset? PublishAt = null
) : ICommand<ContentItem>
{
    /// <inheritdoc/>
    public string? CorrelationId { get; set; }

    /// <inheritdoc/>
    public string? CausationId { get; set; }
}
