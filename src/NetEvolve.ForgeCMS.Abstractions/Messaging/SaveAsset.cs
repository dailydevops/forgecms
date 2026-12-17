namespace NetEvolve.ForgeCMS.Abstractions.Messaging;

using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.Pulse.Extensibility;

/// <summary>Saves an asset and returns its metadata.</summary>
/// <param name="Path">The asset path.</param>
/// <param name="Content">The asset content.</param>
/// <param name="ContentType">The media type.</param>
/// <param name="ExpectedVersion">The version the caller last saw, or <see langword="null"/> for a new asset.</param>
public sealed record SaveAsset(AssetPath Path, Stream Content, string ContentType, AssetVersion? ExpectedVersion)
    : ICommand<AssetInfo>
{
    /// <inheritdoc/>
    public string? CorrelationId { get; set; }

    /// <inheritdoc/>
    public string? CausationId { get; set; }
}
