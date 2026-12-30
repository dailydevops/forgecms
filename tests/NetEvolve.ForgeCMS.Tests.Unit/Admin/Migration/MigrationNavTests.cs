namespace NetEvolve.ForgeCMS.Tests.Unit.Admin.Migration;

using Bunit;
using NetEvolve.ForgeCMS.Admin.Migration;
using NetEvolve.ForgeCMS.Tests.Unit.Admin.Roles;

public class MigrationNavTests
{
    [Test]
    public async Task Admin_SeesTheLink()
    {
        using var host = new MigrationHost();

        var cut = host.Roles.Context.Render<MigrationNav>();

        _ = await Assert.That(cut.Find("a").TextContent).IsEqualTo("Migration");
        _ = await Assert.That(cut.Find("a").GetAttribute("href")).EndsWith("migration");
    }

    [Test]
    [Arguments(RoleHost.AuthorClaim)]
    [Arguments(RoleHost.EditorClaim)]
    [Arguments(null)]
    public async Task OtherRoles_SeeNothing(string? role)
    {
        using var host = new MigrationHost(role);

        var cut = host.Roles.Context.Render<MigrationNav>();

        _ = await Assert.That(cut.Markup.Trim()).IsEmpty();
    }
}
