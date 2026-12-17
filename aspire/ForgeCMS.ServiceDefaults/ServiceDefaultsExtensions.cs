namespace ForgeCMS.ServiceDefaults;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;

/// <summary>Shared defaults of the ForgeCMS hosts: OpenTelemetry, health checks, service discovery and HTTP resilience.</summary>
public static class ServiceDefaultsExtensions
{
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

        // The ASP.NET Core, Kestrel and HttpClient runtimes publish their own sources and meters; naming them needs no instrumentation package.
        // ponytail: no OTLP exporter (package not pinned), so nothing leaves the process; add OpenTelemetry.Exporter.OpenTelemetryProtocol and call UseOtlpExporter() to feed the Aspire dashboard.
        _ = builder
            .Services.AddOpenTelemetry()
            .WithMetrics(m =>
                m.AddMeter(
                    "Microsoft.AspNetCore.Hosting",
                    "Microsoft.AspNetCore.Server.Kestrel",
                    "Microsoft.AspNetCore.Routing",
                    "System.Net.Http",
                    "System.Net.NameResolution"
                )
            )
            .WithTracing(t =>
                t.AddSource(builder.Environment.ApplicationName, "Microsoft.AspNetCore", "System.Net.Http")
            );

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
