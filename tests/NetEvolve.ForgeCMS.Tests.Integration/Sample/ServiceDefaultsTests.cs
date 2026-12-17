namespace NetEvolve.ForgeCMS.Tests.Integration.Sample;

using global::ForgeCMS.ServiceDefaults;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

public class ServiceDefaultsTests
{
    private const string EndpointKey = "OTEL_EXPORTER_OTLP_ENDPOINT";

    private static int OtlpRegistrations(string? endpoint)
    {
        var builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings());
        if (endpoint is not null)
        {
            builder.Configuration[EndpointKey] = endpoint;
        }

        _ = builder.AddServiceDefaults();
        return builder.Services.Count(d =>
            (d.ServiceType.FullName?.Contains("Otlp", StringComparison.Ordinal) ?? false)
            || (d.ImplementationType?.FullName?.Contains("Otlp", StringComparison.Ordinal) ?? false)
        );
    }

    [Test]
    public async Task OtlpExporter_WithoutEndpoint_IsNotRegistered(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        _ = await Assert.That(OtlpRegistrations(null)).IsEqualTo(0);
        _ = await Assert.That(OtlpRegistrations(string.Empty)).IsEqualTo(0);
        _ = await Assert.That(OtlpRegistrations("   ")).IsEqualTo(0);
    }

    [Test]
    public async Task OtlpExporter_WithEndpoint_IsRegistered(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        _ = await Assert.That(OtlpRegistrations("http://localhost:4317")).IsGreaterThan(0);
    }
}
