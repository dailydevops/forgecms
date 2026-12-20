namespace ForgeCMS.ServiceDefaults;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using OpenTelemetry;
using OpenTelemetry.Logs;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;

/// <summary>Shared defaults of the ForgeCMS hosts: OpenTelemetry, health checks, service discovery and HTTP resilience.</summary>
public static class ServiceDefaultsExtensions
{
    private const string OtlpEndpointKey = "OTEL_EXPORTER_OTLP_ENDPOINT";
    private const string HealthEndpointPath = "/health";
    private const string AlivenessEndpointPath = "/alive";

    /// <summary>Adds OpenTelemetry, the liveness health check, service discovery and a resilient default for every <see cref="HttpClient"/>.</summary>
    /// <typeparam name="TBuilder">The host builder type.</typeparam>
    /// <param name="builder">The host builder.</param>
    /// <returns>The same <paramref name="builder"/>.</returns>
    public static TBuilder AddServiceDefaults<TBuilder>(this TBuilder builder)
        where TBuilder : IHostApplicationBuilder
    {
        ArgumentNullException.ThrowIfNull(builder);

        _ = builder.Logging.AddOpenTelemetry(o =>
        {
            o.IncludeFormattedMessage = true;
            o.IncludeScopes = true;
        });

        // The request line of ASP.NET Core ("Request starting ... ?q=...") names the query, so it is not exported.
        // Only the OpenTelemetry provider is filtered; the console stays under the control of the host.
        _ = builder.Logging.AddFilter<OpenTelemetryLoggerProvider>(
            "Microsoft.AspNetCore.Hosting.Diagnostics",
            LogLevel.Warning
        );

        // The ASP.NET Core, Kestrel and HttpClient runtimes publish their own sources and meters; naming them needs no instrumentation package.
        var telemetry = builder
            .Services.AddOpenTelemetry()
            .WithMetrics(m =>
                m.AddMeter(
                    "Microsoft.AspNetCore.Hosting",
                    "Microsoft.AspNetCore.Server.Kestrel",
                    "Microsoft.AspNetCore.Routing",
                    "System.Net.Http",
                    "System.Net.NameResolution",
                    // The core and the FlatFile project; the wildcard form NetEvolve.ForgeCMS* subscribes to every ForgeCMS meter.
                    "NetEvolve.ForgeCMS",
                    "NetEvolve.ForgeCMS.FlatFile"
                )
            )
            .WithTracing(t =>
                t.AddProcessor(new RedactUrlQueryProcessor())
                    .AddSource(
                        builder.Environment.ApplicationName,
                        "Microsoft.AspNetCore",
                        "System.Net.Http",
                        // The core and the FlatFile project, named explicitly (no wildcard).
                        "NetEvolve.ForgeCMS",
                        "NetEvolve.ForgeCMS.FlatFile"
                    )
            );

        // Export only when a collector is configured (the Aspire AppHost sets the variable); otherwise nothing is sent.
        if (!string.IsNullOrWhiteSpace(builder.Configuration[OtlpEndpointKey]))
        {
            _ = telemetry.UseOtlpExporter();
        }

        _ = builder.Services.AddHealthChecks().AddCheck("self", () => HealthCheckResult.Healthy(), ["live"]);

        _ = builder.Services.AddServiceDiscovery();
        _ = builder.Services.ConfigureHttpClientDefaults(http =>
        {
            _ = http.AddStandardResilienceHandler();
            _ = http.AddServiceDiscovery();
        });

        return builder;
    }

    /// <summary>
    /// Maps <c>/health</c> (all checks) and <c>/alive</c> (checks tagged <c>live</c>) in <c>Development</c> only. Outside
    /// <c>Development</c> nothing is mapped: exposing health details is a decision of the deployment, not a default.
    /// </summary>
    /// <param name="app">The application.</param>
    /// <returns>The same <paramref name="app"/>.</returns>
    public static WebApplication MapDefaultEndpoints(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);

        if (app.Environment.IsDevelopment())
        {
            _ = app.MapHealthChecks(HealthEndpointPath);
            _ = app.MapHealthChecks(
                AlivenessEndpointPath,
                new HealthCheckOptions { Predicate = r => r.Tags.Contains("live") }
            );
        }

        return app;
    }
}
