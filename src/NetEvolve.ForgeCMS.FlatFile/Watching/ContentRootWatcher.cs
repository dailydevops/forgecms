namespace NetEvolve.ForgeCMS.FlatFile.Watching;

using System.Threading.Channels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Primitives;
using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Messaging;
using NetEvolve.ForgeCMS.FlatFile.Assets;
using NetEvolve.ForgeCMS.FlatFile.Configuration;
using NetEvolve.ForgeCMS.FlatFile.Content;
using NetEvolve.ForgeCMS.FlatFile.Routing;
using NetEvolve.Pulse.Extensibility;

/// <summary>
/// Watches the content root and publishes <see cref="ContentChanged"/>, <see cref="AssetChanged"/> and
/// <see cref="SiteConfigurationChanged"/>. Bursts of file events are collapsed by <see cref="FlatFileOptions.WatchDebounce"/>;
/// every batch rebuilds the content index, the route index and the page-local asset list completely, and the
/// events are the difference between the state before and after. The service never throws out of its loop: a
/// missing or unreadable content root, an unreadable or half-written file and every other failure give a warning
/// with the path, the last state stays and the work is tried again.
/// </summary>
/// <remarks>
/// File events come from <see cref="PhysicalFileProvider"/>. It does not report watcher errors such as an
/// operating system buffer overflow, so a change lost that way is only noticed with the next change.
/// </remarks>
internal sealed partial class ContentRootWatcher : BackgroundService
{
    private const int MaxBackoffSeconds = 30;

    private readonly PathGuard _guard;
    private readonly SiteConfigurationLoader _configuration;
    private readonly FlatFileContentStore _content;
    private readonly FlatFileContentRouteIndex _routes;
    private readonly FlatFileAssetStore? _assets;
    private readonly IServiceScopeFactory _scopes;
    private readonly ILogger<ContentRootWatcher> _logger;
    private readonly TimeProvider _time;
    private readonly TimeSpan _debounce;
    private readonly AssetSnapshot _snapshot;
    private Session? _session;
    private bool _baselined;
    private bool _needsCatchUp;
    private string? _configurationHash;

    /// <summary>Initializes a new instance of the <see cref="ContentRootWatcher"/> class.</summary>
    /// <param name="guard">The path guard of the content root.</param>
    /// <param name="configuration">The loader of <c>forgecms.yaml</c>.</param>
    /// <param name="content">The content store.</param>
    /// <param name="routes">The route index.</param>
    /// <param name="assets">The asset store, or <see langword="null"/> when another asset store is registered (assets are then not watched).</param>
    /// <param name="options">The options.</param>
    /// <param name="scopes">The scope factory the events are published from.</param>
    /// <param name="time">The clock; the debounce waits on it, and its current instant is handed to the route index, which reads no clock itself.</param>
    /// <param name="logger">The logger.</param>
    public ContentRootWatcher(
        PathGuard guard,
        SiteConfigurationLoader configuration,
        FlatFileContentStore content,
        FlatFileContentRouteIndex routes,
        FlatFileAssetStore? assets,
        IOptions<FlatFileOptions> options,
        IServiceScopeFactory scopes,
        TimeProvider time,
        ILogger<ContentRootWatcher> logger
    )
    {
        ArgumentNullException.ThrowIfNull(guard);
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(routes);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(scopes);
        ArgumentNullException.ThrowIfNull(time);
        ArgumentNullException.ThrowIfNull(logger);

        _guard = guard;
        _configuration = configuration;
        _content = content;
        _routes = routes;
        _assets = assets;
        _scopes = scopes;
        _time = time;
        _logger = logger;
        _debounce = options.Value.WatchDebounce;
        _snapshot = new AssetSnapshot(guard);
        if (assets is null)
        {
            LogForeignAssetStore(_logger);
        }
        else
        {
            assets.Written += OnAssetWritten;
        }
    }

    /// <summary>Gets a value indicating whether the polling file watcher is used (tests; production uses the operating system).</summary>
    internal bool UsePolling { get; init; }

    /// <summary>Gets a file provider to watch instead of a <see cref="PhysicalFileProvider"/> on the content root (tests).</summary>
    internal IFileProvider? FileProvider { get; init; }

    /// <summary>Gets a hook that runs before the further pass after an unreadable or unstable file (tests).</summary>
    internal Func<Task>? BeforeFurtherPass { get; init; }

    /// <summary>Opens the file watch before the service reports as started, so a change made right after start is seen.</summary>
    public override Task StartAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _session = OpenSession();
        return base.StartAsync(cancellationToken);
    }

    /// <summary>Stops the watch and releases the hook on the asset store.</summary>
    public override void Dispose()
    {
        _assets?.Written -= OnAssetWritten;
        _session?.Dispose();
        base.Dispose();
        GC.SuppressFinalize(this);
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        stoppingToken.ThrowIfCancellationRequested();
        var step = TimeSpan.FromMilliseconds(Math.Max(_debounce.TotalMilliseconds, 10));
        var delay = step;
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                _session ??= OpenSession();
                if (_session is null)
                {
                    await Task.Delay(delay, stoppingToken).ConfigureAwait(false);
                    delay = TimeSpan.FromSeconds(Math.Min(delay.TotalSeconds * 2, MaxBackoffSeconds));
                    continue;
                }

                delay = step;
                await RunAsync(_session, stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                LogLoopFailed(_logger, _guard.Root, ex);
                try
                {
                    await Task.Delay(delay, stoppingToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }

            _session?.Dispose();
            _session = null;
        }
    }

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "The content root '{Root}' is missing or cannot be read. Keeping the last state and trying again."
    )]
    private static partial void LogRootMissing(ILogger logger, string root);

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "Watching '{Path}' failed. Keeping the last state and trying again."
    )]
    private static partial void LogLoopFailed(ILogger logger, string path, Exception exception);

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "'{Path}' is unreadable or still being written. One more pass follows after the debounce interval."
    )]
    private static partial void LogUnstable(ILogger logger, string path);

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "Publishing the change of '{Path}' failed. The change is not reported again."
    )]
    private static partial void LogPublishFailed(ILogger logger, string path, Exception exception);

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "Rebuilding the index of the content root '{Root}' failed. Keeping the last state."
    )]
    private static partial void LogRebuildFailed(ILogger logger, string root);

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "The write of the asset '{Path}' could not be recorded. The next pass may report it again."
    )]
    private static partial void LogHookFailed(ILogger logger, string path, Exception exception);

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "The registered asset store is not the flat-file asset store. Asset changes are not reported."
    )]
    private static partial void LogForeignAssetStore(ILogger logger);

    private void OnAssetWritten(string path)
    {
        // Runs inside the write lock of the asset store: it must be quick and must never throw.
        try
        {
            _snapshot.Refresh(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            LogHookFailed(_logger, path, ex);
        }
    }

    private Session? OpenSession()
    {
        try
        {
            if (!Directory.Exists(_guard.Root))
            {
                LogRootMissing(_logger, _guard.Root);
                _needsCatchUp = true;
                return null;
            }

            if (!_baselined)
            {
                Baseline();
                _baselined = true;
            }

            var provider = FileProvider
                ?? new PhysicalFileProvider(_guard.Root)
                {
                    UsePollingFileWatcher = UsePolling,
                    UseActivePolling = UsePolling,
                };
            var signals = Channel.CreateBounded<bool>(
                new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropWrite, SingleReader = true }
            );
            var registration = ChangeToken.OnChange(
                () => provider.Watch("**/*"),
                static writer => writer.TryWrite(true),
                signals.Writer
            );
            return new Session(FileProvider is null ? provider as IDisposable : null, signals, registration);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogLoopFailed(_logger, _guard.Root, ex);
            _needsCatchUp = true;
            return null;
        }
    }

    private void Baseline()
    {
        // A write made before this baseline is part of it.
        _ = _configuration.TakeOwnWrite();
        _configurationHash = ConfigurationHash();
        if (_assets is not null)
        {
            _snapshot.Baseline(_assets.PageAssets);
        }
    }

    private string? ConfigurationHash()
    {
        var file = Path.Combine(_guard.Root, "forgecms.yaml");
        if (!File.Exists(file))
        {
            return null;
        }

        // The consent texts per language (texts/consent.<tag>.yaml) belong to the configuration: a change reloads it.
        var yaml = SiteConfigurationLoader.FileHash(File.ReadAllBytes(file));
        var texts = Path.Combine(_guard.Root, "texts");
        if (!Directory.Exists(texts))
        {
            return yaml;
        }

        var all = new List<byte>();
        foreach (var text in Directory.EnumerateFiles(texts, "consent.*.yaml").Order(StringComparer.Ordinal))
        {
            all.AddRange(System.Text.Encoding.UTF8.GetBytes(Path.GetFileName(text)));
            all.AddRange(File.ReadAllBytes(text));
        }

        return yaml + SiteConfigurationLoader.FileHash(all.ToArray());
    }

    private async Task RunAsync(Session session, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        // Back from a lost content root: everything may have changed meanwhile.
        if (_needsCatchUp && await PassWithFurtherPassAsync(ct).ConfigureAwait(false) == PassResult.RootLost)
        {
            return;
        }

        _needsCatchUp = true;
        while (await session.Signals.Reader.WaitToReadAsync(ct).ConfigureAwait(false))
        {
            _ = session.Signals.Reader.TryRead(out _);
            do
            {
                await Task.Delay(_debounce, _time, ct).ConfigureAwait(false);
            } while (session.Signals.Reader.TryRead(out _));

            if (await PassWithFurtherPassAsync(ct).ConfigureAwait(false) == PassResult.RootLost)
            {
                return;
            }
        }
    }

    private async Task<PassResult> PassWithFurtherPassAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        ct.ThrowIfCancellationRequested();
        var result = await PassAsync(ct).ConfigureAwait(false);
        if (result != PassResult.Unstable)
        {
            return result;
        }

        await Task.Delay(_debounce, _time, ct).ConfigureAwait(false);
        if (BeforeFurtherPass is { } hook)
        {
            await hook().ConfigureAwait(false);
        }

        return await PassAsync(ct).ConfigureAwait(false);
    }

    private async Task<PassResult> PassAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var root = _guard.Root;
        if (!Directory.Exists(root))
        {
            LogRootMissing(_logger, root);
            return PassResult.RootLost;
        }

        var unreadable = new List<string>();
        var unstable = false;
        var before = await ContentSnapshot
            .TakeAsync(_content, _configuration.Current.Collections.Select(c => c.Name), ct)
            .ConfigureAwait(false);

        var configurationChanged = await ReloadConfigurationAsync(unreadable, ct).ConfigureAwait(false);

        var stampsBefore = ContentStability.Capture(root, unreadable);
        unstable |= !_content.Rebuild();
        unstable |= !_routes.Rebuild(_time.GetUtcNow());
        _assets?.Rebuild();
        foreach (var path in ContentStability.Changed(stampsBefore, ContentStability.Capture(root, unreadable)))
        {
            unreadable.Add(path);
        }

        var after = await ContentSnapshot
            .TakeAsync(_content, _configuration.Current.Collections.Select(c => c.Name), ct)
            .ConfigureAwait(false);
        var assetChanges = await ScanAssetsAsync(unreadable, ct).ConfigureAwait(false);

        if (unstable)
        {
            LogRebuildFailed(_logger, root);
        }

        foreach (var path in unreadable.Distinct(StringComparer.Ordinal))
        {
            LogUnstable(_logger, path);
        }

        if (configurationChanged)
        {
            await PublishAsync(new SiteConfigurationChanged { Kind = ChangeKind.Updated }, "forgecms.yaml", ct)
                .ConfigureAwait(false);
        }

        foreach (var (kind, item) in ContentSnapshot.Diff(before, after))
        {
            await PublishAsync(
                    new ContentChanged
                    {
                        ContentId = item.Id,
                        Path = item.Path,
                        Kind = kind,
                        Version = kind == ChangeKind.Deleted ? null : item.Version,
                    },
                    item.Path.Value,
                    ct
                )
                .ConfigureAwait(false);
        }

        foreach (var change in assetChanges)
        {
            await PublishAsync(
                    new AssetChanged
                    {
                        AssetId = new AssetId(ContentIndex.DeriveId(change.Path)),
                        Path = new AssetPath(change.Path),
                        Kind = change.Kind,
                        Version = change.Version is null ? null : new AssetVersion(change.Version),
                    },
                    change.Path,
                    ct
                )
                .ConfigureAwait(false);
        }

        return unstable || unreadable.Count > 0 ? PassResult.Unstable : PassResult.Done;
    }

    private async Task<bool> ReloadConfigurationAsync(List<string> unreadable, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var gate = _configuration.WriteGate;
        if (gate is null)
        {
            return ReloadConfiguration(unreadable);
        }

        await gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            return ReloadConfiguration(unreadable);
        }
        finally
        {
            _ = gate.Release();
        }
    }

    // forgecms.yaml: only a changed file is loaded; an invalid one is logged by the loader and the last valid one stays.
    private bool ReloadConfiguration(List<string> unreadable)
    {
        string? hash;
        try
        {
            hash = ConfigurationHash();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            unreadable.Add("forgecms.yaml");
            return false;
        }

        if (hash == _configurationHash)
        {
            return false;
        }

        var own = _configuration.TakeOwnWrite();
        var previous = _configurationHash;
        _configurationHash = hash;
        return _configuration.Reload() && !IsOwnWrite(own, previous, hash);
    }

    // A write of the settings store is published (and audited) by the caller that saved. Everything else that changed
    // with it, a change of the file before it included, is still reported.
    private static bool IsOwnWrite((string Before, string After)? own, string? previous, string? current) =>
        own is { } write
        && previous?.StartsWith(write.Before, StringComparison.Ordinal) == true
        && current?.StartsWith(write.After, StringComparison.Ordinal) == true
        && previous.AsSpan(write.Before.Length).SequenceEqual(current.AsSpan(write.After.Length));

    private async Task<IReadOnlyList<AssetChange>> ScanAssetsAsync(List<string> unreadable, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (_assets is null)
        {
            return [];
        }

        // The asset store holds this lock while it writes and tells the snapshot about it, so a scan sees a write
        // either completely recorded or not started.
        await _assets.WriteLock.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            return _snapshot.Scan(_assets.PageAssets, unreadable);
        }
        finally
        {
            _ = _assets.WriteLock.Release();
        }
    }

    private async Task PublishAsync<TEvent>(TEvent message, string path, CancellationToken ct)
        where TEvent : IEvent
    {
        ct.ThrowIfCancellationRequested();
        try
        {
            var scope = _scopes.CreateAsyncScope();
            await using var _ = scope.ConfigureAwait(false);
            await scope.ServiceProvider.GetRequiredService<IMediator>().PublishAsync(message, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogPublishFailed(_logger, path, ex);
        }
    }

    private enum PassResult
    {
        Done,
        Unstable,
        RootLost,
    }

    private sealed class Session(IDisposable? provider, Channel<bool> signals, IDisposable registration) : IDisposable
    {
        public Channel<bool> Signals { get; } = signals;

        public void Dispose()
        {
            registration.Dispose();
            provider?.Dispose();
        }
    }
}
