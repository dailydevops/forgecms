namespace NetEvolve.ForgeCMS.Tests.Unit.Audit;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NetEvolve.ForgeCMS.Abstractions.Storage;
using NetEvolve.ForgeCMS.Audit;
using NetEvolve.ForgeCMS.Export;

/// <summary>The audit directory is mandatory and must not lie in a place the site serves or writes to.</summary>
public sealed class AuditStartupTests : IDisposable
{
    private readonly TempDirectory _work = new();

    public void Dispose() => _work.Dispose();

    private string ContentRoot => Path.Combine(_work.Path, "app");

    private sealed class FakeEnvironment(string contentRoot) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Production";
        public string ApplicationName { get; set; } = "Test";
        public string ContentRootPath { get; set; } = contentRoot;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    private sealed class FixedProvider(params string[] directories) : IProtectedDirectoryProvider
    {
        public IReadOnlyCollection<string> GetProtectedDirectories() => directories;
    }

    private AuditStartup NewStartup(
        string? directory,
        Action<ForgeCmsOptions>? configure = null,
        params IProtectedDirectoryProvider[] others
    )
    {
        _ = Directory.CreateDirectory(ContentRoot);
        var options = new ForgeCmsOptions();
        options.Audit.DataDirectory = directory;
        configure?.Invoke(options);
        var services = new ServiceCollection();
        _ = services
            .AddSingleton<IHostEnvironment>(new FakeEnvironment(ContentRoot))
            .AddSingleton<IConfiguration>(new ConfigurationBuilder().Build())
            .AddSingleton(Options.Create(options));
        foreach (var other in others)
        {
            _ = services.AddSingleton(other);
        }

        var provider = services.BuildServiceProvider();
        var store = new FileAuditStore(
            Options.Create(options),
            TimeProvider.System,
            NullLogger<FileAuditStore>.Instance
        );
        return new AuditStartup(Options.Create(options), store, provider);
    }

    private static string NewOutside() =>
        Path.Combine(Path.GetTempPath(), "forgecms-auditfs-outside-" + Guid.NewGuid().ToString("N"));

    [Test]
    [Arguments(null)]
    [Arguments("")]
    [Arguments("   ")]
    public async Task Start_WithoutADirectory_FailsWithAClearMessage(string? directory, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var startup = NewStartup(directory);

        var exception = await Assert
            .That(async () => await startup.StartAsync(default))
            .Throws<InvalidOperationException>();

        _ = await Assert.That(exception!.Message).Contains("Audit.DataDirectory");
        _ = await Assert.That(exception.Message).Contains("audit log");
    }

    [Test]
    public async Task Start_WithAStoreThatWritesNoFiles_NeedsNoDirectory(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var options = new ForgeCmsOptions();
        await using var provider = new ServiceCollection().BuildServiceProvider();

        await new AuditStartup(Options.Create(options), new InMemoryAuditStore(), provider).StartAsync(ct);
    }

    [Test]
    public async Task Start_WithAStoreThatWritesNoFiles_StillRejectsAWrongRetention(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var options = new ForgeCmsOptions();
        options.Audit.RetentionMonths = 0;
        await using var provider = new ServiceCollection().BuildServiceProvider();

        _ = await Assert
            .That(async () =>
                await new AuditStartup(Options.Create(options), new InMemoryAuditStore(), provider).StartAsync(ct)
            )
            .Throws<InvalidOperationException>();
    }

    [Test]
    public async Task Start_WithAFreshDirectory_CreatesItAndPassesTheCheck(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var directory = Path.Combine(NewOutside(), "audit");
        try
        {
            await NewStartup(directory).StartAsync(default);

            _ = await Assert.That(Directory.Exists(directory)).IsTrue();
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(directory)!, true);
        }
    }

    [Test]
    public async Task Start_InsideTheContentRoot_Fails(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var startup = NewStartup(Path.Combine(ContentRoot, "audit"));

        _ = await Assert.That(async () => await startup.StartAsync(default)).Throws<ArgumentException>();
    }

    [Test]
    public async Task Start_ContainingTheContentRoot_Fails(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var startup = NewStartup(_work.Path);

        _ = await Assert.That(async () => await startup.StartAsync(default)).Throws<ArgumentException>();
    }

    [Test]
    public async Task Start_InsideTheWebRoot_Fails(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var startup = NewStartup(Path.Combine(ContentRoot, "wwwroot", "audit"));

        _ = await Assert.That(async () => await startup.StartAsync(default)).Throws<ArgumentException>();
    }

    [Test]
    public async Task Start_InsideTheStaticOnDemandDirectory_Fails(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var cache = NewOutside();
        var startup = NewStartup(Path.Combine(cache, "audit"), o => o.StaticOnDemand.Directory = cache);

        _ = await Assert.That(async () => await startup.StartAsync(default)).Throws<ArgumentException>();
    }

    [Test]
    public async Task Start_InsideAStoreDirectory_Fails(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var store = NewOutside();
        var startup = NewStartup(Path.Combine(store, "audit"), null, new FixedProvider(store));

        _ = await Assert.That(async () => await startup.StartAsync(default)).Throws<ArgumentException>();
    }

    [Test]
    public async Task Start_ThroughASymbolicLink_Fails(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var real = Directory.CreateDirectory(Path.Combine(_work.Path, "real")).FullName;
        var link = Path.Combine(_work.Path, "link");
        _ = Directory.CreateSymbolicLink(link, real);
        var startup = NewStartup(Path.Combine(link, "audit"));

        _ = await Assert.That(async () => await startup.StartAsync(default)).Throws<ArgumentException>();
    }

    [Test]
    [Arguments(0)]
    [Arguments(-1)]
    [Arguments(1201)]
    public async Task Start_WithAnInvalidRetention_Fails(int months, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var directory = Path.Combine(NewOutside(), "audit");
        var startup = NewStartup(directory, o => o.Audit.RetentionMonths = months);

        _ = await Assert.That(async () => await startup.StartAsync(default)).Throws<InvalidOperationException>();
    }

    [Test]
    public async Task OtherTargets_InsideOrAboveTheAuditDirectory_AreRefusedByTheSharedCheck(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var audit = Path.Combine(NewOutside(), "audit");
        var provider = NewProvider(audit);

        foreach (var target in new[] { Path.Combine(audit, "site"), audit, Path.GetDirectoryName(audit)! })
        {
            _ = await Assert
                .That(() =>
                    OutputDirectoryGuard.Validate(
                        target,
                        "output directory",
                        "The export",
                        provider.GetRequiredService<IConfiguration>(),
                        provider.GetRequiredService<IHostEnvironment>(),
                        provider,
                        "directory"
                    )
                )
                .Throws<ArgumentException>();
        }
    }

    private ServiceProvider NewProvider(string auditDirectory)
    {
        var options = new ForgeCmsOptions();
        options.Audit.DataDirectory = auditDirectory;
        return new ServiceCollection()
            .AddSingleton<IHostEnvironment>(new FakeEnvironment(ContentRoot))
            .AddSingleton<IConfiguration>(new ConfigurationBuilder().Build())
            .AddSingleton(Options.Create(options))
            .AddSingleton<IProtectedDirectoryProvider>(new FixedProvider())
            .BuildServiceProvider();
    }

    [Test]
    public async Task StopAsync_Completes(CancellationToken ct) => await NewStartup(null).StopAsync(ct);
}
