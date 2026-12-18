namespace NetEvolve.ForgeCMS.Admin.Roles;

/// <summary>
/// The roles of the admin. Admin includes Editor and Editor includes Author. A user holds the union of the rights of all roles
/// that the claim mapping (<see cref="Authorization.ForgeCmsAdminOptions.MapRoles"/>) grants.
/// </summary>
public enum AdminRole
{
    /// <summary>Creates drafts, edits and deletes only own drafts and uploads new assets. Never publishes.</summary>
    Author = 0,

    /// <summary>Everything an Author may do, plus edits, publishes and deletes all content, replaces assets and sees diagnostics.</summary>
    Editor = 1,

    /// <summary>Everything an Editor may do, plus deletes assets and manages settings and migration.</summary>
    Admin = 2,
}
