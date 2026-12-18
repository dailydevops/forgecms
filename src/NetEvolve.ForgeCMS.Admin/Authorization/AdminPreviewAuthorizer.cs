namespace NetEvolve.ForgeCMS.Admin.Authorization;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NetEvolve.ForgeCMS.Abstractions.Authorization;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Preview;
using NetEvolve.ForgeCMS.Admin.Roles;

/// <summary>
/// Allows a preview only for a user who passes the admin policy and holds a mapped role; every other outcome is "no". An Editor and an Admin may preview every
/// draft; an Author only drafts the Author owns.
/// </summary>
internal sealed partial class AdminPreviewAuthorizer(
    IOptions<ForgeCmsAdminOptions> options,
    ILogger<AdminPreviewAuthorizer> logger
) : IPreviewAuthorizer
{
    // The decision without an item: may this user see drafts in general, that is all of them. An Author may not.
    public async ValueTask<bool> MayPreviewAsync(HttpContext context, CancellationToken ct) =>
        await DecideAsync(context, null, ct).ConfigureAwait(false);

    // The decision the core uses: Editor and Admin see every draft, an Author only drafts the Author owns. A file beside a draft page and a redirect of a
    // draft are decided by the core through the item they belong to.
    public async ValueTask<bool> MayPreviewAsync(HttpContext context, ContentItem item, CancellationToken ct) =>
        item is not null && await DecideAsync(context, item, ct).ConfigureAwait(false);

    private async ValueTask<bool> DecideAsync(HttpContext context, ContentItem? item, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (context is null)
        {
            return false;
        }

        try
        {
            // Same policy instance the admin endpoints enforce (host policy plus the role mapping). Reading Value may throw when none is configured.
            var adminOptions = options.Value;
            var policy = adminOptions.Policy;
            var user = context.User;
            var authorization = context.RequestServices?.GetService<IAuthorizationService>();
            if (policy is null || authorization is null || user?.Identity?.IsAuthenticated != true)
            {
                return false;
            }

            var result = await authorization.AuthorizeAsync(user, null, policy).ConfigureAwait(false);
            if (!result.Succeeded)
            {
                return false;
            }

            var roles = AdminRoles.Resolve(user, adminOptions.RoleMappings);
            if (AdminRoles.Has(roles, CmsRight.EditAny))
            {
                return true;
            }

            var subject = AdminRoles.Subject(user);
            return item is { Draft: true } && subject is not null && item.OwnerId == subject;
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

    [LoggerMessage(Level = LogLevel.Error, Message = "The preview authorization failed; the request is not permitted.")]
    private static partial void LogFailure(ILogger logger, Exception exception);
}
