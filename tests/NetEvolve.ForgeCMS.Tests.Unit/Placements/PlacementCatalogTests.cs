namespace NetEvolve.ForgeCMS.Tests.Unit.Placements;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NetEvolve.ForgeCMS.Abstractions.Hosting;
using NetEvolve.ForgeCMS.Abstractions.Placements;
using NetEvolve.ForgeCMS.Abstractions.Templates;
using NetEvolve.ForgeCMS.Tests.Unit.Audit;
using NetEvolve.ForgeCMS.Theming;

public class PlacementCatalogTests
{
    private sealed class PlacementTheme : IForgeTheme, IPlacementProvider
    {
        public ColorModes SupportedColorModes => ColorModes.Both;

        public void Configure(IForgeTemplateRegistry templates) { }

        public IEnumerable<Placement> GetPlacements()
        {
            yield return new Placement("zeta", new AspectRatio(4, 3), [100, 200]);
            yield return new Placement("card", new AspectRatio(16, 9), [320]);
        }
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

    private static ServiceProvider Provider(ListLogger log, Action<IForgeCmsBuilder>? configure = null)
    {
        var services = new ServiceCollection().AddLogging(b => b.AddProvider(log));
        var builder = services.AddForgeCms().UseTempAuditDirectory().AddForgeCmsTheme<PlacementTheme>();
        configure?.Invoke(builder);
        return services.BuildServiceProvider();
    }

    [Test]
    public async Task All_ThemePlacements_AreOrderedByName(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var log = new ListLogger();
        using var provider = Provider(log);

        var catalog = provider.GetRequiredService<IPlacementCatalog>();

        _ = await Assert.That(catalog.All.Select(p => p.Name).SequenceEqual(["card", "zeta"])).IsTrue();
    }

    [Test]
    public async Task TryGet_KnownAndUnknown_Resolves(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var log = new ListLogger();
        using var provider = Provider(log);
        var catalog = provider.GetRequiredService<IPlacementCatalog>();

        _ = await Assert.That(catalog.TryGet("card", out var card)).IsTrue();
        _ = await Assert.That(card!.AspectRatio).IsEqualTo(new AspectRatio(16, 9));
        _ = await Assert.That(catalog.TryGet("missing", out _)).IsFalse();
        _ = await Assert.That(catalog.TryGet("Card", out _)).IsFalse();
        _ = await Assert.That(() => catalog.TryGet(null!, out _)).Throws<ArgumentNullException>();
    }

    [Test]
    public async Task AddPlacement_NewName_IsAdded(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var log = new ListLogger();
        using var provider = Provider(log, b => b.AddPlacement(new Placement("banner", new AspectRatio(3, 1), [800])));

        var catalog = provider.GetRequiredService<IPlacementCatalog>();

        _ = await Assert.That(catalog.All.Select(p => p.Name).SequenceEqual(["banner", "card", "zeta"])).IsTrue();
        _ = await Assert.That(log.Messages.Any(m => m.StartsWith("Warning", StringComparison.Ordinal))).IsFalse();
    }

    [Test]
    public async Task AddPlacement_ExistingName_OverridesAndWarnsOnce(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var log = new ListLogger();
        using var provider = Provider(log, b =>
            b.AddPlacement(new Placement("card", new AspectRatio(1, 1), [50]))
                .AddPlacement(new Placement("card", new AspectRatio(2, 1), [60]))
        );

        var catalog = provider.GetRequiredService<IPlacementCatalog>();
        _ = catalog.All;

        _ = await Assert.That(catalog.TryGet("card", out var card)).IsTrue();
        _ = await Assert.That(card!.AspectRatio).IsEqualTo(new AspectRatio(2, 1));
        _ = await Assert.That(log.Messages.Count(m => m.Contains("'card'", StringComparison.Ordinal))).IsEqualTo(1);
    }

    [Test]
    public async Task All_ThemeWithoutProvider_IsEmpty(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var services = new ServiceCollection().AddLogging();
        _ = services.AddForgeCms().UseTempAuditDirectory().AddForgeCmsTheme<PlainTheme>();
        using var provider = services.BuildServiceProvider();

        _ = await Assert.That(provider.GetRequiredService<IPlacementCatalog>().All.Count).IsEqualTo(0);
    }

    private sealed class PlainTheme : IForgeTheme
    {
        public ColorModes SupportedColorModes => ColorModes.Light;

        public void Configure(IForgeTemplateRegistry templates) { }
    }

    [Test]
    public async Task AddPlacement_Null_Throws(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var builder = new ServiceCollection().AddForgeCms();

        _ = await Assert.That(() => builder.AddPlacement(null!)).Throws<ArgumentNullException>();
    }
}
