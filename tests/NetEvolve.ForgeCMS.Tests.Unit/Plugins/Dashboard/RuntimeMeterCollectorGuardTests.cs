namespace NetEvolve.ForgeCMS.Tests.Unit.Plugins.Dashboard;

using System.Diagnostics.Metrics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NetEvolve.ForgeCMS.Plugins.Dashboard;

public class RuntimeMeterCollectorGuardTests
{
    private sealed class RecordingLogger : ILogger<RuntimeMeterCollector>
    {
        public List<(LogLevel Level, Exception? Exception)> Entries { get; } = [];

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
            lock (Entries)
            {
                Entries.Add((logLevel, exception));
            }
        }
    }

    private static void Boom() => throw new InvalidOperationException("synthetic failure");

    [Test]
    [Arguments(1)]
    [Arguments(2)]
    [Arguments(0)]
    public async Task ThrowingCallback_IsContainedLoggedOnceAndLaterMeasurementsAreCollected(int kindNumber)
    {
        var failing = (RuntimeMeterCollector.Kind)kindNumber;
        var id = Guid.NewGuid().ToString("N");
        using var runtime = new Meter("test.runtime." + id);
        using var hosting = new Meter("test.hosting." + id);
        var active = hosting.CreateUpDownCounter<long>("http.server.active_requests");
        var duration = hosting.CreateHistogram<double>("http.server.request.duration", "s");
        var logger = new RecordingLogger();
        var failNow = true;
        // Publishing is process-wide: a parallel test's new instrument would run the hook on its own thread and
        // could take the one log entry before this thread asserts it. Only this test's thread fails.
        var testThread = Environment.CurrentManagedThreadId;
        using var collector = new RuntimeMeterCollector(runtime.Name, hosting.Name, logger, kind =>
        {
            if (failNow && kind == failing && Environment.CurrentManagedThreadId == testThread)
            {
                Boom();
            }
        });
        collector.Start();

        // For InstrumentPublished the instruments above already exist; a new one is published while the hook fails.
        using var late = new Meter(hosting.Name);
        _ = late.CreateCounter<long>("late");
        active.Add(1);
        active.Add(1);
        duration.Record(0.5);
        duration.Record(0.5);
        failNow = false;
        active.Add(1);
        duration.Record(0.25);

        var figures = collector.Snapshot();

        _ = await Assert.That(logger.Entries.Count).IsEqualTo(1);
        _ = await Assert.That(logger.Entries[0].Level).IsEqualTo(LogLevel.Warning);
        _ = await Assert.That(logger.Entries[0].Exception).IsTypeOf<InvalidOperationException>();
        if (failing == RuntimeMeterCollector.Kind.Long)
        {
            _ = await Assert.That(figures.ActiveRequests).IsEqualTo(1L);
        }
        else if (failing == RuntimeMeterCollector.Kind.Double)
        {
            _ = await Assert.That(figures.Requests).IsEqualTo(1L);
        }
    }

    [Test]
    public async Task ThrowingObservableInstrument_SnapshotReturnsTheCollectedFigures()
    {
        var id = Guid.NewGuid().ToString("N");
        using var runtime = new Meter("test.runtime." + id);
        using var hosting = new Meter("test.hosting." + id);
        var active = hosting.CreateUpDownCounter<long>("http.server.active_requests");
        _ = runtime.CreateObservableUpDownCounter<long>("dotnet.process.memory.working_set", () =>
        {
            Boom();
            return 1L;
        });
        var logger = new RecordingLogger();
        using var collector = new RuntimeMeterCollector(runtime.Name, hosting.Name, logger);
        collector.Start();
        active.Add(2);

        var first = collector.Snapshot();
        var second = collector.Snapshot();

        _ = await Assert.That(first.ActiveRequests).IsEqualTo(2L);
        _ = await Assert.That(second.ActiveRequests).IsEqualTo(2L);
        _ = await Assert.That(first.WorkingSetBytes).IsNull();
        _ = await Assert.That(logger.Entries.Count).IsEqualTo(1);
        _ = await Assert.That(logger.Entries[0].Level).IsEqualTo(LogLevel.Warning);
    }

    [Test]
    public async Task ThrowingCallback_DoesNotStarveAnotherListenerOnTheSameMeter()
    {
        var id = Guid.NewGuid().ToString("N");
        using var hosting = new Meter("test.hosting." + id);
        var active = hosting.CreateUpDownCounter<long>("http.server.active_requests");
        long seen = 0;
        using var other = new MeterListener
        {
            InstrumentPublished = (instrument, listener) =>
            {
                if (instrument.Meter == hosting)
                {
                    listener.EnableMeasurementEvents(instrument);
                }
            },
        };
        other.SetMeasurementEventCallback<long>((_, value, _, _) => seen += value);
        using var collector = new RuntimeMeterCollector("test.none." + id, hosting.Name, new RecordingLogger(), kind =>
        {
            if (kind == RuntimeMeterCollector.Kind.Long)
            {
                Boom();
            }
        });
        collector.Start();
        other.Start();

        active.Add(3);

        _ = await Assert.That(seen).IsEqualTo(3L);
    }

    [Test]
    public async Task ThrowingLogger_DoesNotEscapeTheCallback()
    {
        var id = Guid.NewGuid().ToString("N");
        using var hosting = new Meter("test.hosting." + id);
        var active = hosting.CreateUpDownCounter<long>("http.server.active_requests");
        using var collector = new RuntimeMeterCollector("test.none." + id, hosting.Name, new ThrowingLogger(), kind =>
        {
            if (kind == RuntimeMeterCollector.Kind.Long)
            {
                Boom();
            }
        });
        collector.Start();

        active.Add(1);

        _ = await Assert.That(collector.Snapshot().ActiveRequests).IsEqualTo(0L);
    }

    private sealed class ThrowingLogger : ILogger<RuntimeMeterCollector>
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
        ) => Boom();
    }

    [Test]
    public async Task Container_ResolvesTheCollectorWithTheLoggerConstructor()
    {
        var services = new ServiceCollection();
        _ = services.AddLogging();
        _ = services.AddSingleton<RuntimeMeterCollector>();
        using var provider = services.BuildServiceProvider();

        using var collector = provider.GetRequiredService<RuntimeMeterCollector>();

        _ = await Assert.That(collector).IsNotNull();
    }
}
