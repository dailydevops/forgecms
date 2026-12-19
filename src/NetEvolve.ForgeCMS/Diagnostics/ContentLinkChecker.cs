namespace NetEvolve.ForgeCMS.Diagnostics;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Diagnostics;
using NetEvolve.ForgeCMS.Abstractions.Routing;
using NetEvolve.ForgeCMS.ExternalLinks;
using NetEvolve.ForgeCMS.Routing;

/// <summary>
/// The link pass: after every index rebuild it parses the Markdown of all pages (drafts included) and reports internal
/// links and asset references (Markdown and, when the renderer outputs it, raw HTML) that resolve to neither a page nor an asset. Targets are only parsed and looked up in the
/// route index and the asset store; nothing is requested and no file is read by the pass itself. A link to a draft is
/// not broken. The input per page is bounded and the Markdown AST is walked once. A failure is logged and swallowed.
/// </summary>
internal sealed partial class ContentLinkChecker(
    IServiceScopeFactory scopes,
    IContentDiagnosticsSink sink,
    ILogger<ContentLinkChecker> logger,
    IExternalLinkSink? externalLinks = null,
    IOptions<ForgeCmsOptions>? options = null
) : IAssetUsage, IDisposable
{
    internal const string Owner = "core.links";
    internal const int MaxBodyLength = 1 << 20;
    internal const int MaxLinksPerPage = 5000;
    internal const int MaxCachedTargets = 10_000;

    internal const int MaxAssetsInUsage = 10_000;
    internal const int MaxPairsInUsage = 50_000;

    private const int QueryPageSize = 200;

    private readonly CancellationTokenSource _stop = new();
    private volatile bool _stopped;
    private int _running;
    private int _state;
    private volatile UsageMap? _usage;

    /// <summary>Gets where the link pass stands: idle, a change requested, a pass running, or both (read-only, for tests).</summary>
    internal LinkCheckState State => (LinkCheckState)Volatile.Read(ref _state);

    /// <summary>Gets the time a request waits for further requests (the three indexes report one after the other) before the pass runs.</summary>
    internal TimeSpan Debounce { get; init; } = TimeSpan.FromMilliseconds(250);

    /// <summary>Gets the most users kept per asset (the contract allows <see cref="IAssetUsage.MaxLimit"/>).</summary>
    internal int MaxUsersPerAsset { get; init; } = IAssetUsage.MaxLimit;

    /// <summary>Gets the most (asset, content) pairs kept in total.</summary>
    internal int MaxPairs { get; init; } = MaxPairsInUsage;

    /// <summary>Gets the most distinct assets kept in total.</summary>
    internal int MaxAssets { get; init; } = MaxAssetsInUsage;

    /// <summary>Asks for a pass; requests that arrive close together or while one runs are coalesced into one more pass.</summary>
    internal void Request()
    {
        Transition(s => s | (int)LinkCheckState.Requested);
        Start();
    }

    public void Dispose()
    {
        _stopped = true;
        _stop.Cancel();
        _stop.Dispose();
    }

    /// <summary>Runs one pass and replaces the link diagnostics.</summary>
    internal async Task RunAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        // One atomic step: the pending request is taken over by this pass, so no moment exists in which it is neither pending nor passing.
        Transition(s => (s & ~(int)LinkCheckState.Requested) | (int)LinkCheckState.Passing);
        try
        {
            await RunPassAsync(ct).ConfigureAwait(false);
        }
        finally
        {
            // A request that arrived during the pass stays pending, also when the pass failed or was cancelled.
            Transition(s => s & ~(int)LinkCheckState.Passing);
        }
    }

    private void Transition(Func<int, int> next)
    {
        int current;
        do
        {
            current = Volatile.Read(ref _state);
        } while (Interlocked.CompareExchange(ref _state, next(current), current) != current);
    }

    private async Task RunPassAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var scope = scopes.CreateAsyncScope();
        await using var _ = scope.ConfigureAwait(false);
        var services = scope.ServiceProvider;
        if (
            services.GetService<IContentStore>() is not { } store
            || services.GetService<IContentRouteIndex>() is not { } index
            || services.GetService<ISiteConfigurationProvider>() is not { } configuration
        )
        {
            return;
        }

        await DocumentShadows
            .ReportAsync(services.GetService<Documents.DocumentRegistry>(), index, sink, ct)
            .ConfigureAwait(false);

        var pass = new Pass(
            new LinkResolver(index, services.GetService<IAssetStore>(), services.GetService<ReservedPathPolicy>()),
            MaxUsersPerAsset,
            MaxPairs,
            MaxAssets
        );
        foreach (var collection in configuration.Current.Collections)
        {
            for (var page = 1; ; page++)
            {
                var result = await store
                    .QueryAsync(new ContentQuery(collection.Name, QueryPageSize, IncludeDrafts: true, Page: page), ct)
                    .ConfigureAwait(false);
                foreach (var item in result.Items)
                {
                    await CheckPageAsync(store, pass, item.Path, ct).ConfigureAwait(false);
                }

                if (page * QueryPageSize >= result.TotalCount)
                {
                    break;
                }
            }
        }

        // The map is swapped in only here: a pass that throws keeps the previous one.
        _usage = pass.Usage.Build();
        sink.ReplaceAll(Owner, pass.Found, pass.Dropped);
        externalLinks?.Update(pass.External);
    }

    private void Start()
    {
        if (_stopped || Interlocked.CompareExchange(ref _running, 1, 0) != 0)
        {
            return;
        }

        _ = Task.Run(LoopAsync);
    }

    private async Task LoopAsync()
    {
        try
        {
            while (State.HasFlag(LinkCheckState.Requested) && !_stopped)
            {
                try
                {
                    await Task.Delay(Debounce, _stop.Token).ConfigureAwait(false);
                    await RunAsync(_stop.Token).ConfigureAwait(false);
                }
                // After Dispose the token source is gone: asking it for the token throws, which also ends the pass.
                catch (Exception) when (_stopped)
                {
                    return;
                }
                catch (Exception ex)
                {
                    LogPassFailed(logger, ex);
                }
            }
        }
        finally
        {
            _ = Interlocked.Exchange(ref _running, 0);
        }

        // A request that came in between the last check and the release of the flag.
        if (State.HasFlag(LinkCheckState.Requested))
        {
            Start();
        }
    }

    /// <inheritdoc/>
    public ValueTask<AssetUsageResult> FindAsync(AssetPath asset, int limit, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (asset.Value is null)
        {
            throw new ArgumentException("The asset path is not initialized.", nameof(asset));
        }

        ArgumentOutOfRangeException.ThrowIfLessThan(limit, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(limit, IAssetUsage.MaxLimit);
        if (_usage is not { } map)
        {
            return ValueTask.FromResult(new AssetUsageResult([], false, AssetUsageStatus.NotReady));
        }

        var status =
            State != LinkCheckState.Idle ? AssetUsageStatus.Stale
            : map.Incomplete ? AssetUsageStatus.Incomplete
            : AssetUsageStatus.Current;
        if (!map.Users.TryGetValue(asset.Value, out var users))
        {
            return ValueTask.FromResult(new AssetUsageResult([], false, status));
        }

        var shown = users.Paths.GetRange(0, Math.Min(limit, users.Paths.Count));
        return ValueTask.FromResult(new AssetUsageResult(shown, users.Paths.Count > limit || users.More, status));
    }

    private async Task CheckPageAsync(IContentStore store, Pass pass, ContentPath path, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        try
        {
            if (await store.GetAsync(path, ct).ConfigureAwait(false) is not { } item)
            {
                return;
            }

            await DocumentLinkWalk
                .RunAsync(
                    pass.Resolver,
                    path,
                    item.Body,
                    entry => pass.Add(path.Value, entry),
                    ct,
                    disableHtml: options?.Value.DisableHtml ?? false,
                    external: item.Draft ? null : (url, line) => pass.AddExternal(path.Value, url, line),
                    used: asset => pass.Usage.Add(asset, path)
                )
                .ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // The users of this page are unknown: no asset may be reported as unused.
            pass.Usage.MarkIncomplete();
            LogPageFailed(logger, ContentDiagnosticText.Clean(path.Value), ex);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The link check failed; the previous link diagnostics stay.")]
    private static partial void LogPassFailed(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The links of '{Path}' could not be checked.")]
    private static partial void LogPageFailed(ILogger logger, string path, Exception exception);

    // Per run: the collected entries (bounded); the resolver keeps its own bounded cache of resolved targets.
    private sealed class Pass(LinkResolver resolver, int perAsset, int maxPairs, int maxAssets)
    {
        public UsageBuilder Usage { get; } = new(perAsset, maxPairs, maxAssets);

        private readonly Dictionary<string, int> _perPath = new(StringComparer.Ordinal);

        public LinkResolver Resolver { get; } = resolver;

        public List<ContentDiagnosticEntry> Found { get; } = [];

        public int Dropped { get; private set; }

        // Links of published pages for the external link check; bounded.
        public List<ExternalLinkOccurrence> External { get; } = [];

        public void AddExternal(string path, string url, int line)
        {
            if (External.Count < ExternalLinkCheckService.MaxOccurrences)
            {
                External.Add(new(path, url, line));
            }
        }

        public void Add(string path, ContentDiagnosticEntry entry)
        {
            var count = _perPath.GetValueOrDefault(path);
            if (
                count >= ContentDiagnosticsCollector.MaxPerSource
                || Found.Count >= ContentDiagnosticsCollector.MaxTotal
            )
            {
                Dropped = Dropped == int.MaxValue ? Dropped : Dropped + 1;
                return;
            }

            _perPath[path] = count + 1;
            Found.Add(entry);
        }
    }

    // The finished map of one pass: per asset the smallest paths (ordinal, at most the per-asset bound) and whether more exist.
    private sealed record UsageMap(Dictionary<string, AssetUsers> Users, bool Incomplete);

    private sealed record AssetUsers(List<ContentPath> Paths, bool More);

    private sealed class UsageBuilder(int perAsset, int maxPairs, int maxAssets)
    {
        private readonly Dictionary<string, (SortedSet<string> Paths, bool More)> _assets = new(StringComparer.Ordinal);
        private int _pairs;
        private bool _incomplete;

        public void MarkIncomplete() => _incomplete = true;

        public void Add(AssetPath asset, ContentPath user)
        {
            if (!_assets.TryGetValue(asset.Value, out var entry))
            {
                if (_assets.Count >= maxAssets)
                {
                    _incomplete = true;
                    return;
                }

                entry = (new SortedSet<string>(StringComparer.Ordinal), false);
            }

            if (entry.Paths.Contains(user.Value))
            {
                return;
            }

            if (_pairs >= maxPairs)
            {
                _incomplete = true;
                return;
            }

            _ = entry.Paths.Add(user.Value);
            _pairs++;
            if (entry.Paths.Count > perAsset)
            {
                _ = entry.Paths.Remove(entry.Paths.Max!);
                _pairs--;
                entry.More = true;
            }

            _assets[asset.Value] = entry;
        }

        public UsageMap Build() =>
            new(
                _assets.ToDictionary(
                    a => a.Key,
                    a => new AssetUsers([.. a.Value.Paths.Select(p => new ContentPath(p))], a.Value.More),
                    StringComparer.Ordinal
                ),
                _incomplete
            );
    }
}
