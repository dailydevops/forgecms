namespace NetEvolve.ForgeCMS.Publishing;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Diagnostics;
using NetEvolve.ForgeCMS.Abstractions.Messaging;
using NetEvolve.ForgeCMS.Abstractions.Routing;
using NetEvolve.Pulse.Extensibility;

/// <summary>
/// Scheduled publishing (<c>publishAt</c>): evaluates the route index at start and again at the next due instant, and
/// raises <see cref="ContentChanged"/> (updated, no subject) once per item whose visibility changed, in both directions,
/// so the page cache, the static pages, the documents and the term pages follow. The index reads no clock: this service
/// names the instant. It waits at most <see cref="MaxWait"/> for a due instant, so a clock that jumps is noticed; with
/// nothing scheduled it wakes no timer. A failed evaluation is logged and repeated after <see cref="RetryDelay"/>; the
/// host never fails because of this service. Any <see cref="ContentChanged"/> (a hand edit found by the file watcher, a
/// save) wakes it, because it may have scheduled or rescheduled a page.
/// </summary>
internal sealed partial class PublishingScheduler(
    IServiceScopeFactory scopes,
    TimeProvider time,
    ILogger<PublishingScheduler> logger
) : BackgroundService
{
    internal static readonly TimeSpan MaxWait = TimeSpan.FromHours(24);
    internal static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(30);

    private readonly SemaphoreSlim _wake = new(0);

    /// <summary>Asks the loop to evaluate again, for example after a content change. Never blocks.</summary>
    internal void Wake()
    {
        try
        {
            _ = _wake.Release();
        }
        catch (ObjectDisposedException)
        {
            // The service is gone; nothing to wake.
        }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            TimeSpan? wait;
            var armedAt = time.GetUtcNow();
            try
            {
                var next = await EvaluateAsync(stoppingToken).ConfigureAwait(false);
                armedAt = time.GetUtcNow();
                wait = next is { } due ? Min(due - armedAt, MaxWait) : null;
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                LogEvaluationFailed(logger, ex, RetryDelay.TotalSeconds);
                wait = RetryDelay;
            }

            try
            {
                await WaitAsync(wait, armedAt, stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
        }
    }

    public override void Dispose()
    {
        _wake.Dispose();
        base.Dispose();
    }

    private static TimeSpan Min(TimeSpan a, TimeSpan b) => a < b ? a : b;

    // Waits for the due instant (null: no timer, only a wake-up ends the wait), a wake-up or the stop.
    private async Task WaitAsync(TimeSpan? wait, DateTimeOffset armedAt, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var timeout = wait is { } span
            ? new CancellationTokenSource(span < TimeSpan.Zero ? TimeSpan.Zero : span, time)
            : new CancellationTokenSource();
        // The timer counts from the clock at its creation, not from the instant the wait was computed: when the clock moved
        // by the whole wait in between, the due instant is already reached and no timer would ever fire for it.
        if (wait is { } span2 && time.GetUtcNow() - armedAt >= span2)
        {
            await timeout.CancelAsync().ConfigureAwait(false);
        }

        using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, timeout.Token);
        try
        {
            await _wake.WaitAsync(linked.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            // The due instant is reached.
        }

        while (_wake.Wait(0, CancellationToken.None))
        {
            // Wake-ups that arrived meanwhile are served by the evaluation that follows.
        }
    }

    private async Task<DateTimeOffset?> EvaluateAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var scope = scopes.CreateAsyncScope();
        await using var _ = scope.ConfigureAwait(false);
        var services = scope.ServiceProvider;
        if (services.GetService<IContentRouteIndex>() is not { } index)
        {
            return null;
        }

        var result = await index.ReEvaluateAsync(time.GetUtcNow(), ct).ConfigureAwait(false);
        var mediator = services.GetService<IMediator>();
        var store = services.GetService<IContentStore>();
        foreach (var change in result.Changed)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                var version = store is null
                    ? null
                    : (await store.GetAsync(change.Path, ct).ConfigureAwait(false))?.Version;
                if (mediator is not null)
                {
                    await mediator
                        .PublishAsync(
                            new ContentChanged
                            {
                                ContentId = change.Id,
                                Path = change.Path,
                                Kind = ChangeKind.Updated,
                                Version = version,
                            },
                            ct
                        )
                        .ConfigureAwait(false);
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                LogPublishFailed(logger, ContentDiagnosticText.Clean(change.Path.Value), ex);
            }
        }

        return result.NextDue;
    }

    [LoggerMessage(
        Level = LogLevel.Error,
        Message = "Evaluating the scheduled publications failed. Trying again in {Seconds} seconds."
    )]
    private static partial void LogEvaluationFailed(ILogger logger, Exception exception, double seconds);

    [LoggerMessage(
        Level = LogLevel.Error,
        Message = "Reporting the scheduled change of '{Path}' failed. The change is not reported again."
    )]
    private static partial void LogPublishFailed(ILogger logger, string path, Exception exception);
}
