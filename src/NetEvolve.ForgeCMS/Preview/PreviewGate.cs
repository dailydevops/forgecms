namespace NetEvolve.ForgeCMS.Preview;

using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Preview;
using NetEvolve.ForgeCMS.Abstractions.Routing;
using NetEvolve.ForgeCMS.Rendering;
using NetEvolve.ForgeCMS.Routing;

/// <summary>
/// Asks <see cref="IPreviewAuthorizer"/> whether the request may see a draft. It fails closed: no registered authorizer,
/// an answer of no and any failure of the check all mean no. The answer is never kept; every call asks again.
/// </summary>
internal sealed partial class PreviewGate(ILogger<PreviewGate> logger)
{
    /// <summary>Gets whether the request may preview drafts. The host must have run authentication before the request reaches the endpoint.</summary>
    /// <param name="context">The current request.</param>
    /// <param name="ct">The cancellation token.</param>
    internal async ValueTask<bool> MayPreviewAsync(HttpContext context, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var authorizer = context.RequestServices.GetService<IPreviewAuthorizer>();
        if (authorizer is null)
        {
            return false;
        }

        try
        {
            return await authorizer.MayPreviewAsync(context, ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            LogAuthorizerFailed(logger, ex.GetType().Name);
            return false;
        }
    }

    /// <summary>
    /// Gets whether the request may preview a draft. The authorizer decides about the item the draft belongs to (its
    /// owner included); the item is read through the store. A draft without a determinable item, an item that cannot be
    /// read and any failure mean no.
    /// </summary>
    /// <param name="context">The current request.</param>
    /// <param name="draft">The draft the index reported.</param>
    /// <param name="ct">The cancellation token.</param>
    internal async ValueTask<bool> MayPreviewAsync(HttpContext context, Draft draft, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var authorizer = context.RequestServices.GetService<IPreviewAuthorizer>();
        var store = context.RequestServices.GetService<IContentStore>();
        if (authorizer is null || store is null)
        {
            return false;
        }

        try
        {
            var path = draft.Item;
            if (
                path is null
                && draft.ViaAddress is { } via
                && context.RequestServices.GetService<IContentRouteIndex>() is { } index
            )
            {
                path = await index.ResolveAsync(via, ct).ConfigureAwait(false) switch
                {
                    PageRoute page => page.Path,
                    PageAssetRoute file => Draft.PageBeside(file.Path),
                    _ => null,
                };
            }

            if (path is null)
            {
                return false;
            }

            var item = await store.GetAsync(path.Value, ct).ConfigureAwait(false);
            return item is not null && await authorizer.MayPreviewAsync(context, item, ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            LogAuthorizerFailed(logger, ex.GetType().Name);
            return false;
        }
    }

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "The preview authorizer failed ({ExceptionType}); the draft stays not found."
    )]
    private static partial void LogAuthorizerFailed(ILogger logger, string exceptionType);
}
