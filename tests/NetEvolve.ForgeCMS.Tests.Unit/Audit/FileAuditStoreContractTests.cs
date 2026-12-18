namespace NetEvolve.ForgeCMS.Tests.Unit.Audit;

using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NetEvolve.Extensions.TUnit;
using NetEvolve.ForgeCMS.Abstractions.Audit;
using NetEvolve.ForgeCMS.Audit;
using NetEvolve.ForgeCMS.Tests.Contracts.Audit;

/// <summary>Runs the <see cref="IAuditStore"/> contract against the file store; each test gets its own directory.</summary>
[UnitTest]
[InheritsTests]
public sealed class FileAuditStoreContractTests : AuditStoreContractTests
{
    /// <inheritdoc/>
    protected override IAuditStore CreateStore()
    {
        var directory = Directory.CreateTempSubdirectory("forgecms-auditfs-contract-").FullName;
        var options = new ForgeCmsOptions();
        options.Audit.DataDirectory = directory;
        return new FileAuditStore(Options.Create(options), TimeProvider.System, NullLogger<FileAuditStore>.Instance);
    }
}
