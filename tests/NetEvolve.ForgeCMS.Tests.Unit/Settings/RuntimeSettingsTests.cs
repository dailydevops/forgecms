namespace NetEvolve.ForgeCMS.Tests.Unit.Settings;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Settings;
using NetEvolve.ForgeCMS.Abstractions.Templates;
using NetEvolve.ForgeCMS.Plugins.Comments.Giscus;
using NetEvolve.ForgeCMS.Tests.Unit.Admin.Content;
using NetEvolve.ForgeCMS.Tests.Unit.Audit;
using NetEvolve.ForgeCMS.Tests.Unit.ThemeDefault;

public class RuntimeSettingsTests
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

    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => Now;
    }

    private static void Valid(GiscusOptions o)
    {
        o.Repo = "example-org/example-repo";
        o.RepoId = "R_example";
        o.Category = "Announcements";
        o.CategoryId = "DIC_example";
    }

    private static ServiceProvider Provider(
        ListLogger? log = null,
        Clock? clock = null,
        ISiteSettingsStore? store = null
    )
    {
        var services = new ServiceCollection().AddLogging(b => b.AddProvider(log ?? new ListLogger()));
        _ = services.AddSingleton<ISiteConfigurationProvider>(new FakeSiteConfigurationProvider());
        _ = services.AddForgeCms().UseTempAuditDirectory().AddGiscus(Valid);
        if (store is not null)
        {
            _ = services.AddSingleton(store);
        }

        if (clock is not null)
        {
            _ = services.AddSingleton<TimeProvider>(clock);
        }

        return services.BuildServiceProvider();
    }

    [Test]
    public async Task NothingStored_ReturnsTheHostDefaults(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var provider = Provider();

        var options = await provider.GetRequiredService<ISiteSettings<GiscusOptions>>().GetAsync(ct);

        _ = await Assert.That(options.Repo).IsEqualTo("example-org/example-repo");
        _ = await Assert.That(options.PrivacyPolicyUrl.AbsoluteUri).IsEqualTo(GiscusOptions.DefaultPrivacyPolicyUrl);
    }

    [Test]
    public async Task SavedValue_AppliesWithoutRestart_AndUnsavedKeysKeepTheHostDefaults(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var provider = Provider();
        var accessor = provider.GetRequiredService<ISiteSettings<GiscusOptions>>();
        _ = await accessor.GetAsync(ct);

        var result = await provider
            .GetRequiredService<ISiteSettings>()
            .SaveAsync("giscus", new Dictionary<string, string?> { ["Theme"] = "dark" }, ct);
        var options = await accessor.GetAsync(ct);

        _ = await Assert.That(result.IsValid).IsTrue();
        _ = await Assert.That(options.Theme).IsEqualTo("dark");
        _ = await Assert.That(options.Repo).IsEqualTo("example-org/example-repo");
    }

    [Test]
    public async Task ChangeInTheStoreOutsideThisService_AppearsAfterTheTimeToLive(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var clock = new Clock();
        var store = new NetEvolve.ForgeCMS.Settings.InMemorySiteSettingsStore();
        await using var provider = Provider(clock: clock, store: store);
        var accessor = provider.GetRequiredService<ISiteSettings<GiscusOptions>>();
        _ = await accessor.GetAsync(ct);

        await store.WriteAsync("giscus", new Dictionary<string, object?> { ["Theme"] = "light" }, ct);
        var cached = await accessor.GetAsync(ct);
        clock.Now = clock.Now.AddMinutes(1);
        var fresh = await accessor.GetAsync(ct);

        _ = await Assert.That(cached.Theme).IsEqualTo("preferred_color_scheme");
        _ = await Assert.That(fresh.Theme).IsEqualTo("light");
    }

    [Test]
    public async Task InvalidStoredValue_FallsBackToDefaults_AndLogs(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var log = new ListLogger();
        var store = new NetEvolve.ForgeCMS.Settings.InMemorySiteSettingsStore();
        await store.WriteAsync("giscus", new Dictionary<string, object?> { ["Mapping"] = "number" }, ct);
        await using var provider = Provider(log, store: store);

        var options = await provider.GetRequiredService<ISiteSettings<GiscusOptions>>().GetAsync(ct);

        _ = await Assert.That(options.Mapping).IsEqualTo("pathname");
        _ = await Assert.That(log.Messages.Any(m => m.StartsWith("Warning", StringComparison.Ordinal))).IsTrue();
    }

    [Test]
    public async Task GiscusComments_RenderTheStoredValue_WithoutRestart(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var store = new NetEvolve.ForgeCMS.Settings.InMemorySiteSettingsStore();
        await store.WriteAsync(
            "giscus",
            new Dictionary<string, object?> { ["Repo"] = "example-org/stored-repo", ["ReactionsEnabled"] = false },
            ct
        );

        var html = await ThemeRender.SlotAsync(
            typeof(NetEvolve.ForgeCMS.Abstractions.Templates.Comments),
            new CommentsModel(new Uri("https://example.test/posts/first"), "First post", "en"),
            s =>
            {
                _ = s.AddSingleton<ISiteConfigurationProvider>(new FakeSiteConfigurationProvider());
                _ = new NetEvolve.ForgeCMS.Hosting.ForgeCmsBuilder(s).AddGiscus(Valid);
                _ = s.AddSingleton<ISiteSettingsStore>(store);
            }
        );

        _ = await Assert
            .That(html)
            .Contains("data-repo=\"example-org/stored-repo\"")
            .And.Contains("data-reactions-enabled=\"0\"")
            .And.Contains("data-repo-id=\"R_example\"");
    }
}
