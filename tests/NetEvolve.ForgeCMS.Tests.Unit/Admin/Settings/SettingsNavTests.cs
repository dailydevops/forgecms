namespace NetEvolve.ForgeCMS.Tests.Unit.Admin.Settings;

using Bunit;
using NetEvolve.ForgeCMS.Admin.Settings;
using NetEvolve.ForgeCMS.Tests.Unit.Admin.Roles;

public class SettingsNavTests
{
    [Test]
    public async Task Admin_SeesTheLink()
    {
        using var host = new RoleHost(RoleHost.AdminClaim);

        var cut = host.Context.Render<SettingsNav>();

        _ = await Assert.That(cut.Find("a").TextContent).IsEqualTo("Settings");
        _ = await Assert.That(cut.Find("a").GetAttribute("href")).EndsWith("settings");
    }

    [Test]
    [Arguments(RoleHost.AuthorClaim)]
    [Arguments(RoleHost.EditorClaim)]
    [Arguments(null)]
    public async Task OtherRoles_SeeNothing(string? role)
    {
        using var host = new RoleHost(role);

        var cut = host.Context.Render<SettingsNav>();

        _ = await Assert.That(cut.Markup.Trim()).IsEmpty();
    }

    [Test]
    public async Task ChangeOfRoles_UpdatesTheLink()
    {
        using var host = new RoleHost(RoleHost.AuthorClaim);
        var cut = host.Context.Render<SettingsNav>();

        host.State.Replace("author-1", RoleHost.AdminClaim, raise: true);
        await cut.WaitForAssertionAsync(() => cut.Find("a"));

        host.State.Replace("author-1", RoleHost.AuthorClaim, raise: true);
        await cut.WaitForStateAsync(() => cut.FindAll("a").Count == 0);
    }
}
