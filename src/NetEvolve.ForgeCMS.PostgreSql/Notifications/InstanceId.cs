namespace NetEvolve.ForgeCMS.PostgreSql.Notifications;

/// <summary>Identifies this process in the notifications it sends.</summary>
internal sealed class InstanceId
{
    internal Guid Value { get; } = Guid.NewGuid();
}
