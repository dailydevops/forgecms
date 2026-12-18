namespace NetEvolve.ForgeCMS.Abstractions.Messaging;

using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.Pulse.Extensibility;

/// <summary>Withdraws the own item of the actor from review (right <c>EditOwn</c>): <c>status</c> is removed and the item stays a draft. Refused as <see cref="InvalidReviewTransitionException"/> when the review step is off or the item is not in review.</summary>
/// <param name="Path">The path of the item.</param>
/// <param name="ExpectedVersion">The version the caller last saw.</param>

public sealed record WithdrawContentFromReview(ContentPath Path, ContentVersion ExpectedVersion) : ICommand<ContentItem>
{
    /// <inheritdoc/>
    public string? CorrelationId { get; set; }

    /// <inheritdoc/>
    public string? CausationId { get; set; }
}
