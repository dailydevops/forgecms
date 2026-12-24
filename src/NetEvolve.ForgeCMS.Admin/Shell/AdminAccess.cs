namespace NetEvolve.ForgeCMS.Admin.Shell;

using System.Reflection;
using NetEvolve.ForgeCMS.Abstractions.Authorization;
using NetEvolve.ForgeCMS.Abstractions.Plugins;

/// <summary>
/// The one question behind every "may this user see it": the request step, the router gate, the navigation entries and the audit view
/// all ask it here, so they cannot disagree.
/// </summary>
internal static class AdminAccess
{
    /// <summary>The right a page type demands through <see cref="RequiresAdminRightAttribute"/> (also inherited); null means open to every admin user.</summary>
    internal static CmsRight? RequiredRight(Type page) =>
        page.GetCustomAttribute<RequiresAdminRightAttribute>(inherit: true)?.Right;

    /// <summary>Reads the actor anew and asks the authorizer. No actor, a refusal or any failure means no.</summary>
    internal static async ValueTask<bool> AllowedAsync(
        ICurrentActorService actors,
        ICmsAuthorizer authorizer,
        CmsRight right,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        try
        {
            var actor = await actors.GetActorAsync(ct).ConfigureAwait(false);
            return actor is not null && await authorizer.HasPermissionAsync(actor, right, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException and not OutOfMemoryException)
        {
            return false;
        }
    }
}
