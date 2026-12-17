namespace NetEvolve.ForgeCMS.Diagnostics;

using Markdig;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Diagnostics;
using NetEvolve.ForgeCMS.Abstractions.Routing;
using NetEvolve.ForgeCMS.Routing;

/// <summary>
/// The link pass: after every index rebuild it parses the Markdown of all pages (drafts included) and reports internal
/// links and asset references that resolve to neither a page nor an asset. Targets are only parsed and looked up in the
/// route index and the asset store; nothing is requested and no file is read by the pass itself. A link to a draft is
/// not broken. The input per page is bounded and the Markdown AST is walked once. A failure is logged and swallowed.
/// </summary>
internal sealed partial class ContentLinkChecker(
    IServiceScopeFactory scopes,
    IContentDiagnosticsSink sink,
    ILogger<ContentLinkChecker> logger
) : IDisposable
{
    internal const string Owner = "core.links";
    internal const int MaxBodyLength = 1 << 20;
    internal const int MaxLinksPerPage = 5000;
    internal const int MaxCachedTargets = 10_000;

    private const int QueryPageSize = 200;
    private const string MediaPrefix = "/media/";
    private static readonly MarkdownPipeline Pipeline = new MarkdownPipelineBuilder()
        .UsePreciseSourceLocation()
        .Build();

    private readonly CancellationTokenSource _stop = new();
    private volatile bool _stopped;
    private int _dirty;
    private int _running;

    /// <summary>Gets the time a request waits for further requests (the three indexes report one after the other) before the pass runs.</summary>
    internal TimeSpan Debounce { get; init; } = TimeSpan.FromMilliseconds(250);

    /// <summary>Asks for a pass; requests that arrive close together or while one runs are coalesced into one more pass.</summary>
    internal void Request()
    {
        _ = Interlocked.Exchange(ref _dirty, 1);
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

        var pass = new Pass(index, services.GetService<IAssetStore>(), services.GetService<ReservedPathPolicy>());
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

        sink.ReplaceAll(Owner, pass.Found, pass.Dropped);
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
            while (Volatile.Read(ref _dirty) == 1 && !_stopped)
            {
                try
                {
                    await Task.Delay(Debounce, _stop.Token).ConfigureAwait(false);
                    _ = Interlocked.Exchange(ref _dirty, 0);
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
        if (Volatile.Read(ref _dirty) == 1)
        {
            Start();
        }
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

            var body = item.Body.Length > MaxBodyLength ? item.Body[..MaxBodyLength] : item.Body;
            string? address = null;
            var addressKnown = false;
            var inPage = 0;
            foreach (var link in Markdown.Parse(body, Pipeline).Descendants<LinkInline>())
            {
                if (++inPage > MaxLinksPerPage)
                {
                    break;
                }

                var target = LinkTargets.Classify(link.Url, null);
                if (target.Kind == LinkTargetKind.Ignore && link.Url is [not ('#' or '?'), ..])
                {
                    // A relative target needs the address of the page; it is only asked for when one occurs.
                    if (!addressKnown)
                    {
                        address = (await pass.Index.GetAddressAsync(path, ct).ConfigureAwait(false))?.Address;
                        addressKnown = true;
                    }

                    target = LinkTargets.Classify(link.Url, address);
                }

                if (target.Kind is LinkTargetKind.Ignore or LinkTargetKind.External)
                {
                    continue;
                }

                if (
                    target.Kind == LinkTargetKind.Internal
                    && await pass.ExistsAsync(target.Path!, ct).ConfigureAwait(false)
                )
                {
                    continue;
                }

                pass.Add(path.Value, Entry(path.Value, link, target));
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogPageFailed(logger, ContentDiagnosticText.Clean(path.Value), ex);
        }
    }

    private static ContentDiagnosticEntry Entry(string path, LinkInline link, LinkTarget target)
    {
        var asset = link.IsImage || target.Path?.StartsWith(MediaPrefix, StringComparison.Ordinal) == true;
        var shown = ContentDiagnosticText.Clean(link.Url?.Length > 100 ? link.Url[..100] : link.Url);
        var what = link.IsImage ? "Image" : "Link";
        var reason =
            target.Kind == LinkTargetKind.Invalid
                ? "is not a valid internal target"
                : $"does not resolve to {(asset ? "an asset" : "a page")}";
        var position = link.Line >= 0 ? $" (line {link.Line + 1} of the content)" : string.Empty;
        return new(
            ContentDiagnosticSeverity.Warning,
            asset ? ContentDiagnosticCodes.BrokenAssetReference : ContentDiagnosticCodes.BrokenInternalLink,
            path,
            null,
            null,
            $"{what} target '{shown}' {reason}{position}."
        );
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The link check failed; the previous link diagnostics stay.")]
    private static partial void LogPassFailed(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The links of '{Path}' could not be checked.")]
    private static partial void LogPageFailed(ILogger logger, string path, Exception exception);

    // Per run: the collected entries (bounded) and the cache of resolved targets (bounded).
    private sealed class Pass(IContentRouteIndex index, IAssetStore? assets, ReservedPathPolicy? reserved)
    {
        private readonly Dictionary<string, bool> _cache = new(StringComparer.Ordinal);
        private readonly Dictionary<string, int> _perPath = new(StringComparer.Ordinal);

        public IContentRouteIndex Index { get; } = index;

        public List<ContentDiagnosticEntry> Found { get; } = [];

        public int Dropped { get; private set; }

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

        public async ValueTask<bool> ExistsAsync(string path, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            if (_cache.TryGetValue(path, out var known))
            {
                return known;
            }

            var exists = await ResolveAsync(path, ct).ConfigureAwait(false);
            if (_cache.Count < MaxCachedTargets)
            {
                _cache[path] = exists;
            }

            return exists;
        }

        private async ValueTask<bool> ResolveAsync(string path, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            var media = path.StartsWith(MediaPrefix, StringComparison.OrdinalIgnoreCase);
            // Platform paths (_framework, _content, host prefixes) are served by something else; they are not checked.
            if (!media && reserved?.IsReserved(path) == true)
            {
                return true;
            }

            if (await Index.ResolveAsync(path, ct).ConfigureAwait(false) is not RouteNotFound)
            {
                return true;
            }

            return media
                && assets is not null
                && AssetPath.TryCreate(path[1..], out var asset)
                && await assets.GetAsync(asset, ct).ConfigureAwait(false) is not null;
        }
    }
}
