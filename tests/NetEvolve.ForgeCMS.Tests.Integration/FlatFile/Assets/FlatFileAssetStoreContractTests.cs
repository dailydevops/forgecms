namespace NetEvolve.ForgeCMS.Tests.Integration.FlatFile.Assets;

using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Tests.Contracts.Assets;
using NetEvolve.ForgeCMS.Tests.Integration.FlatFile.Content;

/// <summary>Runs the <see cref="IAssetStore"/> contract against the flat-file store on a temporary directory.</summary>
[InheritsTests]
public sealed class FlatFileAssetStoreContractTests : AssetStoreContractTests, IDisposable
{
    private FlatFileFixture? _fixture;

    /// <inheritdoc/>
    protected override string PathPrefix => "media/";

    /// <inheritdoc/>
    protected override string BinaryMediaType => "application/zip";

    /// <inheritdoc/>
    protected override IAssetStore CreateStore()
    {
        _fixture = new FlatFileFixture();
        return _fixture.Services.GetRequiredService<IAssetStore>();
    }

    /// <inheritdoc/>
    public void Dispose() => _fixture?.Dispose();
}
