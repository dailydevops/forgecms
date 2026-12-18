namespace NetEvolve.ForgeCMS.Tests.Unit.Admin.Roles;

using System.Security.Claims;
using Microsoft.Extensions.Options;
using NetEvolve.ForgeCMS.Abstractions.Authorization;
using NetEvolve.ForgeCMS.Admin.Authorization;
using NetEvolve.ForgeCMS.Admin.Roles;

public class AdminRolesTests
{
    [Test]
    public async Task Rights_AuthorIsIncludedInEditorAndEditorInAdmin()
    {
        var author = AdminRoles.RightsOf(AdminRole.Author);
        var editor = AdminRoles.RightsOf(AdminRole.Editor);
        var admin = AdminRoles.RightsOf(AdminRole.Admin);

        _ = await Assert.That(author.All(editor.Contains)).IsTrue();
        _ = await Assert.That(editor.All(admin.Contains)).IsTrue();
        _ = await Assert.That(author).IsEquivalentTo([CmsRight.CreateDraft, CmsRight.EditOwn, CmsRight.UploadAsset]);
        _ = await Assert.That(admin.Count).IsEqualTo(Enum.GetValues<CmsRight>().Length);
        _ = await Assert.That(AdminRoles.RightsOf((AdminRole)99)).IsEmpty();
    }

    [Test]
    public async Task Resolve_UnionOfAllMatchingMappings()
    {
        var mappings = new List<RoleMapping>
        {
            new("groups", "writers", [AdminRole.Author]),
            new("groups", "chiefs", [AdminRole.Editor]),
        };
        var user = new ClaimsPrincipal(
            new ClaimsIdentity([new Claim("groups", "writers"), new Claim("groups", "chiefs")], "Test")
        );

        var roles = AdminRoles.Resolve(user, mappings);

        _ = await Assert.That(roles).IsEquivalentTo([AdminRole.Author, AdminRole.Editor]);
    }

    [Test]
    public async Task Resolve_IsExactAndNeedsAnAuthenticatedUser()
    {
        var mappings = new List<RoleMapping> { new("role", "Editor", [AdminRole.Editor]) };

        var wrongCase = new ClaimsPrincipal(new ClaimsIdentity([new Claim("role", "editor")], "Test"));
        var anonymous = new ClaimsPrincipal(new ClaimsIdentity([new Claim("role", "Editor")]));

        _ = await Assert.That(AdminRoles.Resolve(wrongCase, mappings)).IsEmpty();
        _ = await Assert.That(AdminRoles.Resolve(anonymous, mappings)).IsEmpty();
        _ = await Assert.That(AdminRoles.Resolve(null, mappings)).IsEmpty();
    }

    [Test]
    [Arguments("", "v")]
    [Arguments("t", "")]
    [Arguments("t\nx", "v")]
    public async Task MapRoles_InvalidClaim_Throws(string type, string value)
    {
        var options = new ForgeCmsAdminOptions();

        _ = await Assert.That(() => options.MapRoles(type, value, AdminRole.Author)).Throws<ArgumentException>();
    }

    [Test]
    public async Task MapRoles_TooLongClaimNoRolesUndefinedRole_Throw()
    {
        var options = new ForgeCmsAdminOptions();

        _ = await Assert
            .That(() =>
                options.MapRoles(new string('a', ForgeCmsAdminOptions.MaxClaimLength + 1), "v", AdminRole.Author)
            )
            .Throws<ArgumentException>();
        _ = await Assert.That(() => options.MapRoles("t", "v")).Throws<ArgumentException>();
        _ = await Assert.That(() => options.MapRoles("t", "v", (AdminRole)42)).Throws<ArgumentException>();
        _ = await Assert.That(() => options.MapRoles("t", "v", null!)).Throws<ArgumentNullException>();
    }

    [Test]
    public async Task MapRoles_MoreThanTheLimit_Throws()
    {
        var options = new ForgeCmsAdminOptions();
        for (var i = 0; i < ForgeCmsAdminOptions.MaxRoleMappings; i++)
        {
            options.MapRoles("t", "v" + i, AdminRole.Author);
        }

        _ = await Assert.That(() => options.MapRoles("t", "extra", AdminRole.Author)).Throws<ArgumentException>();
    }

    [Test]
    public async Task Policy_NeedsTheHostPolicyAndAMappedRole()
    {
        var options = new ForgeCmsAdminOptions();
        _ = await Assert.That(options.Policy).IsNull();
        options.RequirePolicy(p => p.RequireClaim("role", "x"));
        options.MapRoles("role", "x", AdminRole.Author);

        var policy = options.Policy!;

        _ = await Assert.That(policy.Requirements.Count).IsEqualTo(3);
        _ = await Assert.That(ReferenceEquals(policy, options.Policy)).IsTrue();
    }

    [Test]
    public async Task Validator_WithoutMapping_FailsAndWithMapping_Succeeds()
    {
        var validator = new ForgeCmsAdminOptionsValidator();
        var options = new ForgeCmsAdminOptions();
        options.RequirePolicy(p => p.RequireClaim("role", "x"));

        _ = await Assert.That(validator.Validate(null, options).Failed).IsTrue();
        options.MapRoles("role", "x", AdminRole.Admin);
        _ = await Assert.That(validator.Validate(null, options)).IsEqualTo(ValidateOptionsResult.Success);
    }
}
