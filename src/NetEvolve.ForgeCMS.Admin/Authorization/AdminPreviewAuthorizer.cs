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
/// Allows a preview only for a user who passes the admin policy and holds a mapped role; every other outcome is "no". Every mapped role (Author, Editor, Admin)
/// may preview every draft.
/// </summary>
internal sealed partial class AdminPreviewAuthorizer(
    IOptions<ForgeCmsAdminOptions> options,
    ILogger<AdminPreviewAuthorizer> logger
) : IPreviewAuthorizer
{
    // The decision without an item: every mapped role may see drafts in general, so it answers like the decision with an item.
    public async ValueTask<bool> MayPreviewAsync(HttpContext context, CancellationToken ct) =>
        await DecideAsync(context, ct).ConfigureAwait(false);

    // The decision the core uses: every mapped role sees every draft. A file beside a draft page and a redirect of a
    // draft are decided by the core through the item they belong to.
    public async ValueTask<bool> MayPreviewAsync(HttpContext context, ContentItem item, CancellationToken ct) =>
        item is not null && await DecideAsync(context, ct).ConfigureAwait(false);

    private async ValueTask<bool> DecideAsync(HttpContext context, CancellationToken ct)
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
            // Every mapped role reads all content, drafts included; only the write rules differ by role.
            return roles.Count > 0;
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
