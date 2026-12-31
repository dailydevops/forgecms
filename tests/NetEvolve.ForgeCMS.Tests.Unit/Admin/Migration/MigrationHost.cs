namespace NetEvolve.ForgeCMS.Tests.Unit.Admin.Migration;

using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Audit;
using NetEvolve.ForgeCMS.Abstractions.Migration;
using NetEvolve.ForgeCMS.Tests.Unit.Admin.Roles;

/// <summary>The role host with a migration service and an audit store replaced by doubles.</summary>
internal sealed class MigrationHost : IDisposable
{
    public MigrationHost(string? role = RoleHost.AdminClaim)
    {
        Roles = new RoleHost(role);
        _ = Roles.Context.Services.AddSingleton<IMigrationService>(Service).AddSingleton<IAuditStore>(Audit);
    }

    public RoleHost Roles { get; }

    public FakeMigrationService Service { get; } = new();

    public RecordingAuditStore Audit { get; } = new();

    public void Dispose() => Roles.Dispose();
}
