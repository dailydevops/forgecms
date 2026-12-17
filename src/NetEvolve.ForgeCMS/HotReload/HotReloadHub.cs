namespace NetEvolve.ForgeCMS.HotReload;

/// <summary>
/// Holds the open reload connections (Development only) and tells all of them to reload. Each connection has its own
/// bounded channel that drops on full, so a slow or dead client blocks neither the other clients nor the publisher.
/// </summary>
internal sealed class HotReloadHub : IDisposable
{
    /// <summary>The largest number of connections held at the same time.</summary>
    internal const int MaxConnections = 16;

    private readonly Lock _gate = new();
    private readonly HashSet<HotReloadConnection> _connections = [];
    private bool _disposed;

    internal int ConnectionCount
    {
        get
        {
            lock (_gate)
            {
                return _connections.Count;
            }
        }
    }

    /// <summary>Adds a connection, or returns <see langword="null"/> when the limit is reached or the hub is disposed.</summary>
    internal HotReloadConnection? TryJoin()
    {
        lock (_gate)
        {
            if (_disposed || _connections.Count >= MaxConnections)
            {
                return null;
            }

            var connection = new HotReloadConnection(this);
            _ = _connections.Add(connection);
            return connection;
        }
    }

    internal void Leave(HotReloadConnection connection)
    {
        lock (_gate)
        {
            _ = _connections.Remove(connection);
        }
    }

    /// <summary>Tells every connection to reload; never blocks and never throws.</summary>
    internal void Broadcast()
    {
        lock (_gate)
        {
            foreach (var connection in _connections)
            {
                connection.Notify();
            }
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _disposed = true;
            foreach (var connection in _connections)
            {
                connection.Complete();
            }
        }
    }
}
