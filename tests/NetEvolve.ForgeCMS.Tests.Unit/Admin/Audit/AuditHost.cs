namespace NetEvolve.ForgeCMS.Tests.Unit.Admin.Audit;

using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Audit;
using NetEvolve.ForgeCMS.Abstractions.Authorization;
using NetEvolve.ForgeCMS.Tests.Unit.Admin.Roles;

/// <summary>An audit store double that records every query and answers with a configurable page.</summary>
internal sealed class FakeAuditStore : IAuditStore
{
    public List<AuditQuery> Queries { get; } = [];

    public Func<AuditQuery, AuditPage> Respond { get; set; } = _ => new AuditPage([], false);

    public Exception? Failure { get; set; }

    public ValueTask AppendAsync(AuditEntry entry, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    public ValueTask<AuditPage> ReadAsync(AuditQuery query, CancellationToken cancellationToken)
    {
        Queries.Add(query);
        return Failure is { } failure ? throw failure : ValueTask.FromResult(Respond(query));
    }
}

/// <summary>An authorizer that fails for every question.</summary>
internal sealed class ThrowingAuthorizer : ICmsAuthorizer
{
    public ValueTask<bool> HasPermissionAsync(CmsActor actor, CmsRight permission, CancellationToken ct) =>
        throw new InvalidOperationException("authorizer-secret");
}

/// <summary>The role host with the audit store replaced by a double.</summary>
internal sealed class AuditHost : IDisposable
{
    public AuditHost(string? role = RoleHost.AdminClaim, bool throwingAuthorizer = false)
    {
        Roles = new RoleHost(role);
        _ = Roles.Context.Services.AddSingleton<IAuditStore>(Store);
        if (throwingAuthorizer)
        {
            _ = Roles.Context.Services.AddScoped<ICmsAuthorizer, ThrowingAuthorizer>();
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
