namespace NetEvolve.ForgeCMS.Admin.Authorization;

using System.Security.Claims;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.Options;
using NetEvolve.ForgeCMS.Abstractions.Authorization;
using NetEvolve.ForgeCMS.Admin.Roles;

/// <summary>
/// Maps the roles of the signed-in user to <see cref="CmsRight"/> (Author, Editor, Admin; see <see cref="AdminRole"/>). The authentication state is
/// asked on every question; the roles are reused only while the state still returns the same user object and no change was announced, so a change of the
/// state applies to the next command. An actor that is not the user of the current state gets no right. A host can register its own
/// <see cref="ICmsAuthorizer"/> first.
/// </summary>
internal sealed class AdminAuthorizer : ICmsAuthorizer, IDisposable
{
    private readonly AuthenticationStateProvider _authentication;
    private readonly IOptions<ForgeCmsAdminOptions> _options;
    private readonly AdminSessionState? _session;
    private (ClaimsPrincipal User, IReadOnlySet<AdminRole> Roles)? _resolved;

    public AdminAuthorizer(
        AuthenticationStateProvider authentication,
        IOptions<ForgeCmsAdminOptions> options,
        AdminSessionState? session = null
    )
    {
        _session = session;
        _authentication = authentication;
        _options = options;
        _authentication.AuthenticationStateChanged += OnChanged;
    }

    public void Dispose() => _authentication.AuthenticationStateChanged -= OnChanged;

    public async ValueTask<bool> HasPermissionAsync(CmsActor actor, CmsRight permission, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(actor);
        // A revoked sign-in has no rights, whatever the state says.
        if (_session?.IsRevoked == true)
        {
            return false;
        }

        var state = await _authentication.GetAuthenticationStateAsync().ConfigureAwait(false);
        var user = state?.User;
        if (user is null || AdminRoles.Subject(user) != actor.SubjectId)
        {
            return false;
        }

        if (_resolved is not { } known || !ReferenceEquals(known.User, user))
        {
            known = (user, AdminRoles.Resolve(user, _options.Value.RoleMappings));
            _resolved = known;
        }

        return AdminRoles.Has(known.Roles, permission);
    }

    private void OnChanged(Task<AuthenticationState> state) => _resolved = null;
}
