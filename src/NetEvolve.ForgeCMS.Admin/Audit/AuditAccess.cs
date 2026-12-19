namespace NetEvolve.ForgeCMS.Admin.Audit;

using NetEvolve.ForgeCMS.Abstractions.Authorization;

/// <summary>The one question the audit view asks: may the current actor manage the settings? It is asked again before every read.</summary>
internal static class AuditAccess
{
    /// <summary>Reads the actor anew and asks the authorizer. No actor, a refusal or any failure means no.</summary>
    internal static async ValueTask<bool> AllowedAsync(
        ICurrentActorService actors,
        ICmsAuthorizer authorizer,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        try
        {
            var actor = await actors.GetActorAsync(ct).ConfigureAwait(false);
            return actor is not null
                && await authorizer.HasPermissionAsync(actor, CmsRight.ManageSettings, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException and not OutOfMemoryException)
        {
            return false;
        }
    }
}
