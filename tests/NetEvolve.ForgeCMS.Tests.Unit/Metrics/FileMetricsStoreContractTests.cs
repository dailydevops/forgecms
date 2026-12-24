namespace NetEvolve.ForgeCMS.Tests.Unit.Metrics;

using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NetEvolve.Extensions.TUnit;
using NetEvolve.ForgeCMS.Abstractions.Metrics;
using NetEvolve.ForgeCMS.Metrics;
using NetEvolve.ForgeCMS.Tests.Contracts.Metrics;

/// <summary>Runs the <see cref="IMetricsStore"/> contract against the file store; each test gets its own directory.</summary>
[UnitTest]
[InheritsTests]
public sealed class FileMetricsStoreContractTests : MetricsStoreContractTests
{
    /// <inheritdoc/>
    protected override IMetricsStore CreateStore()
    {
        var directory = Directory.CreateTempSubdirectory("forgecms-metricsfs-contract-").FullName;
        var store = new FileMetricsStore(
            Options.Create(new ForgeCmsOptions()),
            TimeProvider.System,
            NullLogger<FileMetricsStore>.Instance
        );
        store.Initialize(directory);
        return store;
    }
}
