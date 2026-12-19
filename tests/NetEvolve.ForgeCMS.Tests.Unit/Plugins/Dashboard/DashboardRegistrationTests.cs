namespace NetEvolve.ForgeCMS.Tests.Unit.Plugins.Dashboard;

using System.Reflection;
using System.Resources;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Authorization;
using NetEvolve.ForgeCMS.Abstractions.Plugins;
using NetEvolve.ForgeCMS.Admin.Shell;
using NetEvolve.ForgeCMS.Plugins.Dashboard;
using NetEvolve.ForgeCMS.Tests.Unit.Admin.Roles;

public class DashboardRegistrationTests
{
    [Test]
    public async Task Page_IsBelowThePluginPrefix_AndNeedsViewDiagnostics()
    {
        var route = typeof(DashboardPage).GetCustomAttribute<RouteAttribute>()!;
        var right = typeof(DashboardPage).GetCustomAttribute<RequiresAdminRightAttribute>(inherit: true)!;

        _ = await Assert.That(route.Template).IsEqualTo("/plugins/dashboard");
        _ = await Assert.That(right.Right).IsEqualTo(CmsRight.ViewDiagnostics);
    }

    [Test]
    public async Task Plugin_RegistersTheNavigationItem_WithTheSameRight()
    {
        var services = new ServiceCollection();
        _ = new TestBuilder(services).AddDashboard();

        var registrations = services.Select(d => d.ImplementationInstance).OfType<ForgePluginRegistration>().ToArray();

        var item = await Assert.That(registrations.SelectMany(r => r.AdminNavigation)).HasSingleItem();
        _ = await Assert.That(item!.Path).IsEqualTo("/plugins/dashboard");
        _ = await Assert.That(item.RequiredRight).IsEqualTo(CmsRight.ViewDiagnostics);
    }

    [Test]
    public async Task AddDashboard_RegistersTheCollectorAsAHostedService()
    {
        var services = new ServiceCollection();
        _ = new TestBuilder(services).AddDashboard();

        _ = await Assert.That(services.Any(d => d.ServiceType == typeof(RuntimeMeterCollector))).IsTrue();
        _ = await Assert
            .That(services.Any(d => d.ServiceType == typeof(Microsoft.Extensions.Hosting.IHostedService)))
            .IsTrue();
    }

    private sealed class TestBuilder(IServiceCollection services) : NetEvolve.ForgeCMS.Abstractions.Hosting.IForgeCmsBuilder
    {
        public IServiceCollection Services { get; } = services;
    }

    // ---- rights through the admin gate --------------------------------------------------------------------

    private static string RenderGate(RoleHost host)
    {
        var cut = host.Context.Render<CascadingAuthenticationState>(p =>
            p.AddChildContent<AdminRouteGate>(g =>
                g.Add(x => x.RouteData, new RouteData(typeof(DashboardPage), new Dictionary<string, object?>()))
                    .Add(x => x.NotFound, b => b.AddMarkupContent(0, "<p>refused-markup</p>"))
                    .Add(x => x.ChildContent, b => b.AddMarkupContent(0, "<p>page-markup</p>"))
            )
        );
        return cut.Markup;
    }

    [Test]
    [Arguments(RoleHost.AuthorClaim, false)]
    [Arguments(RoleHost.EditorClaim, true)]
    [Arguments(RoleHost.AdminClaim, true)]
    public async Task Gate_AllowsEditorAndAdmin_RefusesAuthor(string role, bool allowed)
    {
        using var host = new RoleHost(role);

        var markup = RenderGate(host);

        _ = await Assert.That(markup).IsEqualTo(allowed ? "<p>page-markup</p>" : "<p>refused-markup</p>");
    }

    // ---- texts --------------------------------------------------------------------------------------------

    [Test]
    public async Task EveryEnglishText_HasANonEmptyGermanOne_AndViceVersa()
    {
        var assembly = typeof(DashboardPage).Assembly;
        var english = ReadKeys(assembly, "NetEvolve.ForgeCMS.Plugins.Dashboard.DashboardResources.resources");
        var german = ReadKeys(assembly, "NetEvolve.ForgeCMS.Plugins.Dashboard.DashboardResources.de.resources");

        _ = await Assert.That(english).IsNotEmpty();
        _ = await Assert.That(german.Keys).IsEquivalentTo(english.Keys);
        _ = await Assert.That(german.Values.All(v => !string.IsNullOrWhiteSpace(v))).IsTrue();
        _ = await Assert.That(english.Values.All(v => !string.IsNullOrWhiteSpace(v))).IsTrue();
    }

    private static Dictionary<string, string> ReadKeys(Assembly assembly, string resource)
    {
        using var stream = assembly.GetManifestResourceStream(resource)!;
        using var reader = new ResourceReader(stream);
        return reader.Cast<System.Collections.DictionaryEntry>().ToDictionary(e => (string)e.Key, e => (string)e.Value!);
    }
}
