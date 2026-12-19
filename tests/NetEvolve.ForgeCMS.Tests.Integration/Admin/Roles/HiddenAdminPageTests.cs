namespace NetEvolve.ForgeCMS.Tests.Integration.Admin.Roles;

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

/// <summary>A direct request for a hidden admin page without the right is answered like an unknown admin address.</summary>
public class HiddenAdminPageTests
{
    private const string Author = "role-author";
    private const string Editor = "role-editor";
    private const string Admin = "role-admin";

    private sealed class EmptyAuditStore : IAuditStore
    {
        public ValueTask AppendAsync(AuditEntry entry, CancellationToken cancellationToken) => ValueTask.CompletedTask;

        public ValueTask<AuditPage> ReadAsync(AuditQuery query, CancellationToken cancellationToken) =>
            ValueTask.FromResult(new AuditPage([], false));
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
            ("/admin", "/audit"),
            ("/admin", "/audit/"),
            ("/admin", "/AUDIT"),
            ("/admin", "/Audit/"),
            ("/admin", "/audit?page=2&x=%2e"),
            ("/admin", "/audit/sub"),
            ("/admin", "/audit/sub/path/"),
            ("/cms/x", "/audit"),
            ("/cms/x", "/Audit/"),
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
    public async Task Admin_SeesTheAuditView(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var app = await StartAsync("/admin", ct);
        using var client = AdminHost.ClientFor(app, Admin);

        using var response = await client.GetAsync(new Uri("/admin/audit", UriKind.Relative), ct);

        _ = await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.OK);
        _ = await Assert.That(await response.Content.ReadAsStringAsync(ct)).Contains("Audit log");
    }

    private sealed class ThrowingAuthorizer : ICmsAuthorizer
    {
        public ValueTask<bool> HasPermissionAsync(CmsActor actor, CmsRight permission, CancellationToken ct) =>
            throw new InvalidOperationException("synthetic failure");
    }

    [Test]
    public async Task AuthorizerThatThrows_AnswersAsUnknown(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var app = await StartAsync("/admin", ct, throwingAuthorizer: true);
        using var client = AdminHost.ClientFor(app, Admin);

        using var response = await client.GetAsync(new Uri("/admin/audit", UriKind.Relative), ct);

        _ = await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.NotFound);
    }

    [Test]
    public async Task Anonymous_KeepsTheChallenge(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var app = await StartAsync("/admin", ct);
        using var client = AdminHost.ClientFor(app, null);

        using var response = await client.GetAsync(new Uri("/admin/audit", UriKind.Relative), ct);

        _ = await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);
    }
}
