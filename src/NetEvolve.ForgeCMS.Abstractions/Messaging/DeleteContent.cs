namespace NetEvolve.ForgeCMS.Abstractions.Messaging;

using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.Pulse.Extensibility;

/// <summary>Deletes a content item.</summary>
/// <param name="Path">The path of the item to delete.</param>
/// <param name="ExpectedVersion">The version the caller last saw.</param>
public sealed record DeleteContent(ContentPath Path, ContentVersion ExpectedVersion) : ICommand
{
    /// <inheritdoc/>
    public string? CorrelationId { get; set; }

    /// <inheritdoc/>
    public string? CausationId { get; set; }
}
