namespace ForgeCMS.Sample.Authentication;

using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

/// <summary>Development only: signs in one fixed, synthetic user holding the admin role. It is never registered outside <c>Development</c>.</summary>
internal sealed class DevelopmentAuthHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder
) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string SchemeName = "Development";
    public const string AdminRole = "cms-admin";

    /// <summary>The configuration key that asks for this handler; outside <c>Development</c> it makes the start fail.</summary>
    public const string EnabledKey = "Sample:DevelopmentAuth:Enabled";

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var identity = new ClaimsIdentity(
            [new Claim(ClaimTypes.Name, "dev-user"), new Claim("sub", "dev-user"), new Claim("role", AdminRole)],
            SchemeName
        );
        return Task.FromResult(
            AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), SchemeName))
        );
    }
}
