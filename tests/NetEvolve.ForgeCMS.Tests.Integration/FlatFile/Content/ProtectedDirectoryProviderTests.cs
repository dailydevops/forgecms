namespace NetEvolve.ForgeCMS.Tests.Integration.FlatFile.Content;

using NetEvolve.ForgeCMS.Tests.Integration.Audit;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using NetEvolve.ForgeCMS;
using NetEvolve.ForgeCMS.Abstractions.Storage;
using NetEvolve.ForgeCMS.FlatFile.Content;
using NetEvolve.ForgeCMS.Tests.Contracts.Storage;

public class ProtectedDirectoryProviderTests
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
        IHostEnvironment? environment = null,
        int registrations = 1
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

        for (var i = 0; i < registrations; i++)
        {
            _ = services.AddForgeCms().UseTempAuditDirectory().AddFlatFileStore(configure);
        }

        return services.BuildServiceProvider();
    }

    [Test]
    public async Task RootFromCode_IsReturned()
    {
        using var fixture = new FlatFileFixture();
        using var provider = Provider(o => o.ContentRoot = fixture.Root);

        var result = provider.GetServices<IProtectedDirectoryProvider>().Single().GetProtectedDirectories();

        _ = await Assert.That(result.Single()).IsEqualTo(Path.GetFullPath(fixture.Root));
    }

    [Test]
    public async Task RootFromConfiguration_IsReturned()
    {
        using var fixture = new FlatFileFixture();
        using var provider = Provider(null, [new("ForgeCms:ContentRoot", fixture.Root)]);

        var result = provider.GetServices<IProtectedDirectoryProvider>().Single().GetProtectedDirectories();

        _ = await Assert.That(result.Single()).IsEqualTo(Path.GetFullPath(fixture.Root));
    }

    [Test]
    public async Task RelativeRoot_StartsAtTheSameBaseAsTheStore()
    {
        using var fixture = new FlatFileFixture();
        var parent = Path.GetDirectoryName(fixture.Root)!;
        using var provider = Provider(
            o => o.ContentRoot = Path.GetRelativePath(parent, fixture.Root),
            environment: new FakeEnvironment(parent)
        );

        var result = provider.GetRequiredService<IProtectedDirectoryProvider>().GetProtectedDirectories();

        _ = await Assert.That(result.Single()).IsEqualTo(provider.GetRequiredService<PathGuard>().Root);
        _ = await Assert.That(result.Single()).IsEqualTo(Path.GetFullPath(fixture.Root));
    }

    [Test]
    public async Task RootBehindSymbolicLink_ReturnsTheRealPath()
    {
        if (OperatingSystem.IsWindows())
        {
            Skip.Test("Creating symbolic links needs privileges on Windows.");
            return;
        }

        using var fixture = new FlatFileFixture();
        var link = Path.Combine(Path.GetTempPath(), "forgecms-link-" + Guid.NewGuid().ToString("N"));
        _ = Directory.CreateSymbolicLink(link, fixture.Root);
        try
        {
            using var provider = Provider(o => o.ContentRoot = link);

            var result = provider.GetRequiredService<IProtectedDirectoryProvider>().GetProtectedDirectories();

            _ = await Assert.That(result.Single()).IsEqualTo(Path.GetFullPath(fixture.Root));
            _ = await Assert.That(result.Single()).IsEqualTo(provider.GetRequiredService<PathGuard>().Root);
        }
        finally
        {
            Directory.Delete(link);
        }
    }

    [Test]
    public async Task MissingRoot_ThrowsTheSameErrorAsTheStore()
    {
        var missing = Path.Combine(Path.GetTempPath(), "forgecms-missing-" + Guid.NewGuid().ToString("N"));
        using var provider = Provider(o => o.ContentRoot = missing);

        var ex = Assert.Throws<OptionsValidationException>(() =>
            _ = provider.GetRequiredService<IProtectedDirectoryProvider>()
        );

        _ = await Assert.That(ex.Message).Contains("does not exist");
    }

    [Test]
    public async Task RegisteringTwice_KeepsOneProvider()
    {
        using var fixture = new FlatFileFixture();
        using var provider = Provider(o => o.ContentRoot = fixture.Root, registrations: 2);

        _ = await Assert.That(provider.GetServices<IProtectedDirectoryProvider>().Count()).IsEqualTo(1);
    }

    [Test]
    public async Task OtherProviders_CanBeRegisteredAlongside()
    {
        using var fixture = new FlatFileFixture();
        var services = new ServiceCollection();
        _ = services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
        _ = services.AddLogging();
        _ = services.AddForgeCms().UseTempAuditDirectory().AddFlatFileStore(o => o.ContentRoot = fixture.Root);
        _ = services.AddSingleton<IProtectedDirectoryProvider, InMemoryProtectedDirectoryProvider>();
        using var provider = services.BuildServiceProvider();

        _ = await Assert.That(provider.GetServices<IProtectedDirectoryProvider>().Count()).IsEqualTo(2);
    }
}
