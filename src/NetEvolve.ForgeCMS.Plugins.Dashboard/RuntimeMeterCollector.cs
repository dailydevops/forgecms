namespace NetEvolve.ForgeCMS.Plugins.Dashboard;

using System.Diagnostics.Metrics;
using Microsoft.Extensions.Hosting;

/// <summary>
/// Collects a short fixed list of built-in meters in memory since the host started. Instruments and names (checked on .NET 11):
/// <c>System.Runtime</c>: <c>dotnet.process.memory.working_set</c>, <c>dotnet.gc.heap.total_allocated</c>, <c>dotnet.gc.collections</c>
/// (tag <c>gc.heap.generation</c> <c>gen0</c>..<c>gen2</c>), <c>dotnet.thread_pool.thread.count</c>, <c>dotnet.thread_pool.queue.length</c>;
/// <c>Microsoft.AspNetCore.Hosting</c>: <c>http.server.request.duration</c> and <c>http.server.active_requests</c>.
/// Tags other than the generation are never read, so no route or status ever reaches the page.
/// </summary>
internal sealed class RuntimeMeterCollector : IHostedService, IDisposable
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

    public RuntimeMeterCollector()
        : this("System.Runtime", "Microsoft.AspNetCore.Hosting") { }

    // The names are parameters so that a test can use its own meters.
    internal RuntimeMeterCollector(string runtimeMeter, string hostingMeter)
    {
        _runtimeMeter = runtimeMeter;
        _hostingMeter = hostingMeter;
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
            if (IsWanted(instrument))
            {
                listener.EnableMeasurementEvents(instrument);
            }
        };
        _listener.SetMeasurementEventCallback<long>(OnLong);
        _listener.SetMeasurementEventCallback<double>(OnDouble);
        _listener.Start();
    }

    /// <summary>Reads the observable instruments once and returns what has been collected so far.</summary>
    internal RuntimeFigures Snapshot()
    {
        _listener.RecordObservableInstruments();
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
