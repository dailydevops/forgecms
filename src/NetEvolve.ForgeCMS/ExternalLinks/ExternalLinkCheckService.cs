namespace NetEvolve.ForgeCMS.ExternalLinks;

using System.Globalization;
using System.Runtime.CompilerServices;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using NetEvolve.ForgeCMS.Abstractions.Diagnostics;

/// <summary>
/// The optional background service of the external link check. It is a regular hosted service registered by
/// <c>AddForgeExternalLinks</c>: it starts with the host and stops with it, cancelling running requests and timers.
/// Without <see cref="ExternalLinkCheckOptions.Enabled"/> it does nothing at all: it stores nothing, creates no HTTP
/// client, resolves no name, opens no socket and wakes no timer. When enabled it waits for the first handover from the
/// internal link pass, takes the external links of published content, requests each distinct link once per run (see
/// <see cref="LinkProbe"/>), keeps a bounded result cache in memory and reports the outcome as content diagnostics of
/// its own owner, at most <see cref="MaxEntries"/> of them. A handover before the start is kept for the first run, one
/// after the stop is stored and ignored. A failure is logged without any detail of the foreign answer and never stops
/// the site or the start.
/// </summary>
internal sealed partial class ExternalLinkCheckService : BackgroundService, IExternalLinkSink
{
    internal const string Owner = "core.externallinks";
    internal const int MaxEntries = 1000;
    internal const int MaxOccurrences = 50_000;
    internal const int MaxCachedLinks = 20_000;

    private readonly IContentDiagnosticsSink _sink;
    private readonly ExternalLinkCheckSettings _settings;
    private readonly TimeProvider _time;
    private readonly ILogger _logger;
    private readonly Func<LinkTransport> _transportFactory;
    private readonly Lock _gate = new();
    private readonly Dictionary<string, Result> _cache = new(StringComparer.Ordinal);
    private readonly SemaphoreSlim _handedOver = new(0);
    private ExternalLinkOccurrence[] _links = [];
    private int _started;
    private int _signalled;

    internal ExternalLinkCheckService(
        IContentDiagnosticsSink sink,
        ExternalLinkCheckOptions options,
        TimeProvider time,
        ILogger logger,
        Func<LinkTransport>? transportFactory = null
    )
    {
        _sink = sink;
        _time = time;
        _logger = logger;
        _transportFactory = transportFactory ?? (() => new LinkTransport(time));
        _settings = ExternalLinkCheckSettings.From(options, (name, used) => LogClamped(logger, name, used));
    }

    public void Update(IReadOnlyList<ExternalLinkOccurrence> links)
    {
        if (!_settings.Enabled)
        {
            return;
        }

        lock (_gate)
        {
            _links = [.. links.Take(MaxOccurrences)];
        }

        if (Interlocked.Exchange(ref _signalled, 1) == 0)
        {
            _ = _handedOver.Release();
        }
        Publish();
    }

    /// <summary>Gets the task of the loop; <see langword="null"/> until it has been started, never started while the switch is off.</summary>
    internal Task? Completion { get; private set; }

    /// <summary>Ends the loop and waits for it, without a deadline; the host uses the overload with its shutdown token.</summary>
    internal ConfiguredTaskAwaitable StopAsync() => base.StopAsync(CancellationToken.None).ConfigureAwait(false);

    /// <summary>Starts the loop once; disabled or already started, it returns at once. Never blocks and never fails.</summary>
    public override async Task StartAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (_settings.Enabled && Interlocked.Exchange(ref _started, 1) == 0)
        {
            await base.StartAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    protected override Task ExecuteAsync(CancellationToken stoppingToken)
    {
        stoppingToken.ThrowIfCancellationRequested();
        return Completion = GuardedAsync(stoppingToken);
    }

    private async Task GuardedAsync(CancellationToken stoppingToken)
    {
        stoppingToken.ThrowIfCancellationRequested();
        try
        {
            await _handedOver.WaitAsync(stoppingToken).ConfigureAwait(false);
            await LoopAsync(stoppingToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
        catch (Exception)
        {
            LogRunFailed(_logger);
        }
    }

    private async Task LoopAsync(CancellationToken stoppingToken)
    {
        stoppingToken.ThrowIfCancellationRequested();

        // The client is only created here, after the switch is on and there is something to check.
        using var transport = _transportFactory();
        while (true)
        {
            try
            {
                await RunAsync(transport, stoppingToken).ConfigureAwait(false);
            }
            catch (Exception) when (!stoppingToken.IsCancellationRequested)
            {
                LogRunFailed(_logger);
            }

            await Task.Delay(_settings.Interval, _time, stoppingToken).ConfigureAwait(false);
        }
    }

    public override void Dispose()
    {
        base.Dispose();
        _handedOver.Dispose();
    }

    /// <summary>Runs one check over the links of the last pass and publishes the result.</summary>
    internal async Task RunAsync(LinkTransport transport, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        ExternalLinkOccurrence[] links;
        lock (_gate)
        {
            links = _links;
        }

        var now = _time.GetUtcNow();
        var distinct = new Dictionary<string, Uri>(StringComparer.Ordinal);
        foreach (var link in links)
        {
            if (LinkUrlRules.TryParse(link.Url, out var uri, out var reason) && reason is null)
            {
                _ = distinct.TryAdd(LinkUrlRules.Key(uri!), uri!);
            }
        }

        List<KeyValuePair<string, Uri>> due;
        var perHost = new Dictionary<string, int>(StringComparer.Ordinal);
        lock (_gate)
        {
            // Least recently checked first; a link that was never checked comes before all others.
            due =
            [
                .. distinct
                    .OrderBy(p => _cache.TryGetValue(p.Key, out var r) ? r.CheckedAt : DateTimeOffset.MinValue)
                    .ThenBy(p => p.Key, StringComparer.Ordinal)
                    // Links beyond the budget of their host cannot be requested and must not use up the run.
                    .Where(p =>
                        IsCached(p.Key, now)
                        || (perHost[p.Value.Host] = perHost.GetValueOrDefault(p.Value.Host) + 1)
                            <= HostBudget.MaxRequestsPerHost
                    )
                    .Take(_settings.MaxLinksPerRun)
                    .Where(p => !IsCached(p.Key, now)),
            ];
        }

        var probe = new LinkProbe(
            transport,
            new HostBudget(_time, _settings.MinHostInterval, HostBudget.MaxRequestsPerHost),
            _time,
            _settings.RequestTimeout
        );
        await Parallel
            .ForEachAsync(
                due,
                new ParallelOptions { MaxDegreeOfParallelism = _settings.MaxConcurrency, CancellationToken = ct },
                async (pair, token) => Record(pair.Key, await probe.CheckAsync(pair.Value, token).ConfigureAwait(false))
            )
            .ConfigureAwait(false);
        Publish();
    }

    // Only under _gate.
    private bool IsCached(string key, DateTimeOffset now) => _cache.TryGetValue(key, out var r) && r.ExpiresAt > now;

    private void Record(string key, ProbeResult probe)
    {
        // Not checked: the previous result and check time stay, so the link comes first in a later run.
        if (probe.NotChecked)
        {
            return;
        }

        var now = _time.GetUtcNow();
        lock (_gate)
        {
            _ = _cache.TryGetValue(key, out var previous);
            var result = probe.Kind switch
            {
                ProbeKind.Ok => new Result(probe, 0, now, now + _settings.SuccessCacheDuration),
                ProbeKind.Broken or ProbeKind.Blocked => new Result(
                    probe,
                    0,
                    now,
                    now + _settings.FailureCacheDuration
                ),
                ProbeKind.Failed => new Result(
                    probe,
                    previous?.Probe.Kind == ProbeKind.Failed ? previous.Failures + 1 : 1,
                    now,
                    now + _settings.FailureCacheDuration
                ),
                // No verdict: the last known result stays, and the link is asked again in the next run.
                _ => (previous ?? new Result(probe, 0, now, now)) with { CheckedAt = now, ExpiresAt = now },
            };
            if (_cache.Count >= MaxCachedLinks && !_cache.ContainsKey(key))
            {
                // ponytail: drops the older half in one scan; an LRU structure if 20,000 distinct links ever matter.
                foreach (var old in _cache.OrderBy(p => p.Value.CheckedAt).Take(MaxCachedLinks / 2).ToList())
                {
                    _ = _cache.Remove(old.Key);
                }
            }

            _cache[key] = result;
        }
    }

    private void Publish()
    {
        try
        {
            var entries = new List<ContentDiagnosticEntry>();
            var dropped = 0;
            ExternalLinkOccurrence[] links;
            lock (_gate)
            {
                links = _links;
            }

            foreach (var link in links.OrderBy(l => l.SourcePath, StringComparer.Ordinal).ThenBy(l => l.Line))
            {
                if (!LinkUrlRules.TryParse(link.Url, out var uri, out var reason))
                {
                    continue;
                }

                Result? known = null;
                if (reason is null)
                {
                    lock (_gate)
                    {
                        known = _cache.GetValueOrDefault(LinkUrlRules.Key(uri!));
                    }
                }

                if (Describe(link, uri, reason, known) is not { } entry)
                {
                    continue;
                }

                if (entries.Count >= MaxEntries)
                {
                    dropped++;
                }
                else
                {
                    entries.Add(entry);
                }
            }

            _sink.ReplaceAll(Owner, entries, dropped);
        }
        catch (Exception)
        {
            LogRunFailed(_logger);
        }
    }

    // The message holds scheme, host and path, a fixed text and the status code; nothing else.
    private static ContentDiagnosticEntry? Describe(
        ExternalLinkOccurrence link,
        Uri? uri,
        BlockReason? reason,
        Result? known
    )
    {
        var shown = LinkUrlRules.Display(uri);
        var position = link.Line > 0 ? $" (line {link.Line} of the content)" : string.Empty;
        var (code, text, kind, extra) = (reason, known?.Probe) switch
        {
            ({ } r, _) => (
                ContentDiagnosticCodes.BlockedExternalLink,
                $"is not checked: {BlockReasonText.Of(r)}",
                "blocked",
                ("reason", BlockReasonText.KeyOf(r))
            ),
            (_, { Kind: ProbeKind.Blocked } p) => (
                ContentDiagnosticCodes.BlockedExternalLink,
                $"is not checked: {BlockReasonText.Of(p.Reason)}",
                "blocked",
                ("reason", BlockReasonText.KeyOf(p.Reason))
            ),
            (_, { Kind: ProbeKind.Broken } p) => (
                ContentDiagnosticCodes.BrokenExternalLink,
                $"answers {p.Status}",
                "broken",
                ("status", p.Status.ToString(CultureInfo.InvariantCulture))
            ),
            (_, { Kind: ProbeKind.Failed } p) when known!.Failures >= 2 => (
                ContentDiagnosticCodes.UnreachableExternalLink,
                p.Status > 0
                    ? $"was not reachable in the last checks (status {p.Status})"
                    : "was not reachable in the last checks",
                p.Status > 0 ? "status" : "plain",
                ("status", p.Status.ToString(CultureInfo.InvariantCulture))
            ),
            _ => (null, string.Empty, string.Empty, default((string, string))),
        };
        if (code is null)
        {
            return null;
        }

        var arguments = new List<(string Name, string Value)> { ("link", shown), extra };
        if (code == ContentDiagnosticCodes.UnreachableExternalLink)
        {
            arguments.Insert(0, ("kind", kind));
            if (kind == "plain")
            {
                _ = arguments.Remove(extra);
            }
        }

        if (link.Line > 0)
        {
            arguments.Add(("line", link.Line.ToString(CultureInfo.InvariantCulture)));
        }

        return new(
            ContentDiagnosticSeverity.Warning,
            code,
            link.SourcePath,
            null,
            null,
            $"External link '{shown}' {text}{position}."
        )
        {
            Arguments = ContentDiagnosticArguments.Of([.. arguments]),
        };
    }

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "The option ExternalLinkCheck.{Name} is outside its range; {Used} is used."
    )]
    private static partial void LogClamped(ILogger logger, string name, string used);

    // No exception is passed on purpose: nothing of a foreign answer may reach a log.
    [LoggerMessage(Level = LogLevel.Warning, Message = "The external link check failed; the previous results stay.")]
    private static partial void LogRunFailed(ILogger logger);

    private sealed record Result(ProbeResult Probe, int Failures, DateTimeOffset CheckedAt, DateTimeOffset ExpiresAt);
}
