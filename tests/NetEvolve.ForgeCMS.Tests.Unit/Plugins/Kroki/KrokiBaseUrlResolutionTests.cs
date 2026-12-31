namespace NetEvolve.ForgeCMS.Tests.Unit.Plugins.Kroki;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NetEvolve.ForgeCMS.Hosting;
using NetEvolve.ForgeCMS.Plugins.Diagrams.Kroki;

public class KrokiBaseUrlResolutionTests
{
    private const string Key = "services:kroki:http:0";

    private sealed class Warnings : ILoggerProvider, ILogger
    {
        public int Count { get; private set; }

        public ILogger CreateLogger(string categoryName) => this;

        public void Dispose() { }

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter
        )
        {
            if (logLevel == LogLevel.Warning)
            {
                Count++;
            }
        }
    }

    private static (Uri BaseUrl, int Warnings) Resolve(string? configured, Action<KrokiOptions>? configure = null)
    {
        using var log = new Warnings();
        var services = new ServiceCollection();
        _ = services.AddLogging(l => l.AddProvider(log));
        if (configured is not null)
        {
            _ = services.AddSingleton<IConfiguration>(
                new ConfigurationBuilder()
                    .AddInMemoryCollection(new Dictionary<string, string?> { [Key] = configured })
                    .Build()
            );
        }

        _ = new ForgeCmsBuilder(services).AddKroki(configure);
        using var provider = services.BuildServiceProvider();
        var first = provider.GetRequiredService<KrokiOptions>().BaseUrl;
        _ = provider.GetRequiredService<KrokiOptions>();
        return (first, log.Count);
    }

    [Test]
    public async Task BaseUrl_ExplicitWinsOverConfiguration(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var (url, warnings) = Resolve("http://localhost:1234", o => o.BaseUrl = new Uri("http://explicit:9"));
        _ = await Assert.That(url).IsEqualTo(new Uri("http://explicit:9"));
        _ = await Assert.That(warnings).IsEqualTo(0);
    }

    [Test]
    public async Task BaseUrl_ConfigurationKeyWinsOverDefault(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var (url, warnings) = Resolve("http://localhost:1234");
        _ = await Assert.That(url).IsEqualTo(new Uri("http://localhost:1234"));
        _ = await Assert.That(warnings).IsEqualTo(0);
    }

    [Test]
    [Arguments(null)]
    [Arguments("not a uri")]
    public async Task BaseUrl_WithoutUsableSetting_KeepsDefaultAndWarnsOnce(
        string? configured,
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        var (url, warnings) = Resolve(configured);
        _ = await Assert.That(url).IsEqualTo(new Uri("http://kroki"));
        _ = await Assert.That(warnings).IsEqualTo(1);
    }
}
