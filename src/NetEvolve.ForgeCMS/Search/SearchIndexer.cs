namespace NetEvolve.ForgeCMS.Search;

using System.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Diagnostics;
using NetEvolve.ForgeCMS.Abstractions.Routing;
using NetEvolve.ForgeCMS.Abstractions.Search;
using NetEvolve.ForgeCMS.Documents;

/// <summary>
/// Fills the <see cref="ISearchIndex"/> in the background; the host start never waits for it. One worker loop does all
/// the work: the first complete build, a rebuild after a configuration change (which cancels a running build) and the
/// per-item updates after <c>ContentChanged</c> events, which are queued while a build runs and applied after it. A failed
/// build keeps the old state of the index, is logged as an error and is repeated after 30 seconds, later every 5 minutes
/// (on the host <see cref="TimeProvider"/>); the site never stops because of it. Stopping the host is not an error.
/// Problems of single items are diagnostics (owner <see cref="DiagnosticOwner"/>), never failures; nothing logged or
/// reported contains search text. One file can change the visibility of others (a section cascade, a contested address),
/// so every update also re-evaluates the items that entered or left the public listing of the route index.
/// </summary>
internal sealed partial class SearchIndexer(
    IServiceScopeFactory scopes,
    ISearchIndex index,
    TimeProvider time,
    IEnumerable<ISearchIndexObserver> observers,
    ILogger<SearchIndexer> logger
) : BackgroundService
{
    internal const string DiagnosticOwner = "core.search";
    internal static readonly TimeSpan FirstRetryDelay = TimeSpan.FromSeconds(30);
    internal static readonly TimeSpan LaterRetryDelay = TimeSpan.FromMinutes(5);

    // More distinct changed paths than this are not tracked one by one: the whole index is rebuilt instead.
    private const int MaxPendingPaths = 1000;
    private const int MaxReportedDrops = 100;

    private readonly Lock _gate = new();
    private readonly SemaphoreSlim _wake = new(0);
    private readonly HashSet<string> _pending = new(StringComparer.Ordinal);
    private readonly HashSet<string> _indexed = new(StringComparer.Ordinal);

    // The public listing the index was last brought up to date with; only the worker loop touches it.
    private HashSet<string> _listed = new(StringComparer.Ordinal);
    private bool _rebuild = true;
    private CancellationTokenSource? _build;

    /// <summary>Queues the update of one item. Never blocks.</summary>
    internal void ContentChanged(ContentPath path)
    {
        lock (_gate)
        {
            if (!_rebuild)
            {
                _ = _pending.Add(path.Value);
                if (_pending.Count > MaxPendingPaths)
                {
                    _pending.Clear();
                    _rebuild = true;
                }
            }
        }

        Wake();
    }

    /// <summary>Asks for a complete rebuild and cancels the build that runs. Never blocks.</summary>
    internal void ConfigurationChanged()
    {
        lock (_gate)
        {
            _rebuild = true;
            _pending.Clear();
            _build?.Cancel();
        }

        Wake();
    }

    public override void Dispose()
    {
        _build?.Dispose();
        _wake.Dispose();
        base.Dispose();
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        stoppingToken.ThrowIfCancellationRequested();
        var failures = 0;
        Wake();
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await _wake.WaitAsync(stoppingToken).ConfigureAwait(false);
                while (await RunOnceAsync(stoppingToken).ConfigureAwait(false))
                {
                    failures = 0;
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (OperationCanceledException)
            {
                // A configuration change cancelled the build; the loop starts the next one at once.
                Wake();
            }
            catch (Exception ex)
            {
                var delay = failures++ == 0 ? FirstRetryDelay : LaterRetryDelay;
                LogFailed(logger, ex, delay.TotalSeconds);
                lock (_gate)
                {
                    _rebuild = true;
                }

                try
                {
                    await Task.Delay(delay, time, stoppingToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    return;
                }

                Wake();
            }
        }
    }

    private void Wake()
    {
        try
        {
            _ = _wake.Release();
        }
        catch (ObjectDisposedException)
        {
            // The service is gone; nothing to wake.
        }
    }

    // One step of work. Returns false when there was nothing to do.
    private async Task<bool> RunOnceAsync(CancellationToken stop)
    {
        stop.ThrowIfCancellationRequested();
        string[] paths;
        CancellationTokenSource? build = null;
        lock (_gate)
        {
            if (_rebuild)
            {
                // Changes up to now are covered by the build; those that arrive during it are applied after it.
                _rebuild = false;
                _pending.Clear();
                build = CancellationTokenSource.CreateLinkedTokenSource(stop);
                _build = build;
                paths = [];
            }
            else
            {
                paths = [.. _pending];
                _pending.Clear();
            }
        }

        if (build is null && paths.Length == 0)
        {
            return false;
        }

        var scope = scopes.CreateAsyncScope();
        await using var _ = scope.ConfigureAwait(false);
        var services = scope.ServiceProvider;
        if (
            services.GetService<IContentRouteIndex>() is not { } routes
            || services.GetService<IContentStore>() is not { } store
            || services.GetService<ISiteConfigurationProvider>() is not { } configuration
        )
        {
            Release(build);
            return false;
        }

        var sink = services.GetService<IContentDiagnosticsSink>();
        if (build is not null)
        {
            var started = time.GetTimestamp();
            var count = 0;
            try
            {
                count = await BuildAsync(configuration.Current, routes, store, sink, build.Token).ConfigureAwait(false);
                await ReportShadowsAsync(services, routes, sink, build.Token).ConfigureAwait(false);
                Notify(o => o.BuildFinished(count, time.GetElapsedTime(started), true));
            }
            catch (Exception ex)
            {
                // A cancelled build (shutdown, configuration change) is not a failed one and is not reported.
                if (ex is not OperationCanceledException)
                {
                    Notify(o => o.BuildFinished(count, time.GetElapsedTime(started), false));
                }

                lock (_gate)
                {
                    // Not for a configuration change: the rebuild it asked for is already set.
                    _rebuild = true;
                }

                throw;
            }
            finally
            {
                Release(build);
            }

            return true;
        }

        var site = configuration.Current;
        var start = await SearchDocumentFactory.StartPageAsync(routes, stop).ConfigureAwait(false);
        // The changed paths, and what entered or left the listing because of them.
        var listed = await ListAsync(site, routes, start, stop).ConfigureAwait(false);
        var affected = listed.Select(p => p.Value).ToHashSet(StringComparer.Ordinal);
        var current = new HashSet<string>(affected, StringComparer.Ordinal);
        affected.SymmetricExceptWith(_listed);
        affected.UnionWith(paths);
        foreach (var path in affected)
        {
            await ApplyAsync(site, routes, store, sink, new ContentPath(path), start, stop).ConfigureAwait(false);
        }

        _listed = current;

        await ReportShadowsAsync(services, routes, sink, stop).ConfigureAwait(false);
        Notify(o => o.ItemsApplied(affected.Count));
        return true;
    }

    // Content may have moved onto the address of the search page; a failure here never fails the build or the update.
    private async Task ReportShadowsAsync(
        IServiceProvider services,
        IContentRouteIndex routes,
        IContentDiagnosticsSink? sink,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        if (sink is null || services.GetService<SearchSettings>() is not { } settings)
        {
            return;
        }

        try
        {
            await SearchShadows
                .ReportAsync(settings, services.GetService<DocumentRegistry>(), routes, sink, ct)
                .ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogReportFailed(logger, ex);
        }
    }

    private void Release(CancellationTokenSource? build)
    {
        if (build is null)
        {
            return;
        }

        lock (_gate)
        {
            _build = null;
        }

        build.Dispose();
    }

    private void Notify(Action<ISearchIndexObserver> call)
    {
        foreach (var observer in observers)
        {
            try
            {
                call(observer);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                LogObserverFailed(logger, ex);
            }
        }
    }

    private async Task<int> BuildAsync(
        SiteConfiguration site,
        IContentRouteIndex routes,
        IContentStore store,
        IContentDiagnosticsSink? sink,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        var start = await SearchDocumentFactory.StartPageAsync(routes, ct).ConfigureAwait(false);
        var paths = await ListAsync(site, routes, start, ct).ConfigureAwait(false);

        var documents = new List<SearchDocument>();
        var entries = new List<ContentDiagnosticEntry>();
        var dropped = 0;
        foreach (var path in paths)
        {
            ct.ThrowIfCancellationRequested();
            if (documents.Count >= SearchLimits.MaxDocuments)
            {
                if (entries.Count < MaxReportedDrops)
                {
                    entries.Add(SearchDocumentFactory.DocumentLimit(path));
                }
                else
                {
                    dropped++;
                }

                continue;
            }

            var result = await SearchDocumentFactory
                .CreateAsync(site, routes, store, path, start, ct)
                .ConfigureAwait(false);
            if (result.Document is { } document)
            {
                documents.Add(document);
            }

            entries.AddRange(result.Entries);
        }

        await index.ReplaceAllAsync(documents, ct).ConfigureAwait(false);
        _indexed.Clear();
        _indexed.UnionWith(documents.Select(d => d.Path.Value));
        _listed = paths.Select(p => p.Value).ToHashSet(StringComparer.Ordinal);
        Report(sink, () => sink!.ReplaceAll(DiagnosticOwner, entries, dropped));
        return documents.Count;
    }

    // The start page and the listed items of every collection: all that can be searchable.
    // ponytail: pages through every listing after each batch of changes; ask the route index for the affected paths if
    // that ever shows on a large site.
    private static async Task<List<ContentPath>> ListAsync(
        SiteConfiguration site,
        IContentRouteIndex routes,
        ContentPath? start,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        var paths = new List<ContentPath>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        if (start is { } startPath && seen.Add(startPath.Value))
        {
            paths.Add(startPath);
        }

        foreach (var collection in site.Collections)
        {
            for (var page = 1; ; page++)
            {
                ct.ThrowIfCancellationRequested();
                var listed = await routes
                    .GetListedItemsAsync(collection.Name, null, null, page, CollectionDefinition.MaxPageSize, ct)
                    .ConfigureAwait(false);
                paths.AddRange(listed.Paths.Where(p => seen.Add(p.Value)));
                if (listed.Paths.Count == 0 || page * CollectionDefinition.MaxPageSize >= listed.TotalCount)
                {
                    break;
                }
            }
        }

        return paths;
    }

    private async Task ApplyAsync(
        SiteConfiguration site,
        IContentRouteIndex routes,
        IContentStore store,
        IContentDiagnosticsSink? sink,
        ContentPath path,
        ContentPath? start,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        var result = await SearchDocumentFactory
            .CreateAsync(site, routes, store, path, start, ct)
            .ConfigureAwait(false);
        List<ContentDiagnosticEntry> entries = [.. result.Entries];
        if (result.Document is { } document)
        {
            if (!_indexed.Contains(path.Value) && _indexed.Count >= SearchLimits.MaxDocuments)
            {
                entries = [SearchDocumentFactory.DocumentLimit(path)];
            }
            else
            {
                await index.UpsertAsync(document, ct).ConfigureAwait(false);
                _ = _indexed.Add(path.Value);
            }
        }
        else
        {
            // Also for an item that cannot be indexed now: its old text must not stay searchable.
            await index.RemoveAsync(path, ct).ConfigureAwait(false);
            _ = _indexed.Remove(path.Value);
        }

        // Replaces the entries of this file; none clears them.
        Report(sink, () => sink!.ReplaceForSource(DiagnosticOwner, path.Value, entries));
    }

    private void Report(IContentDiagnosticsSink? sink, Action report)
    {
        if (sink is null)
        {
            return;
        }

        try
        {
            report();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogReportFailed(logger, ex);
        }
    }

    [LoggerMessage(
        Level = LogLevel.Error,
        Message = "Building the search index failed; the old state is kept. Trying again in {Seconds} seconds."
    )]
    private static partial void LogFailed(ILogger logger, Exception exception, double seconds);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Reporting a search index diagnostic failed.")]
    private static partial void LogReportFailed(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "A search index observer failed.")]
    private static partial void LogObserverFailed(ILogger logger, Exception exception);
}
