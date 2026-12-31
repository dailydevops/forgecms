namespace NetEvolve.ForgeCMS.Tests.Unit.Admin.Import;

using Bunit;
using NetEvolve.ForgeCMS.Admin.Import;
using NetEvolve.ForgeCMS.Tests.Unit.Admin.Roles;

public class ImportNavTests
{
    [Test]
    public async Task Admin_SeesTheLink()
    {
        using var host = new ImportHost();

        var cut = host.Roles.Context.Render<ImportNav>();

        _ = await Assert.That(cut.Find("a").TextContent).IsEqualTo("Import");
        _ = await Assert.That(cut.Find("a").GetAttribute("href")).EndsWith("import");
    }

    [Test]
    [Arguments(RoleHost.AuthorClaim)]
    [Arguments(RoleHost.EditorClaim)]
    [Arguments(null)]
    public async Task OtherRoles_SeeNothing(string? role)
    {
        using var host = new ImportHost(role);

        var cut = host.Roles.Context.Render<ImportNav>();

        _ = await Assert.That(cut.Markup.Trim()).IsEmpty();
    }

    [Test]
    public async Task RoleChange_ShowsAndHidesTheLink_AndDisposeStopsListening()
    {
        using var host = new ImportHost(RoleHost.AuthorClaim);
        var cut = host.Roles.Context.Render<ImportNav>();

        host.Roles.State.Replace("author-1", RoleHost.AdminClaim, raise: true);
        await cut.WaitForStateAsync(() => cut.FindAll("a").Count == 1);
        host.Roles.State.Replace("author-1", RoleHost.AuthorClaim, raise: true);
        await cut.WaitForStateAsync(() => cut.FindAll("a").Count == 0);
        var markup = cut.Markup;
        cut.Dispose();
        host.Roles.State.Replace("author-1", RoleHost.AdminClaim, raise: true);

        _ = await Assert.That(markup.Trim()).IsEmpty();
    }
}
