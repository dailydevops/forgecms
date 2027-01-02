namespace NetEvolve.ForgeCMS.Audit;

using NetEvolve.ForgeCMS.Abstractions.Audit;
using NetEvolve.ForgeCMS.Abstractions.Messaging;
using NetEvolve.Pulse.Extensibility;

/// <summary>
/// Turns the change events into audit entries. An event with a subject comes from a command (source admin), one
/// without from the file system. A failing append or an event that
/// cannot form a valid entry throws; the event dispatcher logs it and the command is not affected. A replayed event is
/// not recorded: the instance that made the change has done that.
/// </summary>
internal sealed class AuditRecorder(IAuditStore store, TimeProvider time)
    : IEventHandler<ContentChanged>,
        IEventHandler<AssetChanged>,
        IEventHandler<SiteConfigurationChanged>
{
    // The settings file is the only target of a settings change; it has no id and no version in the event.
    internal const string SettingsTarget = "forgecms.yaml";

    public Task HandleAsync(ContentChanged message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        cancellationToken.ThrowIfCancellationRequested();
        if (message.IsReplayed)
        {
            return Task.CompletedTask;
        }

        return AppendAsync(
            message.SubjectId,
            message.Kind,
            AuditTargetType.Content,
            message.Path.Value,
            message.ContentId.ToString(),
            message.Version?.Value,
            cancellationToken
        );
    }

    public Task HandleAsync(AssetChanged message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        cancellationToken.ThrowIfCancellationRequested();
        if (message.IsReplayed)
        {
            return Task.CompletedTask;
        }

        return AppendAsync(
            message.SubjectId,
            message.Kind,
            AuditTargetType.Asset,
            message.Path.Value,
            message.AssetId.ToString(),
            message.Version?.Value,
            cancellationToken
        );
    }

    public Task HandleAsync(SiteConfigurationChanged message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        cancellationToken.ThrowIfCancellationRequested();
        return message.IsReplayed
            ? Task.CompletedTask
            : AppendAsync(
                message.SubjectId,
                message.Kind,
                AuditTargetType.Settings,
                SettingsTarget,
                null,
                null,
                cancellationToken
            );
    }

    private async Task AppendAsync(
        string? subjectId,
        ChangeKind kind,
        AuditTargetType targetType,
        string target,
        string? targetId,
        string? version,
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        var entry = new AuditEntry(
            Guid.NewGuid().ToString("N"),
            time.GetUtcNow(),
            subjectId,
            subjectId is null ? AuditSource.FileSystem : AuditSource.Admin,
            kind switch
            {
                ChangeKind.Created => AuditAction.Created,
                ChangeKind.Updated => AuditAction.Updated,
                ChangeKind.Deleted => AuditAction.Deleted,
                _ => throw new ArgumentOutOfRangeException(nameof(kind)),
            },
            targetType,
            target,
            targetId,
            version
        );
        await store.AppendAsync(entry, cancellationToken).ConfigureAwait(false);
    }
}
