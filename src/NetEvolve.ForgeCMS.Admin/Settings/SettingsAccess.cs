namespace NetEvolve.ForgeCMS.Admin.Settings;

using NetEvolve.ForgeCMS.Abstractions.Authorization;
using NetEvolve.ForgeCMS.Admin.Shell;

/// <summary>The one question the settings editor asks: may the current actor manage the settings? It is asked again before every read and save.</summary>
internal static class SettingsAccess
{
    internal static ValueTask<bool> AllowedAsync(
        ICurrentActorService actors,
        ICmsAuthorizer authorizer,
        CancellationToken ct
    ) => AdminAccess.AllowedAsync(actors, authorizer, CmsRight.ManageSettings, ct);
}
