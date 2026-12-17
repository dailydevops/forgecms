namespace NetEvolve.ForgeCMS.Preview;

using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NetEvolve.ForgeCMS.Abstractions.Preview;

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

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "The preview authorizer failed ({ExceptionType}); the draft stays not found."
    )]
    private static partial void LogAuthorizerFailed(ILogger logger, string exceptionType);
}
