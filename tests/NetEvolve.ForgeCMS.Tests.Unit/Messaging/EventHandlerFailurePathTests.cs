namespace NetEvolve.ForgeCMS.Tests.Unit.Messaging;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Messaging;
using NetEvolve.ForgeCMS.Tests.Unit.Audit;
using NetEvolve.ForgeCMS.Tests.Unit.Plugins;
using NetEvolve.Pulse.Extensibility;

/// <summary>The error entry for a failing event handler names the affected path when the event has one.</summary>
public sealed class EventHandlerFailurePathTests
{
    private sealed class FailingAssetHandler : IEventHandler<AssetChanged>
    {
        public Task HandleAsync(AssetChanged message, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("boom");
    }

    private sealed class FailingConfigurationHandler : IEventHandler<SiteConfigurationChanged>
    {
        public Task HandleAsync(SiteConfigurationChanged message, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("boom");
    }

    private static async Task<string> PublishAsync<TEvent>(
        TEvent message,
        Action<IServiceCollection> add,
        CancellationToken ct
    )
        where TEvent : IEvent
    {
        ct.ThrowIfCancellationRequested();
        using var logs = new ListLoggerProvider();
        var services = new ServiceCollection();
        _ = services.AddLogging(b => b.AddProvider(logs)).AddForgeCms().UseTempAuditDirectory();
        add(services);
        await using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();

        await scope.ServiceProvider.GetRequiredService<IMediator>().PublishAsync(message, ct);

        return logs
            .Entries.Single(e =>
                e.Level == LogLevel.Error && e.Message.Contains("failed for the event", StringComparison.Ordinal)
            )
            .Message;
    }

    [Test]
    public async Task AssetEvent_NamesTheAssetPath(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var message = await PublishAsync(
            new AssetChanged
            {
                AssetId = new AssetId(Guid.NewGuid()),
                Path = new AssetPath("media/a.png"),
                Kind = ChangeKind.Created,
            },
            s => _ = s.AddSingleton<IEventHandler<AssetChanged>>(new FailingAssetHandler()),
            ct
        );

        _ = await Assert.That(message).Contains(nameof(FailingAssetHandler));
        _ = await Assert.That(message).Contains(nameof(AssetChanged));
        _ = await Assert.That(message).Contains("'media/a.png'");
    }

    [Test]
    public async Task EventWithoutPath_NamesHandlerAndEventOnly(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var message = await PublishAsync(
            new SiteConfigurationChanged { Kind = ChangeKind.Updated },
            s => _ = s.AddSingleton<IEventHandler<SiteConfigurationChanged>>(new FailingConfigurationHandler()),
            ct
        );

        _ = await Assert.That(message).Contains(nameof(FailingConfigurationHandler));
        _ = await Assert.That(message).Contains(nameof(SiteConfigurationChanged));
        _ = await Assert.That(message).DoesNotContain(" at '");
    }
}
