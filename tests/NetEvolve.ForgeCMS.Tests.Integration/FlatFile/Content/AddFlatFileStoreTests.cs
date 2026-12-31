namespace NetEvolve.ForgeCMS.Tests.Integration.FlatFile.Content;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using NetEvolve.ForgeCMS;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Settings;
using NetEvolve.ForgeCMS.FlatFile.Configuration;
using NetEvolve.ForgeCMS.FlatFile.Content;
using NetEvolve.ForgeCMS.FlatFile.Settings;
using NetEvolve.ForgeCMS.Tests.Integration.Audit;

public class AddFlatFileStoreTests
{
    private sealed class FakeEnvironment(string contentRoot) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Test";

        public string ApplicationName { get; set; } = "Test";

        public string ContentRootPath { get; set; } = contentRoot;

        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    private static ServiceProvider Provider(
        Action<FlatFileOptions>? configure,
        IEnumerable<KeyValuePair<string, string?>>? settings = null,
        IHostEnvironment? environment = null
    )
    {
        var services = new ServiceCollection();
        _ = services.AddSingleton<IConfiguration>(
            new ConfigurationBuilder().AddInMemoryCollection(settings ?? []).Build()
        );
        _ = services.AddLogging();
        if (environment is not null)
        {
            _ = services.AddSingleton(environment);
        }

        _ = services.AddForgeCms().UseTempAuditDirectory().AddFlatFileStore(configure);
        return services.BuildServiceProvider();
    }

    [Test]
    public async Task Defaults_MatchTheConcept()
    {
        var options = new FlatFileOptions();

        _ = await Assert.That(options.ContentRoot).IsEqualTo("content");
        _ = await Assert.That(options.WatchForChanges).IsTrue();
        _ = await Assert.That(options.WatchDebounce).IsEqualTo(TimeSpan.FromMilliseconds(200));
        _ = await Assert.That(options.MaxDegreeOfParallelism).IsEqualTo(Environment.ProcessorCount);
    }

    [Test]
    public async Task AddFlatFileStore_NullBuilder_Throws() =>
        _ = await Assert.That(() => FlatFileBuilderExtensions.AddFlatFileStore(null!)).Throws<ArgumentNullException>();

    [Test]
    public async Task Resolve_SettingsStore_IsFlatFileStoreAndWritesThrough(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var fixture = new FlatFileFixture();
        using var provider = Provider(o => o.ContentRoot = fixture.Root);

        var store = provider.GetRequiredService<ISiteSettingsStore>();
        await store.WriteAsync("seo", new Dictionary<string, object?> { ["robots"] = "noindex" }, cancellationToken);

        _ = await Assert.That(store).IsTypeOf<FlatFileSiteSettingsStore>();
        _ = await Assert.That((await store.ReadAsync("seo", cancellationToken))!["robots"]).IsEqualTo("noindex");
        _ = await Assert
            .That(provider.GetRequiredService<ISiteConfigurationProvider>().Current.Sections.ContainsKey("seo"))
            .IsTrue();
    }

    [Test]
    public async Task Resolve_RegistersLoaderAndStoreAsSingletons()
    {
        using var fixture = new FlatFileFixture();
        using var provider = Provider(o => o.ContentRoot = fixture.Root);

        _ = await Assert
            .That(provider.GetRequiredService<ISiteConfigurationProvider>())
            .IsTypeOf<SiteConfigurationLoader>();
        _ = await Assert
            .That(provider.GetRequiredService<IContentStore>())
            .IsSameReferenceAs(provider.GetRequiredService<FlatFileContentStore>());
        _ = await Assert
            .That(provider.GetRequiredService<ISiteConfigurationProvider>().Current.Collections.Count)
            .IsEqualTo(2);
    }

    [Test]
    public async Task Options_AreBoundFromConfiguration()
    {
        using var fixture = new FlatFileFixture();
        using var provider = Provider(
            null,
            [new("ForgeCms:ContentRoot", fixture.Root), new("ForgeCms:WatchForChanges", "false")]
        );

        var options = provider.GetRequiredService<IOptions<FlatFileOptions>>().Value;

        _ = await Assert.That(options.ContentRoot).IsEqualTo(fixture.Root);
        _ = await Assert.That(options.WatchForChanges).IsFalse();
    }

    [Test]
    public async Task RelativeRoot_StartsAtTheApplicationContentRoot()
    {
        using var fixture = new FlatFileFixture();
        var relative = Path.GetRelativePath(Path.GetDirectoryName(fixture.Root)!, fixture.Root);
        using var provider = Provider(
            o => o.ContentRoot = relative,
            environment: new FakeEnvironment(Path.GetDirectoryName(fixture.Root)!)
        );

        _ = await Assert.That(provider.GetRequiredService<PathGuard>().Root).IsEqualTo(Path.GetFullPath(fixture.Root));
    }

    [Test]
    public async Task RelativeRoot_WithoutEnvironment_StartsAtTheApplicationBase()
    {
        var name = "forgecms-it-" + Guid.NewGuid().ToString("N");
        var root = Path.Combine(AppContext.BaseDirectory, name);
        _ = Directory.CreateDirectory(root);
        try
        {
            using var provider = Provider(o => o.ContentRoot = name);

            _ = await Assert.That(provider.GetRequiredService<PathGuard>().Root).IsEqualTo(root);
        }
        finally
        {
            Directory.Delete(root);
        }
    }

    [Test]
    public async Task Validation_MissingRoot_FailsOnFirstAccess()
    {
        using var provider = Provider(o =>
            o.ContentRoot = Path.Combine(Path.GetTempPath(), "forgecms-missing-" + Guid.NewGuid().ToString("N"))
        );

        var ex = Assert.Throws<OptionsValidationException>(() =>
            _ = provider.GetRequiredService<IOptions<FlatFileOptions>>().Value
        );

        _ = await Assert.That(ex.Message).Contains("does not exist");
    }

    [Test]
    public async Task Validation_EmptyRootBadParallelismNegativeDebounce_AllReported()
    {
        using var provider = Provider(o =>
        {
            o.ContentRoot = " ";
            o.MaxDegreeOfParallelism = 0;
            o.WatchDebounce = TimeSpan.FromSeconds(-1);
        });

        var ex = Assert.Throws<OptionsValidationException>(() =>
            _ = provider.GetRequiredService<IOptions<FlatFileOptions>>().Value
        );

        _ = await Assert.That(ex.Failures.Count()).IsEqualTo(3);
    }

    [Test]
    public async Task Validation_UnreadableRoot_Fails()
    {
        if (OperatingSystem.IsWindows() || Environment.UserName == "root")
        {
            Skip.Test("File permissions cannot make a directory unreadable here.");
            return;
        }

        using var fixture = new FlatFileFixture();
        File.SetUnixFileMode(fixture.Root, UnixFileMode.None);
        try
        {
            using var provider = Provider(o => o.ContentRoot = fixture.Root);

            var ex = Assert.Throws<OptionsValidationException>(() =>
                _ = provider.GetRequiredService<IOptions<FlatFileOptions>>().Value
            );

            _ = await Assert.That(ex.Message).Contains("not readable");
        }
        finally
        {
            File.SetUnixFileMode(
                fixture.Root,
                UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute
            );
        }
    }

    [Test]
    public async Task Resolve_InvalidSiteConfiguration_FailsTheStart()
    {
        using var fixture = new FlatFileFixture("site: [broken");
        using var provider = Provider(o => o.ContentRoot = fixture.Root);

        _ = await Assert.That(() => provider.GetRequiredService<IContentStore>()).Throws<SiteConfigurationException>();
    }
}
