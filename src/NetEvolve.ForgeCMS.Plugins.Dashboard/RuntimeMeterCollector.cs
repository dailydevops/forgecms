namespace NetEvolve.ForgeCMS.Plugins.Dashboard;

using System.Diagnostics.Metrics;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

/// <summary>
/// Collects a short fixed list of built-in meters in memory since the host started. Instruments and names (checked on .NET 11):
/// <c>System.Runtime</c>: <c>dotnet.process.memory.working_set</c>, <c>dotnet.gc.heap.total_allocated</c>, <c>dotnet.gc.collections</c>
/// (tag <c>gc.heap.generation</c> <c>gen0</c>..<c>gen2</c>), <c>dotnet.thread_pool.thread.count</c>, <c>dotnet.thread_pool.queue.length</c>;
/// <c>Microsoft.AspNetCore.Hosting</c>: <c>http.server.request.duration</c> and <c>http.server.active_requests</c>.
/// Tags other than the generation are never read, so no route or status ever reaches the page.
/// The callbacks run inside the measured call and never throw: a failure is logged once per kind and swallowed.
/// </summary>
internal sealed partial class RuntimeMeterCollector : IHostedService, IDisposable
{
    private const string GenerationTag = "gc.heap.generation";

    private readonly string _runtimeMeter;
    private readonly string _hostingMeter;
    private readonly MeterListener _listener = new();
    private readonly Lock _gate = new();
    private long? _workingSet;
    private long? _allocated;
    private long? _threads;
    private long? _queue;
    private readonly long?[] _collections = new long?[3];
    private long _requests;
    private double _seconds;
    private long _active;
    private bool _started;
    private readonly ILogger _logger;
    private readonly Action<Kind>? _testHook;
    private readonly int[] _warned = new int[4];

    internal enum Kind
    {
        InstrumentPublished,
        Long,
        Double,
        Snapshot,
    }

    public RuntimeMeterCollector()
        : this("System.Runtime", "Microsoft.AspNetCore.Hosting") { }

    // The constructor the DI container picks: the only public one with a parameter.
    public RuntimeMeterCollector(ILogger<RuntimeMeterCollector> logger)
        : this("System.Runtime", "Microsoft.AspNetCore.Hosting", logger) { }

    internal RuntimeMeterCollector(string runtimeMeter, string hostingMeter)
        : this(runtimeMeter, hostingMeter, NullLogger<RuntimeMeterCollector>.Instance) { }

    // The names are parameters so that a test can use its own meters; the hook is null in production.
    internal RuntimeMeterCollector(
        string runtimeMeter,
        string hostingMeter,
        ILogger<RuntimeMeterCollector> logger,
        Action<Kind>? testHook = null
    )
    {
        _runtimeMeter = runtimeMeter;
        _hostingMeter = hostingMeter;
        _logger = logger;
        _testHook = testHook;
    }

    /// <summary>Starts listening; calling it again does nothing.</summary>
    internal void Start()
    {
        lock (_gate)
        {
            if (_started)
            {
                return;
            }

            _started = true;
        }

        _listener.InstrumentPublished = (instrument, listener) =>
        {
            try
            {
                _testHook?.Invoke(Kind.InstrumentPublished);
                if (IsWanted(instrument))
                {
                    listener.EnableMeasurementEvents(instrument);
                }
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                Warn(Kind.InstrumentPublished, ex);
            }
        };
        _listener.SetMeasurementEventCallback<long>(OnLong);
        _listener.SetMeasurementEventCallback<double>(OnDouble);
        _listener.Start();
    }

    /// <summary>Reads the observable instruments once and returns what has been collected so far.</summary>
    internal RuntimeFigures Snapshot()
    {
        try
        {
            _listener.RecordObservableInstruments();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Warn(Kind.Snapshot, ex);
        }

        lock (_gate)
        {
            return new RuntimeFigures(
                _workingSet,
                _allocated,
                _collections[0],
                _collections[1],
                _collections[2],
                _threads,
                _queue,
                _requests,
                _requests > 0 ? _seconds / _requests * 1000d : null,
                Math.Max(0, _active)
            );
        }
    }

    private bool IsWanted(Instrument instrument) =>
        (
            instrument.Meter.Name == _runtimeMeter
            && instrument.Name
                is "dotnet.process.memory.working_set"
                    or "dotnet.gc.heap.total_allocated"
                    or "dotnet.gc.collections"
                    or "dotnet.thread_pool.thread.count"
                    or "dotnet.thread_pool.queue.length"
        )
        || (
            instrument.Meter.Name == _hostingMeter
            && instrument.Name is "http.server.request.duration" or "http.server.active_requests"
        );

    private void OnLong(
        Instrument instrument,
        long value,
        ReadOnlySpan<KeyValuePair<string, object?>> tags,
        object? state
    )
    {
        try
        {
            _testHook?.Invoke(Kind.Long);
            RecordLong(instrument, value, tags);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Warn(Kind.Long, ex);
        }
    }

    private void RecordLong(Instrument instrument, long value, ReadOnlySpan<KeyValuePair<string, object?>> tags)
    {
        lock (_gate)
        {
            switch (instrument.Name)
            {
                case "dotnet.process.memory.working_set":
                    _workingSet = value;
                    break;
                case "dotnet.gc.heap.total_allocated":
                    _allocated = value;
                    break;
                case "dotnet.thread_pool.thread.count":
                    _threads = value;
                    break;
                case "dotnet.thread_pool.queue.length":
                    _queue = value;
                    break;
                case "http.server.active_requests":
                    _active += value;
                    break;
                case "dotnet.gc.collections":
                    foreach (var tag in tags)
                    {
                        if (tag.Key == GenerationTag && tag.Value is "gen0" or "gen1" or "gen2")
                        {
                            _collections[
                                tag.Value switch
                                {
                                    "gen0" => 0,
                                    "gen1" => 1,
                                    _ => 2,
                                }
                            ] = value;
                        }
                    }

                    break;
                default:
                    break;
            }
        }
    }

    private void OnDouble(
        Instrument instrument,
        double value,
        ReadOnlySpan<KeyValuePair<string, object?>> tags,
        object? state
    )
    {
        try
        {
            _testHook?.Invoke(Kind.Double);
            if (instrument.Name != "http.server.request.duration")
            {
                return;
            }

            lock (_gate)
            {
                _requests++;
                _seconds += value;
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Warn(Kind.Double, ex);
        }
    }

    private void Warn(Kind kind, Exception exception)
    {
        if (Interlocked.Exchange(ref _warned[(int)kind], 1) != 0)
        {
            return;
        }

        try
        {
            switch (kind)
            {
                case Kind.InstrumentPublished:
                    LogPublishedFailed(_logger, exception);
                    break;
                case Kind.Long:
                    LogLongFailed(_logger, exception);
                    break;
                case Kind.Double:
                    LogDoubleFailed(_logger, exception);
                    break;
                default:
                    LogSnapshotFailed(_logger, exception);
                    break;
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // A failing logger must not turn the guard into the failure it guards against.
        }
    }

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "A dashboard meter listener failed while publishing an instrument."
    )]
    private static partial void LogPublishedFailed(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "A dashboard meter listener failed on an integer measurement.")]
    private static partial void LogLongFailed(ILogger logger, Exception exception);

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "A dashboard meter listener failed on a floating-point measurement."
    )]
    private static partial void LogDoubleFailed(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Reading the observable instruments for the dashboard failed.")]
    private static partial void LogSnapshotFailed(ILogger logger, Exception exception);

    /// <inheritdoc/>
    public Task StartAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Start();
        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    /// <inheritdoc/>
    public void Dispose() => _listener.Dispose();
}
