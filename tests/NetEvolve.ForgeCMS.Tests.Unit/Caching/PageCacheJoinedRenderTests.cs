namespace NetEvolve.ForgeCMS.Tests.Unit.Caching;

using System.Collections.Concurrent;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NetEvolve.ForgeCMS;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Caching;
using NetEvolve.ForgeCMS.Rendering;

public sealed class PageCacheJoinedRenderTests : IDisposable
{
    private static readonly SiteConfiguration Site = new("Synthetic", new Uri("https://example.test/"), []);
    private static readonly SearchTarget Form = new(null, null, string.Empty);

    private sealed class Environment : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Test";

        public string ApplicationName { get; set; } = "Test";

        public string ContentRootPath { get; set; } = "/";

        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    private sealed class RecordingLogger : ILogger<PageCache>
    {
        internal ConcurrentQueue<LogLevel> Levels { get; } = new();

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter
        ) => Levels.Enqueue(logLevel);
    }

    private readonly ServiceProvider _provider;
    private readonly RecordingLogger _log = new();

    public PageCacheJoinedRenderTests()
    {
        var services = new ServiceCollection();
        _ = services.AddHybridCache();
        _provider = services.BuildServiceProvider();
    }

    public void Dispose() => _provider.Dispose();

    private PageCache Cache() =>
        new(
            _provider.GetRequiredService<HybridCache>(),
            Options.Create(new ForgeCmsOptions()),
            new Environment(),
            _log
        );

    private static async Task<Exception?> ThrownBy(Func<ValueTask<ReadOnlyMemory<byte>>> request)
    {
        try
        {
            _ = await request();
            return null;
        }
        catch (Exception ex)
        {
            return ex;
        }
    }

    [Test]
    public async Task RequestsJoiningAFailingRender_GetItsException_WithoutACacheFailure(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var cache = Cache();
        var original = new InvalidOperationException("synthetic render failure");
        using var gate = new SemaphoreSlim(0);
        var runs = 0;
        async ValueTask<byte[]> Render(CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            _ = Interlocked.Increment(ref runs);
            await gate.WaitAsync(ct);
            throw original;
        }

        var calls = Enumerable
            .Range(0, 5)
            .Select(_ => ThrownBy(() => cache.GetOrRenderAsync(Form, Site, Render, ct)))
            .ToArray();
        _ = gate.Release(5); // a second render would fail the test, not hang it

        foreach (var thrown in await Task.WhenAll(calls))
        {
            _ = await Assert.That(thrown).IsSameReferenceAs(original);
        }

        _ = await Assert.That(runs).IsEqualTo(1);
        _ = await Assert.That(_log.Levels).IsEmpty();
    }

    // The shared render runs on the services of the first request; when that one leaves, its failure is not for the others.
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task TheFirstRequestAborts_TheWaitingOnesShareANewRender(bool disposed, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var cache = Cache();
        using var first = CancellationTokenSource.CreateLinkedTokenSource(ct);
        using var gate = new SemaphoreSlim(0);
        async ValueTask<byte[]> FirstRender(CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            await gate.WaitAsync(ct);
            throw disposed
                ? new ObjectDisposedException("synthetic request scope")
                : new OperationCanceledException("synthetic aborted request");
        }

        var runs = 0;
        async ValueTask<byte[]> Render(CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            _ = Interlocked.Increment(ref runs);
            await Task.Yield();
            return [7];
        }

        var aborted = ThrownBy(() => cache.GetOrRenderAsync(Form, Site, FirstRender, first.Token));
        var calls = Enumerable
            .Range(0, 4)
            .Select(_ => cache.GetOrRenderAsync(Form, Site, Render, ct).AsTask())
            .ToArray();
        await first.CancelAsync();
        _ = await Assert.That(await aborted).IsAssignableTo<OperationCanceledException>();
        _ = gate.Release();

        foreach (var bytes in await Task.WhenAll(calls))
        {
            _ = await Assert.That(bytes.ToArray()).IsEquivalentTo(new byte[] { 7 });
        }

        _ = await Assert.That(runs).IsEqualTo(1);
        _ = await Assert.That(_log.Levels).IsEmpty();
    }
}
