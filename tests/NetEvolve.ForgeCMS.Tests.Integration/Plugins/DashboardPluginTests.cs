namespace NetEvolve.ForgeCMS.Tests.Integration.Plugins;

using System.Net;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Audit;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Metrics;
using NetEvolve.ForgeCMS.Admin.Authorization;
using NetEvolve.ForgeCMS.Admin.Roles;
using NetEvolve.ForgeCMS.Admin.Shell;
using NetEvolve.ForgeCMS.Metrics;
using NetEvolve.ForgeCMS.Plugins.Dashboard;
using NetEvolve.ForgeCMS.Tests.Contracts.Assets;
using NetEvolve.ForgeCMS.Tests.Contracts.Content;
using NetEvolve.ForgeCMS.Tests.Integration.Admin.Authorization;

/// <summary>The dashboard plugin in a full admin host: the right "see diagnostics", the unknown-address answer and the page itself.</summary>
public class DashboardPluginTests
{
    private const string Author = "role-author";
    private const string Editor = "role-editor";
    private const string Admin = "role-admin";
    private const string DashboardLink = "href=\"http://localhost/admin/plugins/dashboard\"";

    private sealed class EmptyAuditStore : IAuditStore
    {
        public ValueTask AppendAsync(AuditEntry entry, CancellationToken cancellationToken) => ValueTask.CompletedTask;

        public ValueTask<AuditPage> ReadAsync(AuditQuery query, CancellationToken cancellationToken) =>
            ValueTask.FromResult(new AuditPage([], false));
    }

    private sealed class FixedSite : ISiteConfigurationProvider
    {
        public SiteConfiguration Current { get; } =
            new(
                "Synthetic site",
                new Uri("https://example.test/"),
                [
                    new CollectionDefinition(
                        "blog",
                        "blog",
                        new UrlPattern("/blog/{slug}"),
                        new ContentSort(ContentSortField.Title, SortDirection.Ascending),
                        "PageLayout",
                        ListingPlaces.Header
                    ),
                ]
            );
    }

    private static async Task<WebApplication> StartAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var builder = WebApplication.CreateBuilder();
        _ = builder.WebHost.UseTestServer();
        _ = builder
            .Services.AddAuthentication(TestAuthHandler.SchemeName)
            .AddScheme<AuthenticationSchemeOptions, TestAuthHandler>(TestAuthHandler.SchemeName, null);
        _ = new PluginTestBuilder(builder.Services).AddDashboard();
        _ = builder
            .Services.AddSingleton<IMetricsStore>(new InMemoryMetricsStore())
            .AddSingleton(new MetricsStorageState(false))
            .AddSingleton<IContentStore>(new InMemoryContentStore())
            .AddSingleton<IAssetStore>(new InMemoryAssetStore())
            .AddSingleton<ISiteConfigurationProvider>(new FixedSite())
            .AddSingleton<IAuditStore>(new EmptyAuditStore());
        _ = builder.Services.AddForgeCmsAdmin(o =>
        {
            o.RequirePolicy(p => p.RequireClaim("role", Author, Editor, Admin));
            o.MapRoles("role", Author, AdminRole.Author);
            o.MapRoles("role", Editor, AdminRole.Editor);
            o.MapRoles("role", Admin, AdminRole.Admin);
        });
        var app = builder.Build();
        _ = app.MapForgeCmsAdmin("/admin");
        await app.StartAsync(ct);
        return app;
    }

    [Test]
    public async Task Author_GetsTheAnswerOfAnUnknownAddress_AndSeesNoNavigationItem(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var app = await StartAsync(ct);
        using var client = AdminHost.ClientFor(app, Author);

        using var unknown = await client.GetAsync(new Uri("/admin/no-such-page", UriKind.Relative), ct);
        using var hidden = await client.GetAsync(new Uri("/admin/plugins/dashboard", UriKind.Relative), ct);
        using var home = await client.GetAsync(new Uri("/admin/", UriKind.Relative), ct);

        _ = await Assert.That(hidden.StatusCode).IsEqualTo(HttpStatusCode.NotFound);
        _ = await Assert.That(hidden.StatusCode).IsEqualTo(unknown.StatusCode);
        _ = await Assert
            .That(await hidden.Content.ReadAsStringAsync(ct))
            .IsEqualTo(await unknown.Content.ReadAsStringAsync(ct));
        _ = await Assert.That(await home.Content.ReadAsStringAsync(ct)).DoesNotContain(DashboardLink);
    }

    [Test]
    [Arguments(Editor)]
    [Arguments(Admin)]
    public async Task EditorAndAdmin_SeeThePage_AndTheNavigationItem(string role, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var app = await StartAsync(ct);
        using var client = AdminHost.ClientFor(app, role);

        using var page = await client.GetAsync(new Uri("/admin/plugins/dashboard", UriKind.Relative), ct);
        var body = await page.Content.ReadAsStringAsync(ct);

        _ = await Assert.That(page.StatusCode).IsEqualTo(HttpStatusCode.OK);
        _ = await Assert.That(body).Contains("id=\"dashboard-views\"");
        _ = await Assert.That(body).Contains("id=\"dashboard-in-memory\"");
        _ = await Assert.That(body).Contains(DashboardLink);
        _ = await Assert.That(body).DoesNotContain("style=");
    }
}
