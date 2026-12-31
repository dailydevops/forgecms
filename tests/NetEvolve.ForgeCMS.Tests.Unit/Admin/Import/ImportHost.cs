namespace NetEvolve.ForgeCMS.Tests.Unit.Admin.Import;

using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Audit;
using NetEvolve.ForgeCMS.Abstractions.Import;
using NetEvolve.ForgeCMS.Tests.Unit.Admin.Migration;
using NetEvolve.ForgeCMS.Tests.Unit.Admin.Roles;

/// <summary>The role host with an import service and an audit store replaced by doubles.</summary>
internal sealed class ImportHost : IDisposable
{
    public ImportHost(string? role = RoleHost.AdminClaim)
    {
        Roles = new RoleHost(role);
        _ = Roles.Context.Services.AddSingleton<IImportService>(Service).AddSingleton<IAuditStore>(Audit);
    }

    public RoleHost Roles { get; }

    public FakeImportService Service { get; } = new();

    public RecordingAuditStore Audit { get; } = new();

    public void Dispose() => Roles.Dispose();
}
