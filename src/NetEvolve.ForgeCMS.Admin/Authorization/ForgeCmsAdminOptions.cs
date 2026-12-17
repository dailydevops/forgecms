namespace NetEvolve.ForgeCMS.Admin.Authorization;

using Microsoft.AspNetCore.Authorization;

/// <summary>Options of the ForgeCMS admin. There is no default policy: the admin is unreachable until the host configures one.</summary>
public sealed class ForgeCmsAdminOptions
{
    /// <summary>Gets the authorization policy applied to every admin route and the Blazor hub, or <see langword="null"/> when none is configured.</summary>
    public AuthorizationPolicy? Policy { get; private set; }

    /// <summary>
    /// Sets the policy every admin request must satisfy. An authenticated user is always required in addition to what
    /// <paramref name="configure"/> adds.
    /// </summary>
    /// <param name="configure">Adds the requirements, for example <c>p =&gt; p.RequireClaim("role", "cms-admin")</c>.</param>
    /// <exception cref="InvalidOperationException">The policy has no requirement besides authentication.</exception>
    public void RequirePolicy(Action<AuthorizationPolicyBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);

        var builder = new AuthorizationPolicyBuilder().RequireAuthenticatedUser();
        configure(builder);
        // ponytail: "authenticated only" is rejected on purpose; public OIDC providers would make that "anyone".
        if (builder.Requirements.Count < 2)
        {
            throw new InvalidOperationException(
                "The admin policy must add at least one requirement besides an authenticated user."
            );
        }

        Policy = builder.Build();
    }
}
