namespace NetEvolve.ForgeCMS.Tests.Contracts.Assets;

using NetEvolve.Extensions.TUnit;
using NetEvolve.ForgeCMS.Abstractions.Assets;

/// <summary>
/// Runs the <see cref="IAssetStore"/> contract against <see cref="InMemoryAssetStore"/> with a path prefix and a
/// different binary media type, to prove the suite honors both overridable members.
/// </summary>
[UnitTest]
[InheritsTests]
public sealed class PrefixedInMemoryAssetStoreTests : AssetStoreContractTests
{
    /// <inheritdoc/>
    protected override string PathPrefix => "media/";

    /// <inheritdoc/>
    protected override string BinaryMediaType => "application/zip";

    /// <inheritdoc/>
    protected override IAssetStore CreateStore() => new InMemoryAssetStore();
}
