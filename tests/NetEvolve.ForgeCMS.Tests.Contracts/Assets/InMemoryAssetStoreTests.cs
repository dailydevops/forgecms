namespace NetEvolve.ForgeCMS.Tests.Contracts.Assets;

using NetEvolve.Extensions.TUnit;
using NetEvolve.ForgeCMS.Abstractions.Assets;

/// <summary>Runs the <see cref="IAssetStore"/> contract against <see cref="InMemoryAssetStore"/>.</summary>
[UnitTest]
[InheritsTests]
public sealed class InMemoryAssetStoreTests : AssetStoreContractTests
{
    /// <inheritdoc/>
    protected override IAssetStore CreateStore() => new InMemoryAssetStore();
}
