namespace NetEvolve.ForgeCMS.Messaging;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Authorization;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Diagnostics;
using NetEvolve.ForgeCMS.Abstractions.Messaging;
using NetEvolve.ForgeCMS.Abstractions.Routing;
using NetEvolve.ForgeCMS.Routing;
using NetEvolve.Pulse.Extensibility;

/// <summary>
/// Collects what a bulk write (import, migration) saved through the tracked stores and announces it afterwards like the
/// save commands do: the route index is refreshed once for the whole batch, then one change event per new item is published.
/// </summary>
internal sealed partial class ChangeBatch(IServiceProvider? services)
{
    // Only what the events need: a run must not keep every body in memory.
    private readonly List<(ContentId Id, ContentPath Path, ContentVersion? Version)> _content = [];
    private readonly List<(AssetId Id, AssetPath Path, AssetVersion? Version)> _assets = [];

    internal IContentStore Track(IContentStore store) => new ContentStore(store, _content);

    internal IAssetStore Track(IAssetStore store) => new AssetStore(store, _assets);

    /// <summary>
    /// Runs <paramref name="write"/> and publishes what it saved, also when it failed or was cancelled midway: the items
    /// written until then exist.
    /// </summary>
    internal async ValueTask<T> RunAsync<T>(Func<ValueTask<T>> write, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        // Before the writes, and only once: the events name the actor who started the run.
        var subjectId = await SubjectAsync(ct).ConfigureAwait(false);
        // Taken now: the scope of the caller (a circuit) may be gone when the run ends.
        var scopes = services?.GetService<IServiceScopeFactory>();
        var logger = services?.GetService<ILogger<ChangeBatch>>();
        try
        {
            return await write().ConfigureAwait(false);
        }
        finally
        {
            // Not the token of the run: a cancelled run must still announce what it wrote.
            await PublishSafelyAsync(scopes, logger, subjectId, CancellationToken.None).ConfigureAwait(false);
        }
    }

    private async ValueTask<string?> SubjectAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (services?.GetService<ICurrentActorService>() is not { } actors)
        {
            return null;
        }

        try
        {
            return (await actors.GetActorAsync(ct).ConfigureAwait(false))?.SubjectId;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // An unknown actor, like for a change found by the file watcher.
            return null;
        }
    }

    // Nothing of the publish phase replaces the result or the failure of the run: the items are written.
    private async ValueTask PublishSafelyAsync(
        IServiceScopeFactory? scopes,
        ILogger<ChangeBatch>? logger,
        string? subjectId,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        if (scopes is null || _content.Count + _assets.Count == 0)
        {
            return;
        }

        try
        {
            var scope = scopes.CreateAsyncScope();
            await using var _ = scope.ConfigureAwait(false);
            var provider = scope.ServiceProvider;
            if (provider.GetService<IMediator>() is not { } mediator)
            {
                return;
            }

            // The event promises that the route index reflects the change.
            if (_content.Count > 0 && provider.GetService<IContentRouteIndex>() is { } index)
            {
                await RouteIndexRefresh
                    .RunAsync(
                        index,
                        provider.GetService<IContentDiagnosticsSink>(),
                        provider.GetRequiredService<ILogger<ChangeBatch>>(),
                        _content[0].Path,
                        ct
                    )
                    .ConfigureAwait(false);
            }

            foreach (var (id, path, version) in _content)
            {
                var changed = new ContentChanged
                {
                    ContentId = id,
                    Path = path,
                    Kind = ChangeKind.Created,
                    Version = version,
                    SubjectId = subjectId,
                };
                await TryPublishAsync(mediator, changed, path.Value, logger, ct).ConfigureAwait(false);
            }

            foreach (var (id, path, version) in _assets)
            {
                var changed = new AssetChanged
                {
                    AssetId = id,
                    Path = path,
                    Kind = ChangeKind.Created,
                    Version = version,
                    SubjectId = subjectId,
                };
                await TryPublishAsync(mediator, changed, path.Value, logger, ct).ConfigureAwait(false);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException and not OutOfMemoryException)
        {
            if (logger is not null)
            {
                LogBatchFailed(logger, ex);
            }
        }
    }

    // The dispatcher isolates a failing handler, but not a handler that cannot be created; the other events still go out.
    private static async ValueTask TryPublishAsync<TEvent>(
        IMediator mediator,
        TEvent changed,
        string path,
        ILogger<ChangeBatch>? logger,
        CancellationToken ct
    )
        where TEvent : IEvent
    {
        ct.ThrowIfCancellationRequested();
        try
        {
            await mediator.PublishAsync(changed, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException and not OutOfMemoryException)
        {
            if (logger is not null)
            {
                LogPublishFailed(logger, LogText.Clean(path), ex);
            }
        }
    }

    [LoggerMessage(
        Level = LogLevel.Error,
        Message = "The change events of a bulk write could not be published; restart the host to pick the items up."
    )]
    private static partial void LogBatchFailed(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Error, Message = "The change event of '{Path}' could not be published.")]
    private static partial void LogPublishFailed(ILogger logger, string path, Exception exception);

    // Import and migration only create; they never overwrite or delete, so every save is a new item.
    private sealed class ContentStore(IContentStore inner, List<(ContentId, ContentPath, ContentVersion?)> saved)
        : IContentStore
    {
        public ValueTask<ContentItem?> GetAsync(ContentPath path, CancellationToken ct) => inner.GetAsync(path, ct);

        public ValueTask<PagedResult<ContentItem>> QueryAsync(ContentQuery query, CancellationToken ct) =>
            inner.QueryAsync(query, ct);

        public async ValueTask<ContentItem> SaveAsync(
            ContentItem item,
            ContentVersion? expectedVersion,
            CancellationToken ct
        )
        {
            ct.ThrowIfCancellationRequested();
            var result = await inner.SaveAsync(item, expectedVersion, ct).ConfigureAwait(false);
            saved.Add((result.Id, result.Path, result.Version));
            return result;
        }

        public ValueTask DeleteAsync(ContentPath path, ContentVersion expectedVersion, CancellationToken ct) =>
            inner.DeleteAsync(path, expectedVersion, ct);
    }

    private sealed class AssetStore(IAssetStore inner, List<(AssetId, AssetPath, AssetVersion?)> saved) : IAssetStore
    {
        public ValueTask<AssetHandle?> GetAsync(AssetPath path, CancellationToken ct) => inner.GetAsync(path, ct);

        public ValueTask<PagedResult<AssetInfo>> ListAsync(AssetQuery query, CancellationToken ct) =>
            inner.ListAsync(query, ct);

        public async ValueTask<AssetInfo> SaveAsync(
            AssetPath path,
            Stream content,
            string contentType,
            AssetVersion? expectedVersion,
            CancellationToken ct
        )
        {
            ct.ThrowIfCancellationRequested();
            var result = await inner.SaveAsync(path, content, contentType, expectedVersion, ct).ConfigureAwait(false);
            saved.Add((result.Id, result.Path, result.Version));
            return result;
        }

        public ValueTask DeleteAsync(AssetPath path, AssetVersion expectedVersion, CancellationToken ct) =>
            inner.DeleteAsync(path, expectedVersion, ct);
    }
}
