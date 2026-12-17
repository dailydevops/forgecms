namespace NetEvolve.ForgeCMS.Abstractions.Messaging;

using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.Pulse.Extensibility;

/// <summary>Deletes an asset.</summary>
/// <param name="Path">The path of the asset to delete.</param>
/// <param name="ExpectedVersion">The version the caller last saw.</param>
public sealed record DeleteAsset(AssetPath Path, AssetVersion ExpectedVersion) : ICommand
{
    /// <inheritdoc/>
    public string? CorrelationId { get; set; }

    /// <inheritdoc/>
    public string? CausationId { get; set; }
}
