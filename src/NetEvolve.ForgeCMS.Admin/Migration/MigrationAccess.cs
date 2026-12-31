namespace NetEvolve.ForgeCMS.Admin.Migration;

using NetEvolve.ForgeCMS.Abstractions.Authorization;
using NetEvolve.ForgeCMS.Admin.Shell;

/// <summary>The one question the migration wizard asks: may the current actor manage the settings? It is asked again before every run.</summary>
internal static class MigrationAccess
{
    internal static ValueTask<bool> AllowedAsync(
        ICurrentActorService actors,
        ICmsAuthorizer authorizer,
        CancellationToken ct
    ) => AdminAccess.AllowedAsync(actors, authorizer, CmsRight.ManageSettings, ct);
}
