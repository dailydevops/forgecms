namespace NetEvolve.ForgeCMS.Admin.Authorization;

using Microsoft.AspNetCore.Authorization;

/// <summary>Options of the ForgeCMS admin. There is no default policy: the admin is unreachable until the host configures one.</summary>
public sealed class ForgeCmsAdminOptions
{
    /// <summary>Gets the authorization policy applied to every admin route and the Blazor hub, or <see langword="null"/> when none is configured.</summary>
    public AuthorizationPolicy? Policy { get; private set; }

    /// <summary>
    /// Gets the cultures the admin offers, matched against the browser's <c>Accept-Language</c> header. The default is <c>en</c> and <c>de</c>.
    /// Add the name of a culture to offer a language for which the host ships texts as satellite assemblies of the admin's resources.
    /// English is always offered, even when it is removed here, and is the fallback for every other language. Names must be valid culture
    /// names; at most <see cref="MaxSupportedCultures"/> entries are allowed. An invalid list stops the start.
    /// </summary>
    public IList<string> SupportedCultures { get; } = ["en", "de"];

    /// <summary>The largest number of entries <see cref="SupportedCultures"/> may have.</summary>
    public const int MaxSupportedCultures = 32;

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
