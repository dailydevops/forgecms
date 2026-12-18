namespace NetEvolve.ForgeCMS.Tests.Unit.Audit;

using NetEvolve.ForgeCMS.Abstractions.Audit;

internal static class AuditSamples
{
    internal static AuditEntry Entry(
        string id,
        DateTimeOffset? at = null,
        string? subject = "user-1",
        string target = "docs/a.md"
    ) =>
        new(
            id,
            at ?? new DateTimeOffset(2031, 5, 6, 7, 8, 9, TimeSpan.Zero),
            subject,
            subject is null ? AuditSource.FileSystem : AuditSource.Admin,
            AuditAction.Updated,
            AuditTargetType.Content,
            target,
            "target-id",
            "v1"
        );
}
