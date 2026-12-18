namespace NetEvolve.ForgeCMS.Abstractions.Messaging;

using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.Pulse.Extensibility;

/// <summary>Rejects an item in review (right <c>EditAny</c>): <c>status</c> is removed and the item stays a draft. Also possible with the review step off. Refused as <see cref="InvalidReviewTransitionException"/> when the item is not in review.</summary>
/// <param name="Path">The path of the item.</param>
/// <param name="ExpectedVersion">The version the caller last saw.</param>

public sealed record RejectContent(ContentPath Path, ContentVersion ExpectedVersion) : ICommand<ContentItem>
{
    /// <inheritdoc/>
    public string? CorrelationId { get; set; }

    /// <inheritdoc/>
    public string? CausationId { get; set; }
}
