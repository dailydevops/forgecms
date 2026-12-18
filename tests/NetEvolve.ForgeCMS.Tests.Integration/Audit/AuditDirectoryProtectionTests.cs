namespace NetEvolve.ForgeCMS.Tests.Integration.Audit;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using NetEvolve.ForgeCMS.Tests.Integration.Export;

public class AuditDirectoryProtectionTests
{
    [Test]
    public async Task Export_IntoOrBelowTheAuditDirectory_IsRefused(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await ExportHost.StartStandardAsync(cancellationToken: ct);
        var audit = host.App.Services.GetRequiredService<IOptions<ForgeCmsOptions>>().Value.Audit.DataDirectory!;

        _ = await Assert
            .That(() =>
                host.ExportAsync(overwrite: true, directory: Path.Combine(audit, "site"), cancellationToken: ct)
            )
            .Throws<ArgumentException>();
        _ = await Assert
            .That(() => host.ExportAsync(overwrite: true, directory: audit, cancellationToken: ct))
            .Throws<ArgumentException>();
    }
}
