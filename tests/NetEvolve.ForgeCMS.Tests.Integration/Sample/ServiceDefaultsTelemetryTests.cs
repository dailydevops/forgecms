namespace NetEvolve.ForgeCMS.Tests.Integration.Sample;

using System.Collections.Concurrent;
using System.Diagnostics;
using global::ForgeCMS.ServiceDefaults;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using OpenTelemetry;
using OpenTelemetry.Logs;
using OpenTelemetry.Trace;

public class ServiceDefaultsTelemetryTests
{
    private const string ProbeSource = "ForgeCMS.Tests.ServiceDefaultsProbe";

    // Synthetic marker: stands for a visitor's search text. Unique per run, so no other request can carry it.
    private static string NewMarker() => $"SyntheticSearchMarker{Guid.NewGuid():N}";

    // Microsoft.AspNetCore and System.Net.Http are process-wide sources: every host of the process hears
    // every request. Both exporters therefore keep only the data of the trace of the test's own request.
    // RedactUrlQueryProcessor of another host mutates the one Activity instance all hosts of the process share,
    // and the order against this host's exporter is not defined. The control probe (no service defaults in this
    // host) therefore keeps a copy of the tags taken when the span starts, before any span can end.
    private sealed class StartTags(
        ActivityTraceId traceId,
        ConcurrentDictionary<ActivitySpanId, List<KeyValuePair<string, object?>>> tags
    ) : BaseProcessor<Activity>
    {
        public override void OnStart(Activity data)
        {
            if (data.TraceId == traceId)
            {
                tags[data.SpanId] = [.. data.TagObjects];
            }
        }
    }

    private sealed class SpanExporter(
        List<string> sink,
        ActivityTraceId traceId,
        ConcurrentDictionary<ActivitySpanId, List<KeyValuePair<string, object?>>>? startTags
    ) : BaseExporter<Activity>
    {
        public override ExportResult Export(in Batch<Activity> batch)
        {
            foreach (var activity in batch)
            {
                if (activity.TraceId != traceId)
                {
                    continue;
                }

                lock (sink)
                {
                    foreach (var tag in activity.TagObjects)
                    {
                        sink.Add($"{activity.Source.Name}|{tag.Key}={tag.Value}");
                    }

                    if (startTags is not null && startTags.TryRemove(activity.SpanId, out var atStart))
                    {
                        foreach (var tag in atStart)
                        {
                            sink.Add($"{activity.Source.Name}|{tag.Key}={tag.Value}");
                        }
                    }
                }
            }

            return ExportResult.Success;
        }
    }

    private sealed class LogExporter(List<string> sink, ActivityTraceId traceId) : BaseExporter<LogRecord>
    {
        public override ExportResult Export(in Batch<LogRecord> batch)
        {
            foreach (var record in batch)
            {
                if (record.TraceId != traceId)
                {
                    continue;
                }

                var lines = new List<string> { $"{record.CategoryName}|{record.FormattedMessage}|{record.Body}" };
                if (record.Attributes is not null)
                {
                    foreach (var a in record.Attributes)
                    {
                        lines.Add($"attr {a.Key}={a.Value}");
                    }
                }

                record.ForEachScope(
                    static (scope, l) =>
                    {
                        foreach (var s in scope)
                        {
                            l.Add($"scope {s.Key}={s.Value}");
                        }
                    },
                    lines
                );
                lock (sink)
                {
                    sink.AddRange(lines);
                }
            }

            return ExportResult.Success;
        }
    }

    private static async Task<(List<string> Spans, List<string> Logs)> RunAsync(
        string marker,
        bool withServiceDefaults,
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        // The own root activity gives the request a trace id known up front; HttpClient propagates it
        // to the server through the traceparent header.
        using var probeSource = new ActivitySource(ProbeSource);
        var spans = new List<string>();
        var logs = new List<string>();
        var traceId = ActivityTraceId.CreateRandom();
        var startTags = new ConcurrentDictionary<ActivitySpanId, List<KeyValuePair<string, object?>>>();
        var builder = WebApplication.CreateBuilder();
        builder.Configuration["urls"] = "http://127.0.0.1:0";
        if (withServiceDefaults)
        {
            _ = builder.AddServiceDefaults();
        }

        // Registered after AddServiceDefaults, so these exporters run behind its processors.
        _ = builder.Logging.AddOpenTelemetry(o =>
            o.AddProcessor(new SimpleLogRecordExportProcessor(new LogExporter(logs, traceId)))
        );
        _ = builder
            .Services.AddOpenTelemetry()
            .WithTracing(t =>
                t.AddSource("Microsoft.AspNetCore", "System.Net.Http", ProbeSource)
                    .AddProcessor(new StartTags(traceId, startTags))
                    .AddProcessor(
                        new SimpleActivityExportProcessor(
                            new SpanExporter(spans, traceId, withServiceDefaults ? null : startTags)
                        )
                    )
            );

        await using var app = builder.Build();
        _ = app.MapGet("/search", () => "ok");
        await app.StartAsync(cancellationToken);
        var address = app
            .Services.GetRequiredService<Microsoft.AspNetCore.Hosting.Server.IServer>()
            .Features.Get<IServerAddressesFeature>()!
            .Addresses.First();

        // Start the root with the pre-chosen trace id, so the exporters can select the own request.
        using var root = probeSource.StartActivity(
            "probe",
            ActivityKind.Internal,
            new ActivityContext(traceId, ActivitySpanId.CreateRandom(), ActivityTraceFlags.Recorded),
            tags: null
        );
        using var http = new HttpClient();
        _ = await http.GetStringAsync(new Uri($"{address}/search?q={marker}&page=2"), cancellationToken);

        // The server span ends after the response is sent and the logs are exported asynchronously to the
        // response: wait for the own server span, the own client span and the own request log record.
        var deadline = DateTime.UtcNow.AddSeconds(15);
        // Without the service defaults the request line carries the marker: wait for it. With them the request
        // lines are skipped by design, so no own log record exists to wait for.
        bool LogReady() => withServiceDefaults || Has(logs, l => l.Contains(marker, StringComparison.Ordinal));
        bool Complete() => Has(spans, IsServerSpan) && Has(spans, IsClientSpan) && LogReady();
        while (DateTime.UtcNow < deadline && !Complete())
        {
            await Task.Delay(25, cancellationToken);
        }

        if (!Complete())
        {
            throw new TimeoutException(
                $"Own telemetry incomplete after 15 s: server span={Has(spans, IsServerSpan)}, "
                    + $"client span={Has(spans, IsClientSpan)}, request log={LogReady()}."
            );
        }

        await app.StopAsync(cancellationToken);
        return (spans, logs);
    }

    private static bool IsServerSpan(string s) => s == "Microsoft.AspNetCore|url.path=/search";

    private static bool IsClientSpan(string s) => s.StartsWith("System.Net.Http|url.full=", StringComparison.Ordinal);

    private static bool Has(List<string> sink, Func<string, bool> predicate)
    {
        lock (sink)
        {
            return sink.Any(predicate);
        }
    }

    [Test]
    public async Task Probe_WithoutServiceDefaults_ExportsTheMarker(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var marker = NewMarker();
        var (spans, logs) = await RunAsync(marker, false, cancellationToken);

        _ = await Assert.That(spans.Any(s => s.Contains($"url.query=q={marker}", StringComparison.Ordinal))).IsTrue();
        _ = await Assert.That(logs.Any(l => l.Contains(marker, StringComparison.Ordinal))).IsTrue();
    }

    [Test]
    public async Task AddServiceDefaults_ExportsTheMarkerInNoSpanAttributeAndNoLog(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var marker = NewMarker();
        var (spans, logs) = await RunAsync(marker, true, cancellationToken);

        _ = await Assert.That(spans).IsNotEmpty();
        _ = await Assert.That(spans.Any(s => s.Contains(marker, StringComparison.Ordinal))).IsFalse();
        _ = await Assert.That(logs.Any(l => l.Contains(marker, StringComparison.Ordinal))).IsFalse();
        _ = await Assert.That(spans).Contains("Microsoft.AspNetCore|url.query=[redacted]");
        // The HttpClient span of the request itself already carries url.full with the query masked by .NET.
        _ = await Assert
            .That(
                spans.Any(s =>
                    s.StartsWith("System.Net.Http|url.full=", StringComparison.Ordinal)
                    && s.EndsWith("/search?*", StringComparison.Ordinal)
                )
            )
            .IsTrue();
    }
}
