namespace NetEvolve.ForgeCMS.Admin.Authorization;

using System.Security.Claims;

/// <summary>
/// Supplied by the host to check, at a fixed interval, that the sign-in of an open admin circuit still holds (for example by running the
/// host's cookie validation again). Register it scoped (or singleton); without a registration the admin never rechecks an open circuit.
/// </summary>
/// <remarks>
/// The admin applies the result itself: it runs the admin policy and the role mapping on the returned principal again and requires the
/// same subject identifier (<c>sub</c>, else the name identifier claim). An exception, a result that takes longer than 30 seconds, <see langword="null"/>,
/// another subject, a failed policy or a missing role end the session (fail closed). The admin never registers or replaces the host's
/// <see cref="Microsoft.AspNetCore.Components.Authorization.AuthenticationStateProvider"/>.
/// </remarks>
public interface IAdminSignInValidator
{
    /// <summary>Checks the sign-in of the circuit.</summary>
    /// <param name="current">The user of the circuit's current authentication state.</param>
    /// <param name="cancellationToken">Cancelled when the validation takes longer than 30 seconds or the circuit ends.</param>
    /// <returns><see langword="null"/> when the sign-in ended; otherwise the user to use from now on (with refreshed claims).</returns>
    ValueTask<ClaimsPrincipal?> RevalidateAsync(ClaimsPrincipal current, CancellationToken cancellationToken);
}
