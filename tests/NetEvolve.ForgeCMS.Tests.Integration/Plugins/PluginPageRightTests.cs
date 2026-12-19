namespace NetEvolve.ForgeCMS.Tests.Integration.Plugins;

using System.Net;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Audit;
using NetEvolve.ForgeCMS.Abstractions.Authorization;
using NetEvolve.ForgeCMS.Admin.Authorization;
using NetEvolve.ForgeCMS.Admin.Roles;
using NetEvolve.ForgeCMS.Admin.Shell;
using NetEvolve.ForgeCMS.Tests.Integration.Admin.Authorization;

/// <summary>A plugin page with a required right answers like an unknown address without it; its navigation item follows the right.</summary>
public class PluginPageRightTests
{
    private const string Author = "role-author";
    private const string Editor = "role-editor";
    private const string Admin = "role-admin";
    private const string Restricted = "/plugins/sample/restricted";
    private const string RestrictedLink = "href=\"http://localhost/admin/plugins/sample/restricted\"";

    private sealed class EmptyAuditStore : IAuditStore
    {
        public ValueTask AppendAsync(AuditEntry entry, CancellationToken cancellationToken) => ValueTask.CompletedTask;

        public ValueTask<AuditPage> ReadAsync(AuditQuery query, CancellationToken cancellationToken) =>
            ValueTask.FromResult(new AuditPage([], false));
    }

    private sealed class ThrowingAuthorizer : ICmsAuthorizer
    {
        public ValueTask<bool> HasPermissionAsync(CmsActor actor, CmsRight permission, CancellationToken ct) =>
            throw new InvalidOperationException("synthetic failure");
    }

    private static async Task<WebApplication> StartAsync(
        string prefix,
        CancellationToken ct,
        bool throwingAuthorizer = false
    )
    {
        ct.ThrowIfCancellationRequested();
        var builder = WebApplication.CreateBuilder();
        _ = builder.WebHost.UseTestServer();
        _ = builder
            .Services.AddAuthentication(TestAuthHandler.SchemeName)
            .AddScheme<AuthenticationSchemeOptions, TestAuthHandler>(TestAuthHandler.SchemeName, null);
        _ = new PluginTestBuilder(builder.Services).AddSample(new SampleContentHandler());
        if (throwingAuthorizer)
        {
            _ = builder.Services.AddScoped<ICmsAuthorizer>(_ => new ThrowingAuthorizer());
        }

        _ = builder.Services.AddForgeCmsAdmin(o =>
        {
            o.RequirePolicy(p => p.RequireClaim("role", Author, Editor, Admin));
            o.MapRoles("role", Author, AdminRole.Author);
            o.MapRoles("role", Editor, AdminRole.Editor);
            o.MapRoles("role", Admin, AdminRole.Admin);
        });
        _ = builder.Services.AddSingleton<IAuditStore>(new EmptyAuditStore());
        var app = builder.Build();
        _ = app.MapForgeCmsAdmin(prefix);
        await app.StartAsync(ct);
        return app;
    }

    private static string[] Headers(HttpResponseMessage response) =>
        [
            .. response
                .Headers.Concat(response.Content.Headers)
                .Where(h => !string.Equals(h.Key, "Date", StringComparison.OrdinalIgnoreCase))
                .OrderBy(h => h.Key, StringComparer.OrdinalIgnoreCase)
                .Select(h => h.Key.ToUpperInvariant() + "=" + string.Join("|", h.Value)),
        ];

    public static IEnumerable<(string Prefix, string Variant)> Variants() =>
        [
            ("/admin", Restricted),
            ("/admin", Restricted + "/"),
            ("/admin", "/Plugins/Sample/RESTRICTED"),
            ("/admin", Restricted + "?page=2&x=%2e"),
            ("/admin", Restricted + "/sub"),
            ("/admin", Restricted + "/sub/path/"),
            ("/cms/x", Restricted),
            ("/cms/x", Restricted + "/"),
        ];

    [Test]
    [MethodDataSource(nameof(Variants))]
    public async Task AuthorAndEditor_GetTheAnswerOfAnUnknownAddress(
        string prefix,
        string variant,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        await using var app = await StartAsync(prefix, ct);
        foreach (var role in new[] { Author, Editor })
        {
            using var client = AdminHost.ClientFor(app, role);
            using var unknown = await client.GetAsync(new Uri(prefix + "/no-such-page", UriKind.Relative), ct);
            using var hidden = await client.GetAsync(new Uri(prefix + variant, UriKind.Relative), ct);

            _ = await Assert.That(unknown.StatusCode).IsEqualTo(HttpStatusCode.NotFound);
            _ = await Assert.That(hidden.StatusCode).IsEqualTo(unknown.StatusCode);
            _ = await Assert.That(Headers(hidden)).IsEquivalentTo(Headers(unknown));
            _ = await Assert
                .That(await hidden.Content.ReadAsStringAsync(ct))
                .IsEqualTo(await unknown.Content.ReadAsStringAsync(ct));
        }
    }

    [Test]
    public async Task Admin_SeesTheRestrictedPage(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var app = await StartAsync("/admin", ct);
        using var client = AdminHost.ClientFor(app, Admin);

        using var response = await client.GetAsync(new Uri("/admin" + Restricted, UriKind.Relative), ct);

        _ = await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.OK);
        _ = await Assert.That(await response.Content.ReadAsStringAsync(ct)).Contains("Sample restricted page");
    }

    [Test]
    [Arguments(Author)]
    [Arguments(Editor)]
    [Arguments(Admin)]
    public async Task PageWithoutARequiredRight_BehavesAsBefore(string role, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var app = await StartAsync("/admin", ct);
        using var client = AdminHost.ClientFor(app, role);

        using var response = await client.GetAsync(new Uri("/admin/plugins/sample/overview", UriKind.Relative), ct);

        _ = await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.OK);
        _ = await Assert.That(await response.Content.ReadAsStringAsync(ct)).Contains("Sample plugin overview");
    }

    [Test]
    public async Task AuthorizerThatThrows_AnswersAsUnknown(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var app = await StartAsync("/admin", ct, throwingAuthorizer: true);
        using var client = AdminHost.ClientFor(app, Admin);

        using var response = await client.GetAsync(new Uri("/admin" + Restricted, UriKind.Relative), ct);

        _ = await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.NotFound);
        _ = await Assert.That(await response.Content.ReadAsStringAsync(ct)).DoesNotContain("Sample restricted page");
    }

    [Test]
    public async Task Anonymous_KeepsTheChallenge(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var app = await StartAsync("/admin", ct);
        using var client = AdminHost.ClientFor(app, null);

        using var response = await client.GetAsync(new Uri("/admin" + Restricted, UriKind.Relative), ct);

        _ = await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);
    }

    [Test]
    [Arguments(Author, false)]
    [Arguments(Editor, false)]
    [Arguments(Admin, true)]
    public async Task NavigationItemWithARight_IsRenderedOnlyForUsersWithIt(
        string role,
        bool visible,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        await using var app = await StartAsync("/admin", ct);
        using var client = AdminHost.ClientFor(app, role);

        using var response = await client.GetAsync(new Uri("/admin/plugins/sample/overview", UriKind.Relative), ct);
        var body = await response.Content.ReadAsStringAsync(ct);

        _ = await Assert.That(body.Contains(RestrictedLink, StringComparison.Ordinal)).IsEqualTo(visible);
        _ = await Assert.That(body.Contains("Sample restricted", StringComparison.Ordinal)).IsEqualTo(visible);
        // An item without a right stays visible for everyone.
        _ = await Assert.That(body).Contains("href=\"http://localhost/admin/plugins/sample/overview\"");
    }
}
