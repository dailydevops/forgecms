namespace NetEvolve.ForgeCMS.Variants;

using NetEvolve.ForgeCMS.Abstractions.Assets;

/// <summary>Lists the derived assets (image variants) of an original asset.</summary>
public interface IVariantCatalog
{
    /// <summary>Lists the variants stored for an original, ordered by path. Crop data is not a variant and is not listed.</summary>
    /// <param name="original">The path of the original asset.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The variants; empty when there are none.</returns>
    ValueTask<IReadOnlyList<AssetInfo>> ListAsync(AssetPath original, CancellationToken cancellationToken = default);
}
