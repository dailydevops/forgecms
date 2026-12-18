namespace NetEvolve.ForgeCMS.Tests.Integration.FlatFile.Watching;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NetEvolve.ForgeCMS;
using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Authorization;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Messaging;
using NetEvolve.ForgeCMS.FlatFile.Assets;
using NetEvolve.ForgeCMS.FlatFile.Configuration;
using NetEvolve.ForgeCMS.FlatFile.Content;
using NetEvolve.ForgeCMS.FlatFile.Routing;
using NetEvolve.ForgeCMS.FlatFile.Watching;
using NetEvolve.ForgeCMS.Tests.Contracts.Authorization;
using NetEvolve.ForgeCMS.Tests.Integration.Audit;
using NetEvolve.ForgeCMS.Tests.Integration.FlatFile.Content;
using NetEvolve.Pulse;
using NetEvolve.Pulse.Extensibility;

/// <summary>A temp content root, the stores, a recording of all change events and a watcher on the polling provider.</summary>
internal sealed class WatcherHarness : IAsyncDisposable
{
    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

    private readonly SignalingLoggerProvider _logs = new();
    private readonly Func<Task>? _beforeFurtherPass;
    private readonly Action<IServiceCollection>? _configure;
    private readonly bool _foreignAssetStore;
    private readonly bool _realPolling;
    private readonly ManualChangeProvider _changes = new();
    private ServiceProvider? _services;
    private ContentRootWatcher? _watcher;

    public WatcherHarness(
        string config = FlatFileFixture.Config,
        Func<Task>? beforeFurtherPass = null,
        Action<IServiceCollection>? configure = null,
        bool foreignAssetStore = false,
        bool realPolling = false
    )
    {
        _configure = configure;
        _foreignAssetStore = foreignAssetStore;
        _realPolling = realPolling;
        Fixture = new FlatFileFixture(config);
        _beforeFurtherPass = beforeFurtherPass;
    }

    public FlatFileFixture Fixture { get; }

    /// <summary>Sets a hook that runs on every file watch the watcher opens, with the number of the call (it may throw).</summary>
    public Action<int> OnWatch
    {
        set => _changes.OnWatch = value;
    }

    /// <summary>The services; built when first used, so files written before are part of the stores' first index.</summary>
    public ServiceProvider Services => _services ??= Build();

    public ContentRootWatcher Watcher => _watcher ??= CreateWatcher();

    public RecordingEventHandler<ContentChanged> Content { get; } = new();

    public RecordingEventHandler<AssetChanged> Assets { get; } = new();

    public RecordingEventHandler<SiteConfigurationChanged> Configuration { get; } = new();

    public IEnumerable<string> Warnings => _logs.Entries.Where(e => e.Level == LogLevel.Warning).Select(e => e.Message);

    public IEnumerable<string> Errors => _logs.Entries.Where(e => e.Level == LogLevel.Error).Select(e => e.Message);

    /// <summary>Writes a file below the content root and tells the watcher.</summary>
    public void Write(string relativePath, string text)
    {
        Fixture.Write(relativePath, text);
        Trigger();
    }

    public void Delete(string relativePath)
    {
        File.Delete(Path.Combine(Fixture.Root, relativePath));
        Trigger();
    }

    public void Move(string from, string to)
    {
        File.Move(Path.Combine(Fixture.Root, from), Path.Combine(Fixture.Root, to));
        Trigger();
    }

    /// <summary>Signals a change to the watcher (not needed with real polling).</summary>
    public void Trigger() => _changes.Trigger();

    public IContentStore Store => Services.GetRequiredService<IContentStore>();

    private ServiceProvider Build()
    {
        var services = new ServiceCollection();
        _ = services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
        _ = services.AddLogging(b => b.AddProvider(_logs));
        _ = services
            .AddSingleton<IEventHandler<ContentChanged>>(Content)
            .AddSingleton<IEventHandler<AssetChanged>>(Assets)
            .AddSingleton<IEventHandler<SiteConfigurationChanged>>(Configuration);
        // Test setup: the commands the tests send run for a permissive actor.
        _ = services
            .AddSingleton<ICmsAuthorizer>(FixedRightsAuthorizer.AllowAll)
            .AddSingleton<ICurrentActorService>(new FixedActorService());
        _ = services
            .AddForgeCms()
            .UseTempAuditDirectory()
            .AddFlatFileStore(o =>
            {
                o.ContentRoot = Fixture.Root;
                o.WatchForChanges = false;
                o.WatchDebounce = TimeSpan.FromMilliseconds(50);
            });
        _configure?.Invoke(services);
        return services.BuildServiceProvider();
    }

    private ContentRootWatcher CreateWatcher() =>
        new(
            Services.GetRequiredService<PathGuard>(),
            Services.GetRequiredService<SiteConfigurationLoader>(),
            Services.GetRequiredService<FlatFileContentStore>(),
            Services.GetRequiredService<FlatFileContentRouteIndex>(),
            _foreignAssetStore ? null : (FlatFileAssetStore)Services.GetRequiredService<IAssetStore>(),
            Services.GetRequiredService<IOptions<FlatFileOptions>>(),
            Services.GetRequiredService<IServiceScopeFactory>(),
            Services.GetRequiredService<TimeProvider>(),
            Services.GetRequiredService<ILogger<ContentRootWatcher>>()
        )
        {
            UsePolling = true,
            FileProvider = _realPolling ? null : _changes,
            BeforeFurtherPass = _beforeFurtherPass,
        };

    public async Task<WatcherHarness> StartAsync(CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        await Watcher.StartAsync(ct);
        return this;
    }

    public async Task<TResult> SendAsync<TCommand, TResult>(TCommand command, CancellationToken ct = default)
        where TCommand : ICommand<TResult>
    {
        ct.ThrowIfCancellationRequested();
        using var scope = Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<IMediator>().SendAsync<TCommand, TResult>(command, ct);
    }

    public async Task SendAsync<TCommand>(TCommand command, CancellationToken ct = default)
        where TCommand : ICommand
    {
        ct.ThrowIfCancellationRequested();
        using var scope = Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<IMediator>().SendAsync(command, ct);
    }

    public async ValueTask DisposeAsync()
    {
        if (_watcher is not null)
        {
            await _watcher.StopAsync(CancellationToken.None);
            _watcher.Dispose();
        }

        if (_services is not null)
        {
            await _services.DisposeAsync();
        }

        _logs.Dispose();
        _changes.Dispose();
        Content.Dispose();
        Assets.Dispose();
        Configuration.Dispose();
        Fixture.Dispose();
    }

    public Task WaitForLogAsync(LogLevel level, string fragment) => _logs.WaitForAsync(level, fragment, Timeout);
}
