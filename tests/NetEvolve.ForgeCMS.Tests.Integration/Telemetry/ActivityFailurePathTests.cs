namespace NetEvolve.ForgeCMS.Tests.Integration.Telemetry;

using System.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NetEvolve.ForgeCMS.FlatFile.Routing;
using NetEvolve.ForgeCMS.Telemetry;

/// <summary>The guarded paths of both activity sources: sampled-out spans, a broken listener at start or stop, a broken logger.</summary>
public sealed class ActivityFailurePathTests : IDisposable
{
    private sealed class CountingLogger(bool throwing) : ILogger
    {
        public int Warnings { get; private set; }

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter
        )
        {
            Warnings++;
            if (throwing)
            {
                throw new InvalidOperationException("synthetic logger failure");
            }
        }
    }

    private sealed class Logger<T>(CountingLogger inner) : ILogger<T>
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter
        ) => inner.Log(logLevel, eventId, state, exception, formatter);
    }

    private readonly ServiceProvider _tracing = new ServiceCollection()
        .AddLogging()
        .AddTracing()
        .BuildServiceProvider();

    public void Dispose() => _tracing.Dispose();

    private ActivityListener Listen(bool throwOnStart = false, bool throwOnStop = false)
    {
        var factory = _tracing.GetRequiredService<ActivitySourceFactory>();
        var listener = new ActivityListener
        {
            ShouldListenTo = source =>
                ReferenceEquals(source.Scope, factory)
                && source.Name.StartsWith("NetEvolve.ForgeCMS", StringComparison.Ordinal),
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
            ActivityStarted = _ =>
            {
                if (throwOnStart)
                {
                    throw new InvalidOperationException("synthetic listener failure");
                }
            },
            ActivityStopped = _ =>
            {
                if (throwOnStop)
                {
                    throw new InvalidOperationException("synthetic listener failure");
                }
            },
        };
        ActivitySource.AddActivityListener(listener);
        return listener;
    }

    private ForgeCmsActivities Core(CountingLogger logger) =>
        new(_tracing.GetRequiredService<ActivitySourceFactory>(), new Logger<ForgeCmsActivities>(logger));

    private FlatFileActivities FlatFile(CountingLogger logger) =>
        new(_tracing.GetRequiredService<ActivitySourceFactory>(), new Logger<FlatFileActivities>(logger));

    [Test]
    public async Task ARootSpan_WithAListenerThatFailsAtStart_IsDropped_AndLoggedOnce(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var before = Activity.Current;
        using var listener = Listen(throwOnStart: true);
        var logger = new CountingLogger(false);
        using var core = Core(logger);

        core.RecordRoot("forgecms.search.index.build", TimeSpan.FromSeconds(1), true);
        core.RecordRoot("forgecms.search.index.build", TimeSpan.FromSeconds(1), true);

        _ = await Assert.That(logger.Warnings).IsEqualTo(1);
        _ = await Assert.That(Activity.Current).IsSameReferenceAs(before);
    }

    [Test]
    public async Task AListenerThatFailsAtStop_IsLoggedOnce_AndTheCurrentActivityIsRestored(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var before = Activity.Current;
        using var listener = Listen(throwOnStop: true);
        var logger = new CountingLogger(false);
        using var core = Core(logger);

        core.Stop(core.Start("forgecms.page.render"), "content", "success");
        core.Stop(core.Start("forgecms.page.render"), "content", "success");

        _ = await Assert.That(logger.Warnings).IsEqualTo(1);
        _ = await Assert.That(Activity.Current).IsSameReferenceAs(before);
    }

    [Test]
    public async Task ABrokenLogger_NeverBreaksTheMeasuredPath_OfTheCoreSource(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var listener = Listen(throwOnStart: true);
        var logger = new CountingLogger(true);
        using var core = Core(logger);

        var span = core.Start("forgecms.page.render");

        _ = await Assert.That(span).IsNull();
        _ = await Assert.That(logger.Warnings).IsEqualTo(1);
    }

    [Test]
    public async Task AListenerThatFailsAtStart_DropsTheBuildSpan_AndIsLoggedOnce(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var listener = Listen(throwOnStart: true);
        var logger = new CountingLogger(false);
        using var flat = FlatFile(logger);

        var first = flat.BeginBuild();
        var second = flat.BeginBuild();

        _ = await Assert.That(first).IsNull();
        _ = await Assert.That(second).IsNull();
        _ = await Assert.That(logger.Warnings).IsEqualTo(1);
    }

    [Test]
    public async Task AListenerThatFailsAtStop_NeverFailsTheBuild_AndIsLoggedOnce(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var before = Activity.Current;
        using var listener = Listen(throwOnStop: true);
        var logger = new CountingLogger(false);
        using var flat = FlatFile(logger);

        flat.EndBuild(flat.BeginBuild(), true);
        flat.EndBuild(flat.BeginBuild(), false);

        _ = await Assert.That(logger.Warnings).IsEqualTo(1);
        _ = await Assert.That(Activity.Current).IsSameReferenceAs(before);
    }

    [Test]
    public async Task ABrokenLogger_NeverBreaksTheBuild(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var listener = Listen(throwOnStop: true);
        var logger = new CountingLogger(true);
        using var flat = FlatFile(logger);

        flat.EndBuild(flat.BeginBuild(), true);

        _ = await Assert.That(logger.Warnings).IsEqualTo(1);
    }
}
