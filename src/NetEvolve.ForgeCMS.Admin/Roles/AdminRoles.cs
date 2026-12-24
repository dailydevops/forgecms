namespace NetEvolve.ForgeCMS.Admin.Roles;

using System.Security.Claims;
using NetEvolve.ForgeCMS.Abstractions.Authorization;

/// <summary>The fixed rights table of the three roles and the rules that read a role or a subject from a signed-in user.</summary>
internal static class AdminRoles
{
    private static readonly CmsRight[] AuthorRights = [CmsRight.CreateDraft, CmsRight.EditOwn, CmsRight.UploadAsset];

    private static readonly CmsRight[] EditorRights =
    [
        .. AuthorRights,
        CmsRight.EditAny,
        CmsRight.Publish,
        CmsRight.DeleteContent,
        CmsRight.ViewDiagnostics,
    ];

    private static readonly CmsRight[] AdminRights = [.. EditorRights, CmsRight.DeleteAsset, CmsRight.ManageSettings];

    /// <summary>Front matter keys only an actor with the edit-any right may set (the same list the core enforces).</summary>
    internal static readonly string[] ReservedKeys =
    [
        "cascade",
        "slot",
        "permalink",
        "owner",
        "author",
        "authors",
        "publishAt",
    ];

    internal static IReadOnlyList<CmsRight> RightsOf(AdminRole role) =>
        role switch
        {
            AdminRole.Author => AuthorRights,
            AdminRole.Editor => EditorRights,
            AdminRole.Admin => AdminRights,
            _ => [],
        };

    /// <summary>The roles the claims of the user grant; empty for an anonymous user or when no mapping matches.</summary>
    internal static IReadOnlySet<AdminRole> Resolve(ClaimsPrincipal? user, IEnumerable<RoleMapping> mappings)
    {
        var roles = new HashSet<AdminRole>();
        if (user?.Identity?.IsAuthenticated != true)
        {
            return roles;
        }

        foreach (var mapping in mappings)
        {
            if (user.HasClaim(c => c.Type == mapping.ClaimType && c.Value == mapping.ClaimValue))
            {
                roles.UnionWith(mapping.Roles);
            }
        }

        return roles;
    }

    internal static bool Has(IEnumerable<AdminRole> roles, CmsRight right) =>
        roles.Any(role => RightsOf(role).Contains(right));

    /// <summary>The stable subject identifier of the sign-in (claim <c>sub</c>, else the name identifier), or <see langword="null"/> when unusable.</summary>
    internal static string? Subject(ClaimsPrincipal? user)
    {
        var subject = (user?.FindFirst("sub") ?? user?.FindFirst(ClaimTypes.NameIdentifier))?.Value;
        return CmsActor.IsValidSubjectId(subject) ? subject : null;
    }
}
