namespace NetEvolve.ForgeCMS.Tests.Integration.Admin.Roles;

using System.Net;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Diagnostics;
using NetEvolve.ForgeCMS.Abstractions.Markdown;
using NetEvolve.ForgeCMS.Abstractions.Preview;
using NetEvolve.ForgeCMS.Admin.Authorization;
using NetEvolve.ForgeCMS.Admin.Roles;
using NetEvolve.ForgeCMS.Admin.Shell;
using NetEvolve.ForgeCMS.Tests.Contracts.Content;
using NetEvolve.ForgeCMS.Tests.Integration.Admin.Authorization;
using NetEvolve.ForgeCMS.Tests.Integration.Admin.Content;
using NetEvolve.Pulse;

/// <summary>The role mapping as the second requirement of the admin entrance, and the item-aware preview decision.</summary>
public class AdminRoleEntranceTests
{
    private const string Prefix = "/cms";
    private const string Author = "role-author";
    private const string Editor = "role-editor";
    private const string Admin = "role-admin";
    private const string Viewer = "role-viewer";

    private sealed class OneEntry : IContentDiagnostics
    {
        public int DroppedCount => 0;

        public IReadOnlyList<ContentDiagnosticEntry> GetEntries(string? sourcePath = null) =>
            [new(ContentDiagnosticSeverity.Warning, "IgnoredFile", "blog/a.md", 1, 2, "Synthetic diagnostics message")];
    }

    private static void Configure(ForgeCmsAdminOptions o)
    {
        o.RequirePolicy(p => p.RequireClaim("role", Author, Editor, Admin, Viewer));
        o.MapRoles("role", Author, AdminRole.Author);
        o.MapRoles("role", Editor, AdminRole.Editor);
        o.MapRoles("role", Admin, AdminRole.Admin);
    }

    private static async Task<WebApplication> StartAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var builder = WebApplication.CreateBuilder();
        _ = builder.WebHost.UseTestServer();
        _ = builder
            .Services.AddAuthentication(TestAuthHandler.SchemeName)
            .AddScheme<AuthenticationSchemeOptions, TestAuthHandler>(TestAuthHandler.SchemeName, null);
        _ = builder.Services.AddForgeCmsAdmin(Configure);
        _ = builder.Services.AddLogging().AddPulse();
        var store = new InMemoryContentStore();
        _ = await store.SaveAsync(
            new ContentItem
            {
                Id = ContentId.New(),
                Collection = "blog",
                Path = new ContentPath("blog/a.md"),
                Title = "Synthetic title",
                OwnerId = "synthetic-user",
            },
            null,
            ct
        );
        _ = builder
            .Services.AddSingleton<IContentStore>(store)
            .AddSingleton<ISiteConfigurationProvider, FixedSiteConfigurationProvider>()
            .AddSingleton<IMarkdownRenderer, EchoMarkdownRenderer>()
            .AddSingleton<IContentDiagnostics>(new OneEntry());
        var app = builder.Build();
        _ = app.MapForgeCmsAdmin(Prefix);
        await app.StartAsync(ct);
        return app;
    }

    // role, address, expected status. Permitted callers see the admin's own 404 for an address that no screen matches.
    public static IEnumerable<(string? Role, string Address, HttpStatusCode Expected)> Requests()
    {
        foreach (var address in new[] { "", "/content", "/content/blog", "/diagnostics", "/missing", "/sign-out" })
        {
            yield return (null, address, HttpStatusCode.Unauthorized);
            yield return (Viewer, address, HttpStatusCode.Forbidden);
            yield return ("unmapped-and-not-in-policy", address, HttpStatusCode.Forbidden);
        }

        foreach (var role in new[] { Author, Editor, Admin })
        {
            yield return (role, "", HttpStatusCode.OK);
            yield return (role, "/content/blog", HttpStatusCode.OK);
            yield return (role, "/missing", HttpStatusCode.NotFound);
        }
    }

    [Test]
    [MethodDataSource(nameof(Requests))]
    public async Task Request_ByRole_AnswersLikeTheEntranceRule(
        string? role,
        string address,
        HttpStatusCode expected,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        await using var app = await StartAsync(ct);
        using var client = AdminHost.ClientFor(app, role);

        using var response = await client.GetAsync(new Uri(Prefix + address, UriKind.Relative), ct);

        _ = await Assert.That(response.StatusCode).IsEqualTo(expected);
    }

    [Test]
    public async Task Diagnostics_Author_IsPrerenderedWithoutTheEntries(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var app = await StartAsync(ct);
        using var client = AdminHost.ClientFor(app, Author);

        using var response = await client.GetAsync(new Uri(Prefix + "/diagnostics", UriKind.Relative), ct);
        var html = await response.Content.ReadAsStringAsync(ct);

        _ = await Assert.That(html).Contains("not permitted for your role");
        _ = await Assert.That(html).DoesNotContain("Synthetic diagnostics message");
    }

    [Test]
    public async Task Diagnostics_Editor_IsPrerenderedWithTheEntries(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var app = await StartAsync(ct);
        using var client = AdminHost.ClientFor(app, Editor);

        using var response = await client.GetAsync(new Uri(Prefix + "/diagnostics", UriKind.Relative), ct);

        _ = await Assert.That(await response.Content.ReadAsStringAsync(ct)).Contains("Synthetic diagnostics message");
    }

    [Test]
    public async Task Start_WithoutRoleMapping_FailsWithOptionsValidationError(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        _ = await Assert.ThrowsAsync<OptionsValidationException>(() =>
            AdminHost.StartAsync(o => o.RequirePolicy(p => p.RequireClaim("role", "x")), Prefix, ct)
        );
    }

    // Preview: the decision of the item-aware member for every role and item state.
    private static ContentItem Draft(string? owner, bool draft = true) =>
        new()
        {
            Id = ContentId.New(),
            Collection = "blog",
            Path = new ContentPath("blog/a.md"),
            Title = "T",
            Draft = draft,
            OwnerId = owner,
        };

    private static async Task<bool> MayPreviewAsync(
        string? role,
        string? subject,
        ContentItem item,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        var services = new ServiceCollection();
        _ = services.AddLogging().AddAuthorization();
        _ = services.AddForgeCmsAdmin(Configure);
        await using var provider = services.BuildServiceProvider();
        var claims = new List<Claim>();
        if (role is not null)
        {
            claims.Add(new Claim("role", role));
        }

        if (subject is not null)
        {
            claims.Add(new Claim("sub", subject));
        }

        var context = new DefaultHttpContext
        {
            RequestServices = provider,
            User = new ClaimsPrincipal(new ClaimsIdentity(claims, "Test")),
        };
        return await provider.GetRequiredService<IPreviewAuthorizer>().MayPreviewAsync(context, item, ct);
    }

    public static IEnumerable<(string? Role, string? Subject, string? Owner, bool Draft, bool Expected)> Previews() =>
        [
            (Author, "me", "me", true, true),
            (Author, "me", "other", true, false),
            (Author, "me", null, true, false),
            (Author, "me", "me", false, false),
            (Author, null, "me", true, false),
            (Editor, "me", "other", true, true),
            (Editor, "me", null, true, true),
            (Admin, "me", "other", true, true),
            (Viewer, "me", "me", true, false),
            (null, "me", "me", true, false),
        ];

    [Test]
    [MethodDataSource(nameof(Previews))]
    public async Task Preview_ByRoleAndItem_IsDecidedPerItem(
        string? role,
        string? subject,
        string? owner,
        bool draft,
        bool expected,
        CancellationToken ct
    ) => _ = await Assert.That(await MayPreviewAsync(role, subject, Draft(owner, draft), ct)).IsEqualTo(expected);

    [Test]
    public async Task Preview_WithoutItem_IsAllowedOnlyForRolesThatSeeAllDrafts(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var services = new ServiceCollection();
        _ = services.AddLogging().AddAuthorization();
        _ = services.AddForgeCmsAdmin(Configure);
        await using var provider = services.BuildServiceProvider();

        async Task<bool> AskAsync(string role) =>
            await provider
                .GetRequiredService<IPreviewAuthorizer>()
                .MayPreviewAsync(
                    new DefaultHttpContext
                    {
                        RequestServices = provider,
                        User = new ClaimsPrincipal(
                            new ClaimsIdentity([new Claim("role", role), new Claim("sub", "me")], "Test")
                        ),
                    },
                    ct
                );

        _ = await Assert.That(await AskAsync(Author)).IsFalse();
        _ = await Assert.That(await AskAsync(Editor)).IsTrue();
        _ = await Assert.That(await AskAsync(Viewer)).IsFalse();
    }
}
