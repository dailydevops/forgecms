namespace NetEvolve.ForgeCMS.Tests.Contracts.Metrics;

using System.Diagnostics.Metrics;

/// <summary>
/// A plain <see cref="MeterListener"/> that hears only the ForgeCMS meters of one <see cref="IMeterFactory"/> (the test's own),
/// so parallel tests never disturb each other and a throwing listener never reaches the meters of ASP.NET Core. With <c>throwing</c> every callback throws, to test that a broken listener
/// changes nothing.
/// </summary>
public sealed class MeterCollector : IDisposable
{
    private readonly MeterListener _listener = new();
    private readonly Lock _gate = new();
    private readonly List<Recorded> _all = [];

    public MeterCollector(IMeterFactory factory, bool throwing = false)
    {
        ArgumentNullException.ThrowIfNull(factory);
        _listener.InstrumentPublished = (instrument, listener) =>
        {
            if (
                ReferenceEquals(instrument.Meter.Scope, factory)
                && instrument.Meter.Name.StartsWith("NetEvolve.ForgeCMS", StringComparison.Ordinal)
            )
            {
                listener.EnableMeasurementEvents(instrument);
            }
        };
        _listener.SetMeasurementEventCallback<long>((i, v, t, _) => Add(i, v, t, throwing));
        _listener.SetMeasurementEventCallback<double>((i, v, t, _) => Add(i, v, t, throwing));
        _listener.Start();
    }

    public IReadOnlyList<Recorded> Measurements
    {
        get
        {
            lock (_gate)
            {
                return [.. _all];
            }
        }
    }

    public IReadOnlyList<Recorded> Of(string instrument) => [.. Measurements.Where(m => m.Instrument == instrument)];

    public void Dispose() => _listener.Dispose();

    private void Add(
        Instrument instrument,
        double value,
        ReadOnlySpan<KeyValuePair<string, object?>> tags,
        bool throwing
    )
    {
        if (throwing)
        {
            throw new InvalidOperationException("synthetic listener failure");
        }

        var copy = tags.ToArray().ToDictionary(t => t.Key, t => t.Value, StringComparer.Ordinal);
        lock (_gate)
        {
            _all.Add(new Recorded(instrument.Meter.Name, instrument.Name, instrument.Unit, value, copy));
        }
    }
}

public sealed record Recorded(
    string Meter,
    string Instrument,
    string? Unit,
    double Value,
    IReadOnlyDictionary<string, object?> Tags
);
