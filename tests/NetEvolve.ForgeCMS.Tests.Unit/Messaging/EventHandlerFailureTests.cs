namespace NetEvolve.ForgeCMS.Tests.Unit.Messaging;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Authorization;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Messaging;
using NetEvolve.ForgeCMS.Tests.Contracts.Assets;
using NetEvolve.ForgeCMS.Tests.Contracts.Authorization;
using NetEvolve.ForgeCMS.Tests.Contracts.Content;
using NetEvolve.ForgeCMS.Tests.Unit.Audit;
using NetEvolve.ForgeCMS.Tests.Unit.Plugins;
using NetEvolve.Pulse.Extensibility;

/// <summary>An event handler that fails after a successful write does not fail the command; failures of the write and of the authorization still do.</summary>
public sealed class EventHandlerFailureTests : IDisposable
{
    private readonly InMemoryContentStore _content = new();
    private readonly RecordingEventHandler<ContentChanged> _recorder = new();
    private readonly ListLoggerProvider _logs = new();
    private ServiceProvider? _provider;

    public void Dispose()
    {
        _provider?.Dispose();
        _logs.Dispose();
    }

    private ServiceProvider Build(ICmsAuthorizer authorizer)
    {
        var services = new ServiceCollection();
        _ = services
            .AddLogging(b => b.AddProvider(_logs).SetMinimumLevel(LogLevel.Trace))
            .AddSingleton(authorizer)
            .AddSingleton<ICurrentActorService>(new FixedActorService())
            .AddSingleton<IContentStore>(_content)
            .AddSingleton<NetEvolve.ForgeCMS.Abstractions.Routing.IContentRouteIndex>(
                new NetEvolve.ForgeCMS.Tests.Contracts.Routing.InMemoryContentRouteIndex([], [])
            )
            .AddSingleton<IAssetStore>(new InMemoryAssetStore())
            .AddSingleton<IEventHandler<ContentChanged>, ThrowingContentChangedHandler>()
            .AddSingleton<IEventHandler<ContentChanged>>(_recorder)
            .AddForgeCms()
            .UseTempAuditDirectory();
        _provider = services.BuildServiceProvider();
        return _provider;
    }

    private static ContentItem Item() =>
        new()
        {
            Id = ContentId.New(),
            Collection = "docs",
            Path = new ContentPath("docs/a.md"),
            Title = "A",
        };

    private static async Task<ContentItem> SaveAsync(
        IServiceProvider provider,
        ContentItem item,
        ContentVersion? expected,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        using var scope = provider.CreateScope();
        return await scope
            .ServiceProvider.GetRequiredService<IMediator>()
            .SendAsync<SaveContent, ContentItem>(new SaveContent(item, expected), ct);
    }

    [Test]
    public async Task Save_HandlerThrows_CommandSucceedsOtherHandlersRunAndFailureIsLoggedWithName(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var provider = Build(FixedRightsAuthorizer.AllowAll);

        var saved = await SaveAsync(provider, Item(), null, ct);

        _ = await Assert.That((await _content.GetAsync(saved.Path, ct))!.Id).IsEqualTo(saved.Id);
        _ = await Assert.That(_recorder.Events.Count).IsEqualTo(1);
        var (_, _, message) = _logs.Entries.Single(e =>
            e.Level == LogLevel.Error
            && e.Message.Contains(nameof(ThrowingContentChangedHandler), StringComparison.Ordinal)
        );
        _ = await Assert.That(message).Contains(nameof(ContentChanged));
    }

    [Test]
    public async Task Save_WriteFails_StillThrowsAndPublishesNothing(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var provider = Build(FixedRightsAuthorizer.AllowAll);
        _ = await SaveAsync(provider, Item(), null, ct);
        _recorder.Events.Clear();

        _ = await Assert
            .That(async () => await SaveAsync(provider, Item(), null, ct))
            .Throws<ContentConflictException>();
        _ = await Assert.That(_recorder.Events).IsEmpty();
    }

    [Test]
    public async Task Save_NotPermitted_StillThrows(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var provider = Build(new FixedRightsAuthorizer([]));

        _ = await Assert
            .That(async () => await SaveAsync(provider, Item(), null, ct))
            .Throws<PermissionDeniedException>();
        _ = await Assert.That(_recorder.Events).IsEmpty();
    }

    [Test]
    public async Task Publish_Cancelled_StillThrows()
    {
        var provider = Build(FixedRightsAuthorizer.AllowAll);
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();
        using var scope = provider.CreateScope();

        _ = await Assert
            .That(async () =>
                await scope
                    .ServiceProvider.GetRequiredService<IMediator>()
                    .PublishAsync(
                        new ContentChanged
                        {
                            ContentId = ContentId.New(),
                            Path = new ContentPath("docs/a.md"),
                            Kind = ChangeKind.Created,
                            SubjectId = "user",
                        },
                        cts.Token
                    )
            )
            .Throws<OperationCanceledException>();
    }
}
