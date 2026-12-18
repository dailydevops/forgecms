namespace NetEvolve.ForgeCMS.ExternalLinks;

/// <summary>
/// The per-run request plan of the hosts: at least <c>minInterval</c> between two requests to one host, at most
/// <c>maxRequests</c> per host and run, and a host that throttles is waited for (<c>Retry-After</c> up to 60 seconds)
/// or skipped for the rest of the run.
/// </summary>
internal sealed class HostBudget(TimeProvider time, TimeSpan minInterval, int maxRequests)
{
    internal const int MaxRequestsPerHost = 50;
    internal static readonly TimeSpan MaxRetryAfter = TimeSpan.FromSeconds(60);

    private readonly Dictionary<string, Host> _hosts = new(StringComparer.Ordinal);
    private readonly Lock _gate = new();

    /// <summary>Reserves one request; waits for the slot. <see langword="false"/>: the host is used up or skipped.</summary>
    internal async ValueTask<bool> ReserveAsync(string host, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        TimeSpan wait;
        lock (_gate)
        {
            if (!_hosts.TryGetValue(host, out var state))
            {
                _hosts[host] = state = new();
            }

            if (state.Closed || state.Count >= maxRequests)
            {
                return false;
            }

            state.Count++;
            var now = time.GetUtcNow();
            var slot = state.Next > now ? state.Next : now;
            state.Next = slot + minInterval;
            wait = slot - now;
        }

        if (wait > TimeSpan.Zero)
        {
            await Task.Delay(wait, time, ct).ConfigureAwait(false);
        }

        return true;
    }

    /// <summary>A host answered <c>429</c> or <c>503</c>.</summary>
    internal void Throttled(string host, TimeSpan? retryAfter)
    {
        lock (_gate)
        {
            if (!_hosts.TryGetValue(host, out var state))
            {
                _hosts[host] = state = new();
            }

            if (retryAfter is { } delay && delay <= MaxRetryAfter)
            {
                var until = time.GetUtcNow() + (delay > TimeSpan.Zero ? delay : TimeSpan.Zero);
                state.Next = until > state.Next ? until : state.Next;
            }
            else
            {
                state.Closed = true;
            }
        }
    }

    private sealed class Host
    {
        public int Count { get; set; }

        public bool Closed { get; set; }

        public DateTimeOffset Next { get; set; }
    }
}
