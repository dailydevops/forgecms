namespace NetEvolve.ForgeCMS.Tests.Unit.Admin.Shell;

using Bunit;
using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Authorization;
using NetEvolve.ForgeCMS.Abstractions.Plugins;
using NetEvolve.ForgeCMS.Admin.Shell;
using NetEvolve.ForgeCMS.Tests.Unit.Admin.Audit;
using NetEvolve.ForgeCMS.Tests.Unit.Admin.Roles;

public class PluginNavigationItemTests
{
    private static readonly ForgeAdminNavigationItem Open = new("Open <b>", "/plugins/sample/open", 1);
    private static readonly ForgeAdminNavigationItem Closed = Open with { RequiredRight = CmsRight.ManageSettings };

    private static IRenderedComponent<PluginNavigationItem> Render(RoleHost host, ForgeAdminNavigationItem item) =>
        host.Context.Render<PluginNavigationItem>(p => p.Add(x => x.Item, item));

    [Test]
    [Arguments(RoleHost.AuthorClaim)]
    [Arguments(RoleHost.AdminClaim)]
    public async Task ItemWithoutARight_IsRenderedForEveryone_Encoded(string role)
    {
        using var host = new RoleHost(role);

        var cut = Render(host, Open);

        _ = await Assert.That(cut.Markup).Contains(">Open &lt;b&gt;</a>");
    }

    [Test]
    public async Task ItemWithARight_IsRenderedOnlyForUsersWithIt()
    {
        using var admin = new RoleHost(RoleHost.AdminClaim);
        using var author = new RoleHost(RoleHost.AuthorClaim);

        _ = await Assert.That(Render(admin, Closed).Markup).Contains("Open &lt;b&gt;");
        _ = await Assert.That(Render(author, Closed).Markup).IsEmpty();
    }

    [Test]
    public async Task ItemWithARight_FailsClosed()
    {
        using var host = new RoleHost(RoleHost.AdminClaim);
        _ = host.Context.Services.AddScoped<ICmsAuthorizer>(_ => new ThrowingAuthorizer());

        _ = await Assert.That(Render(host, Closed).Markup).IsEmpty();
    }

    [Test]
    public async Task ItemWithARight_FollowsAChangedAuthenticationState()
    {
        using var host = new RoleHost(RoleHost.AuthorClaim);
        var cut = Render(host, Closed);
        _ = await Assert.That(cut.Markup).IsEmpty();

        host.State.Replace("author-1", RoleHost.AdminClaim, raise: true);
        await cut.WaitForStateAsync(() => cut.Markup.Length > 0);
        _ = await Assert.That(cut.Markup).Contains("Open &lt;b&gt;");

        host.State.Replace("author-1", RoleHost.AuthorClaim, raise: true);
        await cut.WaitForStateAsync(() => cut.Markup.Length == 0);
        _ = await Assert.That(cut.Markup).IsEmpty();
    }
}
