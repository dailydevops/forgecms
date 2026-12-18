namespace NetEvolve.ForgeCMS.Admin.Authorization;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Preview;

/// <summary>Allows a preview exactly when the request satisfies the admin policy; every other outcome is "no".</summary>
internal sealed partial class AdminPreviewAuthorizer(
    IOptions<ForgeCmsAdminOptions> options,
    ILogger<AdminPreviewAuthorizer> logger
) : IPreviewAuthorizer
{
    public async ValueTask<bool> MayPreviewAsync(HttpContext context, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (context is null)
        {
            return false;
        }

        try
        {
            // Same policy instance the admin endpoints enforce. Reading Value may throw when no policy is configured.
            var policy = options.Value.Policy;
            var user = context.User;
            var authorization = context.RequestServices?.GetService<IAuthorizationService>();
            if (policy is null || authorization is null || user?.Identity?.IsAuthenticated != true)
            {
                return false;
            }

            var result = await authorization.AuthorizeAsync(user, null, policy).ConfigureAwait(false);
            return result.Succeeded;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            LogFailure(logger, ex);
            return false;
        }
    }

    // The admin policy does not depend on the item: everyone the policy lets in may see every draft.
    public ValueTask<bool> MayPreviewAsync(HttpContext context, ContentItem item, CancellationToken ct) =>
        item is null ? ValueTask.FromResult(false) : MayPreviewAsync(context, ct);

    [LoggerMessage(Level = LogLevel.Error, Message = "The preview authorization failed; the request is not permitted.")]
    private static partial void LogFailure(ILogger logger, Exception exception);
}
