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

    [Test]
    public async Task List_UnknownCollection_TitleIsNotFound()
    {
        using var host = new ContentTestHost();
        var markup = RenderTitle<ContentListPage>(host, p => p.Add(c => c.Collection, "nope"));
        _ = await Assert.That(markup).Contains("<title>Collection not found. - ForgeCMS Admin</title>");
    }

    [Test]
    public async Task Edit_UnknownCollection_TitleIsNotFound()
    {
        using var host = new ContentTestHost();
        var markup = RenderTitle<ContentEditPage>(host, p => p.Add(c => c.Collection, "nope"));
        _ = await Assert.That(markup).Contains("<title>Collection not found. - ForgeCMS Admin</title>");
    }

    [Test]
    public async Task Edit_UnknownItem_TitleIsNotFound()
    {
        using var host = new ContentTestHost();
        var markup = RenderTitle<ContentEditPage>(host, p =>
            p.Add(c => c.Collection, "blog").Add(c => c.Path, "blog/missing.md")
        );
        _ = await Assert.That(markup).Contains("<title>Content item not found. - ForgeCMS Admin</title>");
    }

    [Test]
    public async Task Edit_Heading_StaysFocusable()
    {
        using var host = new ContentTestHost();
        _ = await host.SeedAsync("a", "Alpha");
        var cut = host.Context.Render<ContentEditPage>(p =>
            p.Add(c => c.Collection, "blog").Add(c => c.Path, "blog/a.md")
        );
        _ = await Assert.That(cut.Find("h1").GetAttribute("tabindex")).IsEqualTo("-1");
    }

    [Test]
    public async Task Router_UnknownRoute_HasTitleAndFocusableHeading()
    {
        using var host = new ContentTestHost();
        _ = host.Context.AddAuthorization();
        host.Context.Services.GetRequiredService<NavigationManager>().NavigateTo("/no-such-page");
        var head = host.Context.Render<HeadOutlet>();
        var cut = host.Context.Render<AdminRoutes>();
        _ = await Assert.That(head.Markup).Contains("<title>Page not found - ForgeCMS Admin</title>");
        _ = await Assert.That(cut.Find("h1").GetAttribute("tabindex")).IsEqualTo("-1");
    }

    private static IRenderedComponent<IComponent> RenderState(ContentTestHost host, string state) =>
        state switch
        {
            "dashboard" => host.Context.Render<AdminHome>(),
            "overview" => host.Context.Render<ContentOverviewPage>(),
            "list" => host.Context.Render<ContentListPage>(p => p.Add(c => c.Collection, "blog")),
            "list-unknown" => host.Context.Render<ContentListPage>(p => p.Add(c => c.Collection, "nope")),
            "new" => host.Context.Render<ContentEditPage>(p => p.Add(c => c.Collection, "blog")),
            "edit" => host.Context.Render<ContentEditPage>(p =>
                p.Add(c => c.Collection, "blog").Add(c => c.Path, "blog/a.md")
            ),
            "edit-unknown-collection" => host.Context.Render<ContentEditPage>(p => p.Add(c => c.Collection, "nope")),
            _ => host.Context.Render<ContentEditPage>(p =>
                p.Add(c => c.Collection, "blog").Add(c => c.Path, "blog/missing.md")
            ),
        };

    [Test]
    [Arguments("dashboard")]
    [Arguments("overview")]
    [Arguments("list")]
    [Arguments("list-unknown")]
    [Arguments("new")]
    [Arguments("edit")]
    [Arguments("edit-unknown-collection")]
    [Arguments("edit-unknown-item")]
    public async Task EveryPageState_HasExactlyOneFocusableH1(string state)
    {
        using var host = new ContentTestHost();
        _ = await host.SeedAsync("a", "Alpha");
        var headings = RenderState(host, state).FindAll("h1");
        _ = await Assert.That(headings.Count).IsEqualTo(1);
        _ = await Assert.That(headings[0].GetAttribute("tabindex")).IsEqualTo("-1");
    }
}
