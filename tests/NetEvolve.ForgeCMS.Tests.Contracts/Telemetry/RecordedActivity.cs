namespace NetEvolve.ForgeCMS.Tests.Contracts.Telemetry;

using System.Diagnostics;

/// <summary>One finished activity an <see cref="ActivityCollector"/> heard.</summary>
public sealed record RecordedActivity(
    string Source,
    string? Version,
    string Name,
    ActivityKind Kind,
    ActivityStatusCode Status,
    string? StatusDescription,
    string TraceId,
    string SpanId,
    string? ParentSpanId,
    DateTime StartUtc,
    TimeSpan Duration,
    IReadOnlyDictionary<string, object?> Tags,
    int EventCount
);
