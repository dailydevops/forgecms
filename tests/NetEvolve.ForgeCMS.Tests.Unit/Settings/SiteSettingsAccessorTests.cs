namespace NetEvolve.ForgeCMS.Tests.Unit.Settings;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Settings;
using NetEvolve.ForgeCMS.Tests.Unit.Admin.Content;
using NetEvolve.ForgeCMS.Tests.Unit.Audit;

public class SiteSettingsAccessorTests
{
    private sealed class ThrowingStore : ISiteSettingsStore
    {
        public ValueTask<IReadOnlyDictionary<string, object?>?> ReadAsync(
            string section,
            CancellationToken cancellationToken = default
        ) => throw new InvalidOperationException("The store is down.");

        public ValueTask WriteAsync(
            string section,
            IReadOnlyDictionary<string, object?> values,
            CancellationToken cancellationToken = default
        ) => throw new InvalidOperationException("The store is down.");
    }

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

    private static ServiceProvider Provider(ListLogger log, ISiteSettingsStore? store = null)
    {
        var services = new ServiceCollection().AddLogging(b => b.AddProvider(log));
        _ = services.AddSingleton<ISiteConfigurationProvider>(new FakeSiteConfigurationProvider());
        var builder = services.AddForgeCms().UseTempAuditDirectory();
        _ = builder.AddSiteSettings<SampleSettings>("sample");
        if (store is not null)
        {
            _ = services.AddSingleton(store);
        }

        return services.BuildServiceProvider();
    }

    [Test]
    public async Task UnreadableStore_ReturnsDefaults_AndLogsAWarning(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var log = new ListLogger();
        await using var provider = Provider(log, new ThrowingStore());

        var value = await provider.GetRequiredService<ISiteSettings<SampleSettings>>().GetAsync(ct);

        _ = await Assert.That(value.Count).IsEqualTo(3);
        _ = await Assert
            .That(
                log.Messages.Any(m =>
                    m.StartsWith("Warning", StringComparison.Ordinal)
                    && m.Contains("cannot be read", StringComparison.Ordinal)
                )
            )
            .IsTrue();
    }

    [Test]
    public async Task NoHostInstance_UsesANewInstanceAsDefaults(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var log = new ListLogger();
        await using var provider = Provider(log);

        var value = await provider.GetRequiredService<ISiteSettings<SampleSettings>>().GetAsync(ct);

        _ = await Assert.That(value.Count).IsEqualTo(3);
        _ = await Assert.That(value.Title).IsEqualTo(string.Empty);
    }

    [Test]
    public async Task UnregisteredType_ReturnsDefaults_AndLogsTheReason(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var log = new ListLogger();
        await using var provider = Provider(log);

        var value = await provider.GetRequiredService<ISiteSettings<UnregisteredSettings>>().GetAsync(ct);

        _ = await Assert.That(value.Name).IsEqualTo("default");
        _ = await Assert
            .That(
                log.Messages.Any(m =>
                    m.StartsWith("Warning", StringComparison.Ordinal)
                    && m.Contains("is not registered", StringComparison.Ordinal)
                )
            )
            .IsTrue();
    }

    [Test]
    public async Task CanceledToken_Throws(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var log = new ListLogger();
        await using var provider = Provider(log);
        using var canceled = new CancellationTokenSource();
        await canceled.CancelAsync();

        var accessor = provider.GetRequiredService<ISiteSettings<SampleSettings>>();

        _ = await Assert.ThrowsAsync<OperationCanceledException>(async () => await accessor.GetAsync(canceled.Token));
    }

    [Test]
    public async Task SavedValues_AreReturnedByTheAccessor(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var log = new ListLogger();
        await using var provider = Provider(log);
        var service = provider.GetRequiredService<ISiteSettings>();
        _ = await service.SaveAsync(
            "sample",
            new Dictionary<string, string?>
            {
                ["Title"] = "Stored",
                ["Count"] = "4",
                ["Enabled"] = "false",
                ["Mode"] = "Slow",
            },
            ct
        );

        var value = await provider.GetRequiredService<ISiteSettings<SampleSettings>>().GetAsync(ct);

        _ = await Assert.That(value.Title).IsEqualTo("Stored");
        _ = await Assert.That(value.Count).IsEqualTo(4);
    }
}
