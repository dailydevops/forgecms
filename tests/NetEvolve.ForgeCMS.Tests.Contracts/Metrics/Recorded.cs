namespace NetEvolve.ForgeCMS.Tests.Contracts.Metrics;

/// <summary>One measurement a <see cref="MeterCollector"/> heard.</summary>
public sealed record Recorded(
    string Meter,
    string Instrument,
    string? Unit,
    double Value,
    IReadOnlyDictionary<string, object?> Tags
);
