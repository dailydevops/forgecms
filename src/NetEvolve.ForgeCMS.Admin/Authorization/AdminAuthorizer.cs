namespace NetEvolve.ForgeCMS.Admin.Authorization;

using NetEvolve.ForgeCMS.Abstractions.Authorization;

/// <summary>
/// Grants every permission to the actor. An actor exists only for a user who passed the admin policy
/// (see <see cref="AdminActorService"/>), so this is exactly "admin policy passed means everything". The role mapping
/// of WP-202 replaces it; a host can register its own <see cref="ICmsAuthorizer"/> earlier.
/// </summary>
internal sealed class AdminAuthorizer : ICmsAuthorizer
{
    public ValueTask<bool> HasPermissionAsync(CmsActor actor, CmsRight permission, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        return ValueTask.FromResult(actor is not null);
    }
}
