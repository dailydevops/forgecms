namespace NetEvolve.ForgeCMS.Abstractions.Messaging;

using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.Pulse.Extensibility;

/// <summary>Submits the own draft of the actor for review (right <c>EditOwn</c>): the item gets <c>status: review</c> and stays a draft. Refused as <see cref="InvalidReviewTransitionException"/> when the review step is off, or the item is not a draft or already in review.</summary>
/// <param name="Path">The path of the item.</param>
/// <param name="ExpectedVersion">The version the caller last saw.</param>

public sealed record SubmitContentForReview(ContentPath Path, ContentVersion ExpectedVersion) : ICommand<ContentItem>
{
    /// <inheritdoc/>
    public string? CorrelationId { get; set; }

    /// <inheritdoc/>
    public string? CausationId { get; set; }
}
