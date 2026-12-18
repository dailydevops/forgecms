namespace NetEvolve.ForgeCMS.Abstractions.Authorization;

/// <summary>
/// Decides whether an actor holds a permission. The core asks this contract in the command handlers and never decides
/// on its own. Without a registered authorizer every writing command is refused (fail closed).
/// </summary>
/// <remarks>
/// Answer <see langword="true"/> only when the permission was positively established. An implementation maps roles
/// to the permissions; whether a role includes another is its own business. It must not throw for a missing grant.
/// </remarks>
public interface ICmsAuthorizer
{
    /// <summary>Answers whether the actor holds the permission.</summary>
    /// <param name="actor">The actor.</param>
    /// <param name="permission">The permission.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns><see langword="true"/> only when the permission is granted.</returns>
    ValueTask<bool> HasPermissionAsync(CmsActor actor, CmsRight permission, CancellationToken ct);
}
