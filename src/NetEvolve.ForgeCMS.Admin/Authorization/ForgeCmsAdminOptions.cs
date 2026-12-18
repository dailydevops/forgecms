namespace NetEvolve.ForgeCMS.Admin.Authorization;

using Microsoft.AspNetCore.Authorization;
using NetEvolve.ForgeCMS.Admin.Roles;

/// <summary>Options of the ForgeCMS admin. There is no default policy: the admin is unreachable until the host configures one.</summary>
public sealed class ForgeCmsAdminOptions
{
    private AuthorizationPolicy? _hostPolicy;
    private AuthorizationPolicy? _effectivePolicy;

    /// <summary>
    /// Gets the policy every admin route, the Blazor hub, the actor and the draft preview apply, or <see langword="null"/> when
    /// <see cref="RequirePolicy"/> was not called. It is the host's policy (the entrance) plus the requirement that the user holds at least one
    /// role mapped by <see cref="MapRoles"/>: a signed-in user without a role gets 403, and nobody gets in before a role is mapped.
    /// </summary>
    public AuthorizationPolicy? Policy =>
        _hostPolicy is null
            ? null
            : _effectivePolicy ??= new AuthorizationPolicyBuilder()
                .Combine(_hostPolicy)
                .RequireAssertion(context => AdminRoles.Resolve(context.User, RoleMappings).Count > 0)
                .Build();

    /// <summary>The largest number of role mappings <see cref="MapRoles"/> accepts.</summary>
    public const int MaxRoleMappings = 64;

    /// <summary>The longest claim type or claim value <see cref="MapRoles"/> accepts.</summary>
    public const int MaxClaimLength = 256;

    internal List<RoleMapping> RoleMappings { get; } = [];

    /// <summary>
    /// Maps a claim to roles: a user who carries the claim (<paramref name="claimType"/> with exactly <paramref name="claimValue"/>)
    /// holds the <paramref name="roles"/>. Call it once per claim value; a user who matches several mappings holds the union of the roles.
    /// At least one mapping is required: a signed-in user without a mapped role gets no access (403), and a missing mapping stops the start.
    /// </summary>
    /// <param name="claimType">The claim type, for example <c>role</c> or <c>groups</c>.</param>
    /// <param name="claimValue">The claim value that grants the roles.</param>
    /// <param name="roles">One or more roles.</param>
    /// <exception cref="ArgumentException">An argument is empty, too long (<see cref="MaxClaimLength"/>), contains control characters, a role is undefined, or <see cref="MaxRoleMappings"/> is exceeded.</exception>
    public void MapRoles(string claimType, string claimValue, params AdminRole[] roles)
    {
        ValidateClaimPart(claimType, nameof(claimType));
        ValidateClaimPart(claimValue, nameof(claimValue));
        ArgumentNullException.ThrowIfNull(roles);
        if (roles.Length == 0 || roles.Length > 3 || roles.Any(static r => !Enum.IsDefined(r)))
        {
            throw new ArgumentException("Give one to three defined roles.", nameof(roles));
        }

        if (RoleMappings.Count >= MaxRoleMappings)
        {
            throw new ArgumentException($"At most {MaxRoleMappings} role mappings are allowed.", nameof(claimType));
        }

        RoleMappings.Add(new RoleMapping(claimType, claimValue, [.. roles.Distinct()]));
        _effectivePolicy = null;
    }

    private static void ValidateClaimPart(string? value, string name)
    {
        if (string.IsNullOrEmpty(value) || value.Length > MaxClaimLength || value.Any(char.IsControl))
        {
            throw new ArgumentException(
                $"The value must have 1 to {MaxClaimLength} characters and no control characters.",
                name
            );
        }
    }

    /// <summary>
    /// Gets the cultures the admin offers, matched against the browser's <c>Accept-Language</c> header. The default is <c>en</c> and <c>de</c>.
    /// Add the name of a culture to offer a language for which the host ships texts as satellite assemblies of the admin's resources.
    /// English is always offered, even when it is removed here, and is the fallback for every other language. Names must be valid culture
    /// names; at most <see cref="MaxSupportedCultures"/> entries are allowed. An invalid list stops the start.
    /// </summary>
    public IList<string> SupportedCultures { get; } = ["en", "de"];

    /// <summary>The largest number of entries <see cref="SupportedCultures"/> may have.</summary>
    public const int MaxSupportedCultures = 32;

    /// <summary>The shortest <see cref="SessionRevalidationInterval"/>.</summary>
    public static readonly TimeSpan MinSessionRevalidationInterval = TimeSpan.FromMinutes(1);

    /// <summary>The longest <see cref="SessionRevalidationInterval"/>.</summary>
    public static readonly TimeSpan MaxSessionRevalidationInterval = TimeSpan.FromHours(1);

    /// <summary>
    /// Gets or sets how often an open admin circuit asks the host's <see cref="IAdminSignInValidator"/> whether the sign-in still holds. The timer
    /// runs per circuit from its start and is not reset by state changes. Default 5 minutes; from <see cref="MinSessionRevalidationInterval"/> to
    /// <see cref="MaxSessionRevalidationInterval"/>, otherwise the start fails. Has no effect without a registered validator.
    /// A removed right takes effect after this interval plus the 30 second validation timeout at the latest.
    /// </summary>
    public TimeSpan SessionRevalidationInterval { get; set; } = TimeSpan.FromMinutes(5);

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

        _hostPolicy = builder.Build();
        _effectivePolicy = null;
    }
}
