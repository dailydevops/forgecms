namespace NetEvolve.ForgeCMS.Messaging;

using Microsoft.Extensions.Logging;
using NetEvolve.ForgeCMS.Abstractions.Forms;
using NetEvolve.ForgeCMS.Abstractions.Messaging;
using NetEvolve.ForgeCMS.Forms;
using NetEvolve.ForgeCMS.Routing;
using NetEvolve.Pulse.Extensibility;

/// <summary>
/// The one place every published event passes: runs the handlers concurrently and isolates their failures. An event is published after the
/// write it reports has succeeded, so a handler that throws is logged as an error with the handler's name, the event type and the affected path (if the event has one), and does not fail the command.
/// Cancellation of the caller still stops the dispatch and surfaces as <see cref="OperationCanceledException"/>.
/// </summary>
internal sealed partial class ForgeEventDispatcher(ILogger<ForgeEventDispatcher> logger) : IEventDispatcher
{
    public async Task DispatchAsync<TEvent>(
        TEvent message,
        IEnumerable<IEventHandler<TEvent>> handlers,
        Func<IEventHandler<TEvent>, TEvent, CancellationToken, Task> invoker,
        CancellationToken cancellationToken
    )
        where TEvent : IEvent
    {
        ArgumentNullException.ThrowIfNull(handlers);
        ArgumentNullException.ThrowIfNull(invoker);
        cancellationToken.ThrowIfCancellationRequested();

        await Task.WhenAll(handlers.Select(handler => InvokeAsync(handler, message, invoker, cancellationToken)))
            .ConfigureAwait(false);
    }

    private async Task InvokeAsync<TEvent>(
        IEventHandler<TEvent> handler,
        TEvent message,
        Func<IEventHandler<TEvent>, TEvent, CancellationToken, Task> invoker,
        CancellationToken cancellationToken
    )
        where TEvent : IEvent
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            await invoker(handler, message, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            if (message is FormSubmitted)
            {
                // Still swallowed here; the form endpoint asks for the count to tell the visitor.
                FormHandlerFailures.Note();
            }

            var handlerName = handler.GetType().FullName ?? handler.GetType().Name;
            var path = message switch
            {
                ContentChanged c => c.Path.Value,
                AssetChanged a => a.Path.Value,
                _ => null,
            };
            if (path is null)
            {
                LogHandlerFailed(logger, handlerName, typeof(TEvent).Name, ex);
            }
            else
            {
                LogHandlerFailedForPath(logger, handlerName, typeof(TEvent).Name, LogText.Clean(path), ex);
            }
        }
    }

    [LoggerMessage(
        Level = LogLevel.Error,
        Message = "The event handler {Handler} failed for the event {Event}; the command is not affected."
    )]
    private static partial void LogHandlerFailed(ILogger logger, string handler, string @event, Exception exception);

    [LoggerMessage(
        Level = LogLevel.Error,
        Message = "The event handler {Handler} failed for the event {Event} at '{Path}'; the command is not affected."
    )]
    private static partial void LogHandlerFailedForPath(
        ILogger logger,
        string handler,
        string @event,
        string path,
        Exception exception
    );
}
