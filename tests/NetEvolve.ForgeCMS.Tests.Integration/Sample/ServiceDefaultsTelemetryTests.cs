namespace NetEvolve.ForgeCMS.Tests.Integration.Sample;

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
    // Synthetic marker: stands for a visitor's search text.
    private const string Marker = "SyntheticSearchMarker7431";

    private sealed class SpanExporter(List<string> sink) : BaseExporter<Activity>
    {
        public override ExportResult Export(in Batch<Activity> batch)
        {
            foreach (var activity in batch)
            {
                lock (sink)
                {
                    foreach (var tag in activity.TagObjects)
                    {
                        sink.Add($"{activity.Source.Name}|{tag.Key}={tag.Value}");
                    }
                }
            }

            return ExportResult.Success;
        }
    }

    private sealed class LogExporter(List<string> sink) : BaseExporter<LogRecord>
    {
        public override ExportResult Export(in Batch<LogRecord> batch)
        {
            foreach (var record in batch)
            {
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
        bool withServiceDefaults,
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        var spans = new List<string>();
        var logs = new List<string>();
        var builder = WebApplication.CreateBuilder();
        builder.Configuration["urls"] = "http://127.0.0.1:0";
        if (withServiceDefaults)
        {
            _ = builder.AddServiceDefaults();
        }

        // Registered after AddServiceDefaults, so these exporters run behind its processors.
        _ = builder.Logging.AddOpenTelemetry(o =>
            o.AddProcessor(new SimpleLogRecordExportProcessor(new LogExporter(logs)))
        );
        _ = builder
            .Services.AddOpenTelemetry()
            .WithTracing(t =>
                t.AddSource("Microsoft.AspNetCore", "System.Net.Http")
                    .AddProcessor(new SimpleActivityExportProcessor(new SpanExporter(spans)))
            );

        await using var app = builder.Build();
        _ = app.MapGet("/search", () => "ok");
        await app.StartAsync(cancellationToken);
        var address = app
            .Services.GetRequiredService<Microsoft.AspNetCore.Hosting.Server.IServer>()
            .Features.Get<IServerAddressesFeature>()!
            .Addresses.First();

        using var http = new HttpClient();
        _ = await http.GetStringAsync(new Uri($"{address}/search?q={Marker}&page=2"), cancellationToken);
        // The server span ends after the response is sent: wait until it is exported.
        var deadline = DateTime.UtcNow.AddSeconds(15);
        while (DateTime.UtcNow < deadline)
        {
            lock (spans)
            {
                if (spans.Contains("Microsoft.AspNetCore|url.path=/search"))
                {
                    break;
                }
            }

            await Task.Delay(25, cancellationToken);
        }

        await app.StopAsync(cancellationToken);
        return (spans, logs);
    }

    [Test]
    public async Task Probe_WithoutServiceDefaults_ExportsTheMarker(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var (spans, logs) = await RunAsync(false, cancellationToken);

        _ = await Assert.That(spans.Any(s => s.Contains($"url.query=q={Marker}", StringComparison.Ordinal))).IsTrue();
        _ = await Assert.That(logs.Any(l => l.Contains(Marker, StringComparison.Ordinal))).IsTrue();
    }

    [Test]
    public async Task AddServiceDefaults_ExportsTheMarkerInNoSpanAttributeAndNoLog(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var (spans, logs) = await RunAsync(true, cancellationToken);

        _ = await Assert.That(spans).IsNotEmpty();
        _ = await Assert.That(spans.Any(s => s.Contains(Marker, StringComparison.Ordinal))).IsFalse();
        _ = await Assert.That(logs.Any(l => l.Contains(Marker, StringComparison.Ordinal))).IsFalse();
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
