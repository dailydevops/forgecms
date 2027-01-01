namespace NetEvolve.ForgeCMS.Tests.Unit.FlatFile.Settings;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Settings;
using NetEvolve.ForgeCMS.FlatFile.Configuration;
using NetEvolve.ForgeCMS.FlatFile.Content;
using NetEvolve.ForgeCMS.FlatFile.Settings;
using NetEvolve.ForgeCMS.Tests.Unit.Audit;
using NetEvolve.ForgeCMS.Tests.Unit.Settings;

public class BrokenSiteConfigurationSettingsTests
{
    private const string Site = "site:\n  title: T\n  baseUrl: https://example.org\n";
    private const string Broken = Site + "sample:\n  title: [unclosed\n";

    private static string Yaml(string title) => Site + $"sample:\n  title: {title}\n";

    private sealed class Host : IDisposable
    {
        private readonly TempDirectory _dir = new();
        private readonly ServiceProvider _provider;

        public Host()
        {
            File = Path.Combine(_dir.Path, "forgecms.yaml");
            System.IO.File.WriteAllText(File, Yaml("First"));
            var guard = new PathGuard(_dir.Path);
            Loader = new SiteConfigurationLoader(guard.Root, NullLogger<SiteConfigurationLoader>.Instance);
            Loader.Load();
            var services = new ServiceCollection().AddLogging();
            _ = services.AddSingleton<TimeProvider>(Time);
            _ = services.AddSingleton<ISiteConfigurationProvider>(Loader);
            _ = services.AddSingleton<ISiteSettingsStore>(_ => new FlatFileSiteSettingsStore(guard, Loader));
            _ = services.AddForgeCms().UseTempAuditDirectory().AddSiteSettings<SampleSettings>("sample");
            _provider = services.BuildServiceProvider();
        }

        public string File { get; }

        public FakeTimeProvider Time { get; } = new();

        public SiteConfigurationLoader Loader { get; }

        public ISiteSettings<SampleSettings> Accessor => _provider.GetRequiredService<ISiteSettings<SampleSettings>>();

        public ISiteSettings Service => _provider.GetRequiredService<ISiteSettings>();

        public void Dispose()
        {
            _provider.Dispose();
            _dir.Dispose();
        }
    }

    [Test]
    public async Task BrokenFile_BeforeTheFirstRead_ReturnsTheLastValidValues(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var host = new Host();
        await File.WriteAllTextAsync(host.File, Broken, ct);
        _ = host.Loader.Reload();

        var value = await host.Accessor.GetAsync(ct);

        _ = await Assert.That(value.Title).IsEqualTo("First");
        _ = await Assert
            .That(async () => await host.Service.GetAsync<SampleSettings>(ct))
            .Throws<InvalidOperationException>();
    }

    [Test]
    public async Task BrokenFile_AfterTheCacheExpired_ReturnsTheLastValidValues(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var host = new Host();
        _ = await host.Accessor.GetAsync(ct);
        await File.WriteAllTextAsync(host.File, Broken, ct);
        _ = host.Loader.Reload();
        host.Time.Advance(TimeSpan.FromMinutes(1));

        var value = await host.Accessor.GetAsync(ct);

        _ = await Assert.That(value.Title).IsEqualTo("First");
    }

    [Test]
    public async Task ReloadedConfiguration_IsVisibleBeforeTheCacheExpires(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var host = new Host();
        _ = await host.Accessor.GetAsync(ct);
        await File.WriteAllTextAsync(host.File, Yaml("Second"), ct);
        _ = host.Loader.Reload();

        var value = await host.Accessor.GetAsync(ct);

        _ = await Assert.That(value.Title).IsEqualTo("Second");
    }

    [Test]
    public async Task UnloadedConfiguration_ReturnsTheDefaults(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var dir = new TempDirectory();
        var loader = new SiteConfigurationLoader(dir.Path, NullLogger<SiteConfigurationLoader>.Instance);
        var services = new ServiceCollection().AddLogging();
        _ = services.AddSingleton<ISiteConfigurationProvider>(loader);
        _ = services.AddForgeCms().UseTempAuditDirectory().AddSiteSettings<SampleSettings>("sample");
        await using var provider = services.BuildServiceProvider();

        var value = await provider.GetRequiredService<ISiteSettings<SampleSettings>>().GetAsync(ct);

        _ = await Assert.That(value.Count).IsEqualTo(3);
    }
}
