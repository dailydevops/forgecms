namespace NetEvolve.ForgeCMS.Tests.Unit.Admin.Audit;

using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Audit;
using NetEvolve.ForgeCMS.Abstractions.Authorization;
using NetEvolve.ForgeCMS.Tests.Unit.Admin.Roles;

/// <summary>The role host with the audit store replaced by a double.</summary>
internal sealed class AuditHost : IDisposable
{
    public AuditHost(string? role = RoleHost.AdminClaim, bool throwingAuthorizer = false)
    {
        Roles = new RoleHost(role);
        _ = Roles.Context.Services.AddSingleton<IAuditStore>(Store);
        if (throwingAuthorizer)
        {
            _ = Roles.Context.Services.AddScoped<ICmsAuthorizer>(_ => new ThrowingAuthorizer());
        }
    }

    public RoleHost Roles { get; }

    public FakeAuditStore Store { get; } = new();

    public void Dispose() => Roles.Dispose();

    public static AuditEntry Entry(
        string id = "e1",
        string? subject = "user-1",
        string target = "docs/a.md",
        string? targetId = "target-1",
        string? version = "v1",
        DateTimeOffset? at = null,
        AuditSource source = AuditSource.Admin,
        AuditAction action = AuditAction.Updated,
        AuditTargetType type = AuditTargetType.Content
    ) =>
        new(
            id,
            at ?? new DateTimeOffset(2031, 5, 6, 7, 8, 9, TimeSpan.Zero),
            subject,
            source,
            action,
            type,
            target,
            targetId,
            version
        );
}
