namespace NetEvolve.ForgeCMS.Tests.Unit.Settings;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Settings;
using NetEvolve.ForgeCMS.Tests.Unit.Admin.Content;
using NetEvolve.ForgeCMS.Tests.Unit.Audit;

public class SiteSettingsHostDefaultsTests
{
    private sealed class ListLogger : ILoggerProvider, ILogger
    {
        public List<string> Messages { get; } = [];

        public ILogger CreateLogger(string categoryName) => this;

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter
        ) => Messages.Add($"{logLevel}: {formatter(state, exception)}");

        public void Dispose() { }
    }

    private static ServiceProvider Build(ListLogger log, bool withConfiguration = true)
    {
        var services = new ServiceCollection().AddLogging(b => b.AddProvider(log));
        if (withConfiguration)
        {
            _ = services.AddSingleton<ISiteConfigurationProvider>(new FakeSiteConfigurationProvider());
        }

        _ = services.AddSingleton(new SampleSettings { Title = "Host title", Count = 7 });
        var builder = services.AddForgeCms().UseTempAuditDirectory();
        _ = builder.AddSiteSettings<SampleSettings>("sample");
        return services.BuildServiceProvider();
    }

    [Test]
    public async Task Fields_UnsetKeys_ShowHostDefaults(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var log = new ListLogger();
        await using var provider = Build(log);

        var fields = await provider.GetRequiredService<ISiteSettings>().GetFieldsAsync("sample", ct);

        _ = await Assert.That(fields!.Single(f => f.Name == "Title").Value).IsEqualTo("Host title");
        _ = await Assert.That(fields!.Single(f => f.Name == "Count").Value).IsEqualTo("7");
    }

    [Test]
    public async Task Save_Partial_ValidatesTheMergedObject(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var log = new ListLogger();
        await using var provider = Build(log);
        var settings = provider.GetRequiredService<ISiteSettings>();

        var result = await settings.SaveAsync("sample", new Dictionary<string, string?> { ["Count"] = "4" }, ct);

        _ = await Assert.That(result.IsValid).IsTrue();
        var saved = await provider.GetRequiredService<ISiteSettings<SampleSettings>>().GetAsync(ct);
        _ = await Assert.That(saved.Title).IsEqualTo("Host title");
        _ = await Assert.That(saved.Count).IsEqualTo(4);
    }

    [Test]
    public async Task NoConfigurationProvider_UsesDefaults_AndLogsOnce(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var log = new ListLogger();
        await using var provider = Build(log, withConfiguration: false);
        var settings = provider.GetRequiredService<ISiteSettings>();

        var first = await settings.GetFieldsAsync("sample", ct);
        _ = await settings.GetFieldsAsync("sample", ct);

        _ = await Assert.That(first!.Single(f => f.Name == "Title").Value).IsEqualTo("Host title");
        _ = await Assert
            .That(
                log.Messages.Count(m =>
                    m.StartsWith("Information", StringComparison.Ordinal)
                    && m.Contains("ISiteConfigurationProvider", StringComparison.Ordinal)
                )
            )
            .IsEqualTo(1);
    }
}
