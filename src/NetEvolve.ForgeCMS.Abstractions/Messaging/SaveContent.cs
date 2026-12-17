namespace NetEvolve.ForgeCMS.Abstractions.Messaging;

using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.Pulse.Extensibility;

/// <summary>Saves a content item and returns the stored item.</summary>
/// <param name="Item">The item to save.</param>
/// <param name="ExpectedVersion">The version the caller last saw, or <see langword="null"/> for a new item.</param>
public sealed record SaveContent(ContentItem Item, ContentVersion? ExpectedVersion) : ICommand<ContentItem>
{
    /// <inheritdoc/>
    public string? CorrelationId { get; set; }

    /// <inheritdoc/>
    public string? CausationId { get; set; }
}
