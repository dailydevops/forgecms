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
    private sealed class CountingAuthorizer(bool fail = false) : ICmsAuthorizer
    {
        public int Calls { get; private set; }

        public ValueTask<bool> HasPermissionAsync(CmsActor actor, CmsRight permission, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            Calls++;
            return fail
                ? throw new InvalidOperationException("synthetic failure")
                : ValueTask.FromResult(permission == CmsRight.ManageSettings && actor is not null && Admin);
        }

        public bool Admin { get; set; } = true;
    }

    private const string Refused = "<p>refused-markup</p>";

    private static IRenderedComponent<AdminRouteGate> Render(RoleHost host, Type page) =>
        host
            .Context.Render<CascadingAuthenticationState>(p =>
                p.AddChildContent<AdminRouteGate>(g =>
                    g.Add(x => x.RouteData, new RouteData(page, new Dictionary<string, object?>()))
                        .Add(x => x.NotFound, b => b.AddMarkupContent(0, Refused))
                        .Add(x => x.ChildContent, b => b.AddMarkupContent(0, "<p>page-markup</p>"))
                )
            )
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

        var cut = Render(host, typeof(GateOpenPage));

        _ = await Assert.That(cut.Markup).IsEqualTo("<p>page-markup</p>");
        _ = await Assert.That(authorizer.Calls).IsEqualTo(0);
    }

    [Test]
    public async Task ProtectedPage_WithTheRight_Renders()
    {
        using var host = new RoleHost(RoleHost.AdminClaim);
        var authorizer = Replace(host);

        var cut = Render(host, typeof(GateProtectedPage));

        _ = await Assert.That(cut.Markup).IsEqualTo("<p>page-markup</p>");
        _ = await Assert.That(authorizer.Calls).IsEqualTo(1);
    }

    [Test]
    public async Task ProtectedPage_WithoutTheRight_RendersExactlyTheNotFoundFragment()
    {
        using var host = new RoleHost(RoleHost.AuthorClaim);
        var authorizer = Replace(host);
        authorizer.Admin = false;

        var cut = Render(host, typeof(GateProtectedPage));

        _ = await Assert.That(cut.Markup).IsEqualTo(Refused);
    }

    [Test]
    public async Task ProtectedPage_WithAThrowingCheck_IsRefused_WithoutALeak()
    {
        using var host = new RoleHost(RoleHost.AdminClaim);
        _ = Replace(host, fail: true);

        var cut = Render(host, typeof(GateProtectedPage));

        _ = await Assert.That(cut.Markup).IsEqualTo(Refused);
    }

    [Test]
    public async Task NothingRendersBeforeTheCheckHasFinished()
    {
        using var host = new RoleHost(RoleHost.AdminClaim);
        var slow = new SlowAuthorizer();
        _ = host.Context.Services.AddScoped<ICmsAuthorizer>(_ => slow);

        var cut = Render(host, typeof(GateProtectedPage));
        var pending = cut.Markup;
        slow.Answer.SetResult(true);
        await cut.WaitForStateAsync(() => cut.Markup.Length > 0);

        _ = await Assert.That(pending).IsEmpty();
        _ = await Assert.That(cut.Markup).IsEqualTo("<p>page-markup</p>");
    }

    [Test]
    public async Task EveryNavigation_IsCheckedAgain()
    {
        using var host = new RoleHost(RoleHost.AdminClaim);
        var authorizer = Replace(host);
        var cut = Render(host, typeof(GateProtectedPage));
        authorizer.Admin = false;

        cut.Render(p =>
            p.Add(x => x.RouteData, new RouteData(typeof(GateProtectedPage), new Dictionary<string, object?>()))
        );

        _ = await Assert.That(authorizer.Calls).IsEqualTo(2);
        _ = await Assert.That(cut.Markup).IsEqualTo(Refused);
    }

    private sealed class SlowAuthorizer : ICmsAuthorizer
    {
        public TaskCompletionSource<bool> Answer { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async ValueTask<bool> HasPermissionAsync(CmsActor actor, CmsRight permission, CancellationToken ct) =>
            await Answer.Task.WaitAsync(ct);
    }
}
