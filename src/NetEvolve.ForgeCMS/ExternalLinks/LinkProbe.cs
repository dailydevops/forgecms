namespace NetEvolve.ForgeCMS.ExternalLinks;

using System.Net;

/// <summary>
/// Checks one link: <c>HEAD</c> first, on refusal one <c>GET</c> for one byte, redirects followed by hand (at most 5,
/// every hop through all the rules again, never from <c>https</c> to <c>http</c>, loops detected). Only the status code
/// is used; the body, the reason phrase and the headers (except <c>Location</c> and <c>Retry-After</c>) are not read.
/// Time limits: 10 seconds per hop (configurable), 20 seconds per link; waiting for a host slot does not count.
/// </summary>
internal sealed class LinkProbe(LinkTransport transport, HostBudget budget, TimeProvider time, TimeSpan hopTimeout)
{
    internal const int MaxRedirects = 5;
    internal static readonly TimeSpan LinkTimeout = TimeSpan.FromSeconds(20);

    /// <summary>Checks one link. Never throws except when <paramref name="stop"/> is cancelled.</summary>
    internal async Task<ProbeResult> CheckAsync(Uri start, CancellationToken stop)
    {
        stop.ThrowIfCancellationRequested();
        using var deadline = new Deadline(time, LinkTimeout, stop);
        var host = start.Host;
        try
        {
            var current = start;
            var seen = new HashSet<string>(StringComparer.Ordinal);
            for (var hop = 0; ; hop++)
            {
                stop.ThrowIfCancellationRequested();
                if (LinkUrlRules.Validate(current) is { } reason)
                {
                    return new(ProbeKind.Blocked, Reason: hop == 0 ? reason : BlockReason.Redirect);
                }

                if (!seen.Add(LinkUrlRules.Key(current)))
                {
                    return new(ProbeKind.Failed);
                }

                var answer = await HopAsync(current, deadline, stop).ConfigureAwait(false);
                if (answer.Next is not { } next)
                {
                    // Refused at a redirect target on another host, the link itself was requested and counts as checked.
                    return current.Host == start.Host ? answer.Result : answer.Result with { NotChecked = false };
                }

                if (hop >= MaxRedirects || IsDowngrade(current, next))
                {
                    return new(ProbeKind.Failed, answer.Result.Status);
                }

                current = next;
                host = current.Host;
            }
        }
        catch (OperationCanceledException) when (!stop.IsCancellationRequested)
        {
            return new(ProbeKind.Failed);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return ex is HttpRequestException && transport.WasRefused(host)
                ? new(ProbeKind.Blocked, Reason: BlockReason.Address)
                : new(ProbeKind.Failed);
        }
    }

    /// <summary>A redirect from <c>https</c> to <c>http</c> is never followed.</summary>
    internal static bool IsDowngrade(Uri from, Uri to) => from.Scheme == "https" && to.Scheme == "http";

    // One hop: HEAD, and when that is not a success or a followable redirect, one GET for the first byte.
    private async Task<Hop> HopAsync(Uri uri, Deadline link, CancellationToken stop)
    {
        stop.ThrowIfCancellationRequested();
        using var hop = new Deadline(time, hopTimeout, link.Token);
        var token = hop.Token;
        var answer = await SendAsync(HttpMethod.Head, uri, link, hop, stop).ConfigureAwait(false);
        if (answer.Response is { } head && !IsDone(head.Status, head.Location))
        {
            answer = await SendAsync(HttpMethod.Get, uri, link, hop, stop).ConfigureAwait(false);
        }

        token.ThrowIfCancellationRequested();
        return answer.Response is { } r ? Classify(uri, r) : new(new(ProbeKind.Inconclusive, NotChecked: true), null);
    }

    private async Task<Sent> SendAsync(HttpMethod method, Uri uri, Deadline link, Deadline hop, CancellationToken stop)
    {
        stop.ThrowIfCancellationRequested();
        link.Pause();
        hop.Pause();
        try
        {
            if (!await budget.ReserveAsync(uri.Host, stop).ConfigureAwait(false))
            {
                return default;
            }
        }
        finally
        {
            link.Resume();
            hop.Resume();
        }

        using var response = await transport.SendAsync(method, uri, hop.Token).ConfigureAwait(false);
        var status = (int)response.StatusCode;
        if (status is 429 or 503)
        {
            var after = response.Headers.RetryAfter;
            budget.Throttled(uri.Host, after?.Delta ?? (after?.Date is { } date ? date - time.GetUtcNow() : null));
        }

        var location = response.Headers.TryGetValues("Location", out var values) ? values.FirstOrDefault() : null;
        return new(new(status, location));
    }

    private static bool IsDone(int status, string? location) =>
        status is >= 200 and < 300 || status is 429 or 503 || IsRedirect(status, location);

    private static bool IsRedirect(int status, string? location) =>
        status is 301 or 302 or 303 or 307 or 308 && !string.IsNullOrWhiteSpace(location);

    private static Hop Classify(Uri uri, Response r)
    {
        if (r.Status is >= 200 and < 300)
        {
            return new(new(ProbeKind.Ok, r.Status), null);
        }

        if (IsRedirect(r.Status, r.Location))
        {
            return Uri.TryCreate(uri, r.Location!.Trim(), out var next)
                ? new(new(ProbeKind.Failed, r.Status), next)
                : new(new(ProbeKind.Blocked, Reason: BlockReason.Redirect), null);
        }

        return r.Status switch
        {
            404 or 410 => new(new(ProbeKind.Broken, r.Status), null),
            429 or 503 => new(new(ProbeKind.Inconclusive, r.Status), null),
            >= 500 => new(new(ProbeKind.Failed, r.Status), null),
            _ => new(new(ProbeKind.Inconclusive, r.Status), null),
        };
    }

    private readonly record struct Response(int Status, string? Location);

    private readonly record struct Sent(Response? Response);

    // Result of a hop: the verdict, or the next address to follow (the verdict then only carries the status for a failure).
    private readonly record struct Hop(ProbeResult Result, Uri? Next);

    /// <summary>A time limit that can be paused while the probe waits for a host slot.</summary>
    private sealed class Deadline : IDisposable
    {
        private readonly TimeProvider _time;
        private readonly CancellationTokenSource _own;
        private readonly CancellationTokenSource _linked;
        private TimeSpan _left;
        private long _since;

        internal Deadline(TimeProvider time, TimeSpan limit, CancellationToken parent)
        {
            _time = time;
            _left = limit;
            _own = new CancellationTokenSource(limit, time);
            _linked = CancellationTokenSource.CreateLinkedTokenSource(parent, _own.Token);
            _since = time.GetTimestamp();
        }

        internal CancellationToken Token => _linked.Token;

        internal void Pause()
        {
            _own.CancelAfter(Timeout.InfiniteTimeSpan);
            _left -= _time.GetElapsedTime(_since);
        }

        internal void Resume()
        {
            _since = _time.GetTimestamp();
            _own.CancelAfter(_left > TimeSpan.Zero ? _left : TimeSpan.FromMilliseconds(1));
        }

        public void Dispose()
        {
            _linked.Dispose();
            _own.Dispose();
        }
    }
}
