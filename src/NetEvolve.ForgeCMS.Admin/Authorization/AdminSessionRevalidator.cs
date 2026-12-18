namespace NetEvolve.ForgeCMS.Admin.Authorization;

using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Server.Circuits;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NetEvolve.ForgeCMS.Admin.Roles;

/// <summary>
/// Rechecks the sign-in of one circuit at <see cref="ForgeCmsAdminOptions.SessionRevalidationInterval"/> through the host's
/// <see cref="IAdminSignInValidator"/>. The timer starts when the circuit opens and ends when it closes or the scope is disposed; state changes and reconnects do not reset it.
/// Without a registered validator nothing runs. The result must pass the admin policy (host policy plus role mapping, the rule that guards the entry) with
/// the same subject; anything else revokes the session.
/// </summary>
internal sealed partial class AdminSessionRevalidator(
    AuthenticationStateProvider authentication,
    IAuthorizationService authorization,
    IOptions<ForgeCmsAdminOptions> options,
    AdminSessionState session,
    TimeProvider time,
    ILogger<AdminSessionRevalidator> logger,
    IAdminSignInValidator? validator = null
) : CircuitHandler, IDisposable
{
    internal static readonly TimeSpan ValidationTimeout = TimeSpan.FromSeconds(30);

    private readonly object _gate = new();
    private CancellationTokenSource? _stop;
    private PeriodicTimer? _timer;
    private Task<AuthenticationState>? _latest;
    private Task? _loop;
    private int _completedChecks;

    /// <summary>The number of finished checks (test aid).</summary>
    internal int CompletedChecks => Volatile.Read(ref _completedChecks);

    internal bool IsRunning => _loop is { IsCompleted: false };

    public override Task OnCircuitOpenedAsync(Circuit circuit, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (validator is null)
        {
            return Task.CompletedTask;
        }

        lock (_gate)
        {
            if (_loop is not null)
            {
                return Task.CompletedTask;
            }

            // The timer exists before this method returns, so no tick is lost between opening and the first wait.
            _timer = new PeriodicTimer(options.Value.SessionRevalidationInterval, time);
            _stop = new CancellationTokenSource();
            authentication.AuthenticationStateChanged += OnChanged;
            var (timer, token) = (_timer, _stop.Token);
            _loop = Task.Run(() => RunAsync(validator, timer, token), CancellationToken.None);
        }

        return Task.CompletedTask;
    }

    public override Task OnCircuitClosedAsync(Circuit circuit, CancellationToken cancellationToken)
    {
        // A cancelled token must not keep the loop alive: the scope's disposal stops it as well.
        cancellationToken.ThrowIfCancellationRequested();
        Stop();
        return Task.CompletedTask;
    }

    public void Dispose()
    {
        Stop();
        lock (_gate)
        {
            _timer?.Dispose();
            _stop?.Dispose();
        }
    }

    // The state is read fresh on every tick; the event only keeps the newest state task the provider announced.
    private void OnChanged(Task<AuthenticationState> state) => _latest = state;

    private void Stop()
    {
        lock (_gate)
        {
            if (_stop is not null)
            {
                authentication.AuthenticationStateChanged -= OnChanged;
            }

            _stop?.Cancel();
        }
    }

    private async Task RunAsync(IAdminSignInValidator validator, PeriodicTimer timer, CancellationToken stop)
    {
        stop.ThrowIfCancellationRequested();
        try
        {
            while (await timer.WaitForNextTickAsync(stop).ConfigureAwait(false))
            {
                var holds = await CheckAsync(validator, stop).ConfigureAwait(false);
                if (!holds)
                {
                    Revoke();
                }

                _ = Interlocked.Increment(ref _completedChecks);
                if (!holds)
                {
                    timer.Dispose();
                    return;
                }
            }
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
    }

    private async Task<bool> CheckAsync(IAdminSignInValidator validator, CancellationToken stop)
    {
        stop.ThrowIfCancellationRequested();
        using var timeout = new CancellationTokenSource(ValidationTimeout, time);
        try
        {
            var state = await (_latest ?? authentication.GetAuthenticationStateAsync()).ConfigureAwait(false);
            var current = state?.User;
            if (current is null)
            {
                return false;
            }

            using var linked = CancellationTokenSource.CreateLinkedTokenSource(stop, timeout.Token);
            // WaitAsync also cuts off a validator that ignores its token.
            var refreshed = await validator
                .RevalidateAsync(current, linked.Token)
                .AsTask()
                .WaitAsync(linked.Token)
                .ConfigureAwait(false);
            if (refreshed is null)
            {
                LogEnded(logger);
                return false;
            }

            if (!await IsStillAdmittedAsync(current, refreshed).ConfigureAwait(false))
            {
                LogRefused(logger);
                return false;
            }

            if (authentication is not IHostEnvironmentAuthenticationStateProvider host)
            {
                LogNotApplicable(logger);
                return false;
            }

            // The provider's change event clears what the actor service and the authorizer kept.
            host.SetAuthenticationState(Task.FromResult(new AuthenticationState(refreshed)));
            return true;
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException) when (timeout.IsCancellationRequested)
        {
            LogTimeout(logger);
            return false;
        }
        catch (Exception ex)
        {
            LogFailure(logger, ex.GetType().Name);
            return false;
        }
    }

    // The same rule that guards the entry (host policy plus a mapped role, via ForgeCmsAdminOptions.Policy) and the same subject.
    private async Task<bool> IsStillAdmittedAsync(ClaimsPrincipal current, ClaimsPrincipal refreshed)
    {
        var policy = options.Value.Policy;
        var subject = AdminRoles.Subject(refreshed);
        if (
            policy is null
            || refreshed.Identity?.IsAuthenticated != true
            || subject is null
            || subject != AdminRoles.Subject(current)
        )
        {
            return false;
        }

        return (await authorization.AuthorizeAsync(refreshed, null, policy).ConfigureAwait(false)).Succeeded;
    }

    private void Revoke()
    {
        session.Revoke();
        if (authentication is not IHostEnvironmentAuthenticationStateProvider host)
        {
            return;
        }

        try
        {
            host.SetAuthenticationState(
                Task.FromResult(new AuthenticationState(new ClaimsPrincipal(new ClaimsIdentity())))
            );
        }
        catch (Exception ex)
        {
            LogFailure(logger, ex.GetType().Name);
        }
    }

    [LoggerMessage(
        Level = LogLevel.Information,
        Message = "The sign-in of an admin circuit ended; the session is revoked."
    )]
    private static partial void LogEnded(ILogger logger);

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "The revalidated sign-in no longer passes the admin policy or changed its subject; the session is revoked."
    )]
    private static partial void LogRefused(ILogger logger);

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "The authentication state provider cannot take a refreshed sign-in; the session is revoked."
    )]
    private static partial void LogNotApplicable(ILogger logger);

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "The sign-in validation took longer than 30 seconds; the session is revoked."
    )]
    private static partial void LogTimeout(ILogger logger);

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "The sign-in validation failed ({ExceptionType}); the session is revoked."
    )]
    private static partial void LogFailure(ILogger logger, string exceptionType);
}
