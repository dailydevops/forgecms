namespace NetEvolve.ForgeCMS.Tests.Unit.Admin.Shell;

using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Authorization;
using NetEvolve.ForgeCMS.Abstractions.Plugins;
using NetEvolve.ForgeCMS.Admin.Shell;
using NetEvolve.ForgeCMS.Tests.Unit.Admin.Roles;

public class AdminRouteGateTests
{
    [RequiresAdminRight(CmsRight.ManageSettings)]
    private sealed class ProtectedPage : ComponentBase;

    private sealed class OpenPage : ComponentBase;

    private sealed class CountingAuthorizer(bool fail = false) : ICmsAuthorizer
    {
        public int Calls { get; private set; }

        public ValueTask<bool> HasPermissionAsync(CmsActor actor, CmsRight permission, CancellationToken ct)
        {
            Calls++;
            return fail
                ? throw new InvalidOperationException("synthetic failure")
                : ValueTask.FromResult(permission == CmsRight.ManageSettings && actor is not null && Admin);
        }

        public bool Admin { get; set; } = true;
    }

    private const string Refused = "<p>refused-markup</p>";

    private static IRenderedComponent<AdminRouteGate> Render(RoleHost host, Type page) =>
        host.Context.Render<CascadingAuthenticationState>(p => p.AddChildContent<AdminRouteGate>(g =>
                g.Add(x => x.RouteData, new RouteData(page, new Dictionary<string, object?>()))
                    .Add(x => x.NotFound, b => b.AddMarkupContent(0, Refused))
                    .Add(x => x.ChildContent, b => b.AddMarkupContent(0, "<p>page-markup</p>"))
            ))
            .FindComponent<AdminRouteGate>();

    private static CountingAuthorizer Replace(RoleHost host, bool fail = false)
    {
        var authorizer = new CountingAuthorizer(fail);
        _ = host.Context.Services.AddScoped<ICmsAuthorizer>(_ => authorizer);
        return authorizer;
    }

    [Test]
    public async Task PageWithoutTheAttribute_RendersAtOnce_WithoutAskingTheAuthorizer()
    {
        using var host = new RoleHost(RoleHost.AuthorClaim);
        var authorizer = Replace(host);

        var cut = Render(host, typeof(OpenPage));

        _ = await Assert.That(cut.Markup).IsEqualTo("<p>page-markup</p>");
        _ = await Assert.That(authorizer.Calls).IsEqualTo(0);
    }

    [Test]
    public async Task ProtectedPage_WithTheRight_Renders()
    {
        using var host = new RoleHost(RoleHost.AdminClaim);
        var authorizer = Replace(host);

        var cut = Render(host, typeof(ProtectedPage));

        _ = await Assert.That(cut.Markup).IsEqualTo("<p>page-markup</p>");
        _ = await Assert.That(authorizer.Calls).IsEqualTo(1);
    }

    [Test]
    public async Task ProtectedPage_WithoutTheRight_RendersExactlyTheNotFoundFragment()
    {
        using var host = new RoleHost(RoleHost.AuthorClaim);
        var authorizer = Replace(host);
        authorizer.Admin = false;

        var cut = Render(host, typeof(ProtectedPage));

        _ = await Assert.That(cut.Markup).IsEqualTo(Refused);
    }

    [Test]
    public async Task ProtectedPage_WithAThrowingCheck_IsRefused_WithoutALeak()
    {
        using var host = new RoleHost(RoleHost.AdminClaim);
        _ = Replace(host, fail: true);

        var cut = Render(host, typeof(ProtectedPage));

        _ = await Assert.That(cut.Markup).IsEqualTo(Refused);
    }

    [Test]
    public async Task NothingRendersBeforeTheCheckHasFinished()
    {
        using var host = new RoleHost(RoleHost.AdminClaim);
        var gate = new TaskCompletionSource<bool>();
        _ = host.Context.Services.AddScoped<ICmsAuthorizer>(_ => new SlowAuthorizer(gate.Task));

        var cut = Render(host, typeof(ProtectedPage));
        var pending = cut.Markup;
        gate.SetResult(true);
        cut.WaitForState(() => cut.Markup.Length > 0);

        _ = await Assert.That(pending).IsEmpty();
        _ = await Assert.That(cut.Markup).IsEqualTo("<p>page-markup</p>");
    }

    [Test]
    public async Task EveryNavigation_IsCheckedAgain()
    {
        using var host = new RoleHost(RoleHost.AdminClaim);
        var authorizer = Replace(host);
        var cut = Render(host, typeof(ProtectedPage));
        authorizer.Admin = false;

        cut.Render(p => p.Add(x => x.RouteData, new RouteData(typeof(ProtectedPage), new Dictionary<string, object?>())));

        _ = await Assert.That(authorizer.Calls).IsEqualTo(2);
        _ = await Assert.That(cut.Markup).IsEqualTo(Refused);
    }

    private sealed class SlowAuthorizer(Task<bool> answer) : ICmsAuthorizer
    {
        public async ValueTask<bool> HasPermissionAsync(CmsActor actor, CmsRight permission, CancellationToken ct) =>
            await answer;
    }
}
