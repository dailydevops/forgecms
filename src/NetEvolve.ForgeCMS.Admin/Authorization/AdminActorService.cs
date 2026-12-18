namespace NetEvolve.ForgeCMS.Admin.Authorization;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NetEvolve.ForgeCMS.Abstractions.Authorization;
using NetEvolve.ForgeCMS.Admin.Roles;

/// <summary>
/// Reads the actor from the authentication state of the current circuit or request, on the server. The user must pass
/// the admin policy (including the role mapping) and carry a usable subject identifier (<c>sub</c>, else the name identifier claim). Everything else
/// answers no actor: outside a circuit or request scope the authentication state is not available and the call
/// fails closed.
/// </summary>
internal sealed partial class AdminActorService(
    AuthenticationStateProvider authentication,
    IAuthorizationService authorization,
    IOptions<ForgeCmsAdminOptions> options,
    ILogger<AdminActorService> logger,
    AdminSessionState? session = null
) : ICurrentActorService, IDisposable
{
    // An actor is kept only until the authentication state changes; "no actor" is never kept.
    private CmsActor? _actor;
    private bool _subscribed;

    public void Dispose()
    {
        if (_subscribed)
        {
            authentication.AuthenticationStateChanged -= OnChanged;
        }
    }

    public async ValueTask<CmsActor?> GetActorAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        // A revoked sign-in has no actor, whatever was kept.
        if (session?.IsRevoked == true)
        {
            return null;
        }

        if (_actor is { } known)
        {
            return known;
        }

        try
        {
            if (!_subscribed)
            {
                authentication.AuthenticationStateChanged += OnChanged;
                _subscribed = true;
            }

            var state = await authentication.GetAuthenticationStateAsync().ConfigureAwait(false);
            var user = state?.User;
            var policy = options.Value.Policy;
            if (policy is null || user?.Identity?.IsAuthenticated != true)
            {
                return null;
            }

            var result = await authorization.AuthorizeAsync(user, null, policy).ConfigureAwait(false);
            var subject = AdminRoles.Subject(user);
            _actor = result.Succeeded && subject is not null ? new CmsActor(subject) : null;
            return _actor;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            LogFailure(logger, ex.GetType().Name);
            return null;
        }
    }

    private void OnChanged(Task<AuthenticationState> state) => _actor = null;

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "The actor could not be read ({ExceptionType}); the command is refused."
    )]
    private static partial void LogFailure(ILogger logger, string exceptionType);
}
