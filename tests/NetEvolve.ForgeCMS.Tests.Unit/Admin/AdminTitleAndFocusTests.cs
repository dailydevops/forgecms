namespace NetEvolve.ForgeCMS.Tests.Unit.Admin;

using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Routing;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Admin.Content;
using NetEvolve.ForgeCMS.Admin.Shell;
using NetEvolve.ForgeCMS.Tests.Unit.Admin.Content;

public class AdminTitleAndFocusTests
{
    private static string RenderTitle<TPage>(
        ContentTestHost host,
        Action<ComponentParameterCollectionBuilder<TPage>>? p = null
    )
        where TPage : IComponent
    {
        var head = host.Context.Render<HeadOutlet>();
        _ = host.Context.Render<TPage>(p ?? (_ => { }));
        return head.Markup;
    }

    [Test]
    public async Task Dashboard_HasOwnTitle()
    {
        using var host = new ContentTestHost();
        _ = await Assert.That(RenderTitle<AdminHome>(host)).Contains("<title>Dashboard - ForgeCMS Admin</title>");
    }

    [Test]
    public async Task Overview_HasOwnTitle()
    {
        using var host = new ContentTestHost();
        _ = await Assert
            .That(RenderTitle<ContentOverviewPage>(host))
            .Contains("<title>Content - ForgeCMS Admin</title>");
    }

    [Test]
    public async Task List_TitleContainsCollectionNameAsText()
    {
        using var host = new ContentTestHost();
        var markup = RenderTitle<ContentListPage>(host, p => p.Add(c => c.Collection, "blog"));
        _ = await Assert.That(markup).Contains("<title>blog - ForgeCMS Admin</title>");
    }

    [Test]
    public async Task New_HasOwnTitle()
    {
        using var host = new ContentTestHost();
        var markup = RenderTitle<ContentEditPage>(host, p => p.Add(c => c.Collection, "blog"));
        _ = await Assert.That(markup).Contains("<title>New item in blog - ForgeCMS Admin</title>");
    }

    [Test]
    public async Task Edit_HasOwnTitle()
    {
        using var host = new ContentTestHost();
        _ = await host.SeedAsync("a", "Alpha");
        var markup = RenderTitle<ContentEditPage>(host, p =>
            p.Add(c => c.Collection, "blog").Add(c => c.Path, "blog/a.md")
        );
        _ = await Assert.That(markup).Contains("<title>Edit item in blog - ForgeCMS Admin</title>");
    }

    [Test]
    public async Task Router_FocusesH1AfterNavigation()
    {
        using var host = new ContentTestHost();
        _ = host.Context.AddAuthorization();
        var cut = host.Context.Render<AdminRoutes>();
        _ = await Assert.That(cut.FindComponent<FocusOnNavigate>().Instance.Selector).IsEqualTo("h1");
    }
}
