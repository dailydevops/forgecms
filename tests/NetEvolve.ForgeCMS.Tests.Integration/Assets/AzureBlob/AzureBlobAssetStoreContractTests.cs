namespace NetEvolve.ForgeCMS.Tests.Integration.Assets.AzureBlob;

using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Tests.Contracts.Assets;

/// <summary>Runs the <see cref="IAssetStore"/> contract against <c>AzureBlobAssetStore</c> on PostgreSQL and the Floci Azure emulator.</summary>
[InheritsTests]
[NotInParallel("azure-blob")]
[Timeout(300_000)]
[ClassDataSource<AzureBlobFixture>(Shared = SharedType.PerTestSession)]
public sealed class AzureBlobAssetStoreContractTests(AzureBlobFixture fixture) : AssetStoreContractTests
{
    /// <inheritdoc/>
    protected override IAssetStore CreateStore() => fixture.CreateStore();
}
