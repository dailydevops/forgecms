namespace NetEvolve.ForgeCMS.Tests.Integration.Plugins;

using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Messaging;
using NetEvolve.ForgeCMS.Abstractions.Templates;
using NetEvolve.ForgeCMS.Admin.Authorization;
using NetEvolve.ForgeCMS.Admin.Shell;
using NetEvolve.ForgeCMS.Templates;
using NetEvolve.ForgeCMS.Tests.Integration.Admin.Authorization;
using NetEvolve.ForgeCMS.Tests.Integration.Routing;

/// <summary>The sample plugin on a real host: a directive, a slot, a head contribution, an event handler, an admin page and a navigation entry.</summary>
public class SamplePluginTests
{
    private static async Task<RoutingHost> StartAsync(SampleContentHandler handler, CancellationToken ct) =>
        await RoutingHost.StartAsync(
            StandardSite.Collections(),
            [
                .. StandardSite.Pages(),
                new SeedPage("pages/stamp.md", "Stamp page", "Before\n\n::sample-stamp{title=\"Hello\"}\n\nAfter"),
            ],
            services: s =>
            {
                _ = new PluginTestBuilder(s).ReplaceTemplate<SiteLayout, HeadSiteLayout>().AddSample(handler);
                _ = s.AddAuthentication(TestAuthHandler.SchemeName)
                    .AddScheme<AuthenticationSchemeOptions, TestAuthHandler>(TestAuthHandler.SchemeName, null);
                _ = s.AddForgeCmsAdmin(AdminHost.RequireAdminRole);
            },
            endpoints: app => _ = app.MapForgeCmsAdmin("/admin"),
            cancellationToken: ct
        );

    private static Action<Microsoft.AspNetCore.Http.IHeaderDictionary> Role(string role) =>
        h => h[TestAuthHandler.RoleHeader] = role;

    [Test]
    public async Task Page_UsesTheDirectiveTheNestedSlotAndTheHeadContribution(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(new SampleContentHandler(), ct);

        var response = await host.GetAsync("/stamp", cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(200);
        _ = await Assert
            .That(response.Body)
            .Contains("<span class=\"sample-stamp\">stamp:Hello<em>banner:Hello</em></span>");
        _ = await Assert
            .That(response.Body)
            .Contains("<head><title>Stamp page</title><meta name=\"sample-plugin\" content=\"on\" /></head>");
    }

    [Test]
    public async Task Page_WithoutTheDirective_StillGetsTheHeadContribution(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(new SampleContentHandler(), ct);

        var response = await host.GetAsync("/about", cancellationToken: ct);

        _ = await Assert.That(response.Body).Contains("<meta name=\"sample-plugin\" content=\"on\" />");
    }

    [Test]
    public async Task EventHandler_Failing_DoesNotFailThePublish(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var handler = new SampleContentHandler { Fail = true };
        await using var host = await StartAsync(handler, ct);

        await host.PublishAsync(
            new ContentChanged
            {
                ContentId = ContentId.New(),
                Path = new ContentPath("pages/about.md"),
                Kind = ChangeKind.Updated,
                SubjectId = "user-synthetic",
            },
            ct
        );

        _ = await Assert.That(handler.Handled).IsEqualTo(1);
    }

    [Test]
    public async Task AdminPage_Anonymous_IsChallenged(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(new SampleContentHandler(), ct);

        var response = await host.GetAsync("/admin/plugins/sample/overview", cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(401);
        _ = await Assert.That(response.Body).DoesNotContain("Sample plugin overview");
    }

    [Test]
    public async Task AdminPage_WithoutTheRight_IsForbidden(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(new SampleContentHandler(), ct);

        var response = await host.GetAsync(
            "/admin/plugins/sample/overview",
            headers: Role("other-role"),
            cancellationToken: ct
        );

        _ = await Assert.That(response.Status).IsEqualTo(403);
        _ = await Assert.That(response.Body).DoesNotContain("Sample plugin overview");
    }

    [Test]
    public async Task AdminPage_WithTheRight_IsServedWithTheEncodedNavigationEntry(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(new SampleContentHandler(), ct);

        var response = await host.GetAsync(
            "/admin/plugins/sample/overview",
            headers: Role(AdminHost.RequiredRole),
            cancellationToken: ct
        );

        _ = await Assert.That(response.Status).IsEqualTo(200);
        _ = await Assert.That(response.Body).Contains("Sample plugin overview");
        _ = await Assert.That(response.Body).Contains(">Sample &lt;i&gt;plugin&lt;/i&gt;</a>");
        _ = await Assert.That(response.Body).DoesNotContain("<i>plugin</i>");
        _ = await Assert.That(response.Body).Contains("href=\"http://localhost/admin/plugins/sample/overview\"");
    }

    [Test]
    public async Task AdminPage_IsNotServedOutsideTheAdmin(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(new SampleContentHandler(), ct);

        var response = await host.GetAsync(
            "/plugins/sample/overview",
            headers: Role(AdminHost.RequiredRole),
            cancellationToken: ct
        );

        _ = await Assert.That(response.Status).IsEqualTo(404);
        _ = await Assert.That(response.Body).DoesNotContain("Sample plugin overview");
    }

    [Test]
    public async Task AdminHome_WithoutPlugin_HasNoPluginEntry(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await RoutingHost.StartAsync(
            StandardSite.Collections(),
            StandardSite.Pages(),
            services: s =>
            {
                _ = s.AddAuthentication(TestAuthHandler.SchemeName)
                    .AddScheme<AuthenticationSchemeOptions, TestAuthHandler>(TestAuthHandler.SchemeName, null);
                _ = s.AddForgeCmsAdmin(AdminHost.RequireAdminRole);
            },
            endpoints: app => _ = app.MapForgeCmsAdmin("/admin"),
            cancellationToken: ct
        );

        var response = await host.GetAsync("/admin", headers: Role(AdminHost.RequiredRole), cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(200);
        _ = await Assert.That(response.Body).DoesNotContain("/plugins/");
    }
}
