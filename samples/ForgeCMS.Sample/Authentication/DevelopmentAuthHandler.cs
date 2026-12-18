namespace ForgeCMS.Sample.Authentication;

using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

/// <summary>
/// Development only: signs in one fixed, synthetic user. The role is the admin role unless <c>Sample:DevelopmentAuth:Role</c> chooses
/// <c>editor</c> or <c>author</c>. It is never registered outside <c>Development</c>.
/// </summary>
internal sealed class DevelopmentAuthHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder,
    IConfiguration configuration
) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string SchemeName = "Development";
    public const string AdminRole = "cms-admin";
    public const string EditorRole = "cms-editor";
    public const string AuthorRole = "cms-author";

    /// <summary>The configuration key that chooses the role of the development user: <c>admin</c> (default), <c>editor</c> or <c>author</c>.</summary>
    public const string RoleKey = "Sample:DevelopmentAuth:Role";

    /// <summary>The role claim for a configured name, or <see langword="null"/> for an unknown name. Empty means the default, admin.</summary>
    public static string? RoleClaimFor(string? name) =>
        string.IsNullOrEmpty(name)
            ? AdminRole
            : name switch
            {
                "admin" => AdminRole,
                "editor" => EditorRole,
                "author" => AuthorRole,
                _ => null,
            };

    /// <summary>The configuration key that asks for this handler; outside <c>Development</c> it makes the start fail.</summary>
    public const string EnabledKey = "Sample:DevelopmentAuth:Enabled";

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var identity = new ClaimsIdentity(
            [
                new Claim(ClaimTypes.Name, "dev-user"),
                new Claim("sub", "dev-user"),
                new Claim("role", RoleClaimFor(configuration[RoleKey]) ?? AdminRole),
            ],
            SchemeName
        );
        return Task.FromResult(
            AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), SchemeName))
        );
    }
}
