namespace NetEvolve.ForgeCMS.PostgreSql.Notifications;

using System.Collections.Concurrent;

/// <summary>The ids of the events the listener replays from another instance, so the notifier does not send them back.</summary>
internal sealed class RemoteEvents
{
    private readonly ConcurrentDictionary<string, byte> _ids = new(StringComparer.Ordinal);

    internal bool Contains(string id) => _ids.ContainsKey(id);

    internal string Add()
    {
        var id = Guid.NewGuid().ToString("N");
        _ = _ids.TryAdd(id, 0);
        return id;
    }

    internal void Remove(string id) => _ = _ids.TryRemove(id, out _);
}
