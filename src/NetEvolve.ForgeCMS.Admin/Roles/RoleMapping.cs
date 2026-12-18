namespace NetEvolve.ForgeCMS.Admin.Roles;

/// <summary>One claim (type and exact value) that grants roles.</summary>
internal sealed record RoleMapping(string ClaimType, string ClaimValue, IReadOnlyList<AdminRole> Roles);
