namespace NetEvolve.ForgeCMS.Tests.Integration.Assets.AzureBlob;

using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS;
using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Migration;
using NetEvolve.ForgeCMS.Assets.AzureBlob;
using NetEvolve.ForgeCMS.Tests.Integration.Audit;

/// <summary>Registration of the Azure Blob asset store through <c>AddAzureBlobAssetStore</c>.</summary>
[NotInParallel("azure-blob")]
[Timeout(300_000)]
[ClassDataSource<AzureBlobFixture>(Shared = SharedType.PerTestSession)]
public sealed class AzureBlobBuilderExtensionsTests(AzureBlobFixture fixture)
{
    private ServiceProvider Build()
    {
        _ = fixture.CreateStore(); // empty metadata table and a fresh container
        var services = new ServiceCollection();
        _ = services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build()).AddLogging();
        _ = services.AddSingleton(fixture.Database);
        _ = services.AddForgeCms().UseTempAuditDirectory().AddAzureBlobAssetStore(_ => fixture.Container);
        return services.BuildServiceProvider();
    }

    [Test]
    public async Task AddAzureBlobAssetStore_RegistersOneSingletonUnderBothTypes_AndSavesAssets(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var sp = Build();

        var store = sp.GetRequiredService<IAssetStore>();
        _ = await store.SaveAsync(
            new AssetPath("docs/a.txt"),
            new MemoryStream(Encoding.UTF8.GetBytes("hello")),
            "text/plain",
            null,
            ct
        );

        _ = await Assert.That(store).IsTypeOf<AzureBlobAssetStore>();
        _ = await Assert.That(sp.GetRequiredService<AzureBlobAssetStore>()).IsSameReferenceAs(store);
        _ = await Assert.That(await store.GetAsync(new AssetPath("docs/a.txt"), ct)).IsNotNull();
    }

    [Test]
    public async Task AddAzureBlobAssetStore_RegistersTheMigrationName_AsTheContainerSingleton(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var sp = Build();
        var registration = sp.GetServices<MigrationStoreRegistration>().Single();

        _ = await Assert.That(registration.Descriptor.Name).IsEqualTo("azureblob");
        _ = await Assert.That(registration.Descriptor.Kind).IsEqualTo(MigrationStoreKind.Assets);
        _ = await Assert.That(registration.Factory(sp)).IsSameReferenceAs(sp.GetRequiredService<AzureBlobAssetStore>());
    }
}
