namespace NetEvolve.ForgeCMS.Admin.Audit;

using NetEvolve.ForgeCMS.Abstractions.Authorization;
using NetEvolve.ForgeCMS.Admin.Shell;

/// <summary>The one question the audit view asks: may the current actor manage the settings? It is asked again before every read.</summary>
internal static class AuditAccess
{
    /// <summary>Reads the actor anew and asks the authorizer. No actor, a refusal or any failure means no.</summary>
    internal static ValueTask<bool> AllowedAsync(
        ICurrentActorService actors,
        ICmsAuthorizer authorizer,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        return HiddenAdminPageAttribute.AllowedAsync(actors, authorizer, CmsRight.ManageSettings, ct);
    }
}
