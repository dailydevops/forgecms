namespace NetEvolve.ForgeCMS.Admin.Import;

using NetEvolve.ForgeCMS.Abstractions.Authorization;
using NetEvolve.ForgeCMS.Admin.Shell;

/// <summary>The one question the import wizard asks: may the current actor manage the settings (Admin role only)? It is asked again before every run.</summary>
internal static class ImportAccess
{
    internal static ValueTask<bool> AllowedAsync(
        ICurrentActorService actors,
        ICmsAuthorizer authorizer,
        CancellationToken ct
    ) => AdminAccess.AllowedAsync(actors, authorizer, CmsRight.ManageSettings, ct);
}
