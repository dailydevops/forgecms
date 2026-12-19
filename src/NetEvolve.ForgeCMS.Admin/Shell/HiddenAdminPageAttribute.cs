namespace NetEvolve.ForgeCMS.Admin.Shell;

using NetEvolve.ForgeCMS.Abstractions.Authorization;

/// <summary>
/// Marks a routable admin page that does not exist for a user without <see cref="Right"/>: a direct request is answered like an
/// unknown admin address (see <c>MapForgeCmsAdmin</c>), decided before the page renders. This attribute is the one place that
/// lists the hidden pages; the page itself asks the same question with the same authorizer for the session that is already open.
/// </summary>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = false, Inherited = false)]
internal sealed class HiddenAdminPageAttribute(CmsRight right) : Attribute
{
    /// <summary>The right the page needs.</summary>
    public CmsRight Right { get; } = right;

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
