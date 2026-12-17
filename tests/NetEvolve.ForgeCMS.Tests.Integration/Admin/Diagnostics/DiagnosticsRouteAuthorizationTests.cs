namespace NetEvolve.ForgeCMS.Tests.Integration.Admin.Diagnostics;

using System.Net;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Diagnostics;
using NetEvolve.ForgeCMS.Abstractions.Markdown;
using NetEvolve.ForgeCMS.Admin.Authorization;
using NetEvolve.ForgeCMS.Admin.Shell;
using NetEvolve.ForgeCMS.Tests.Contracts.Content;
using NetEvolve.ForgeCMS.Tests.Integration.Admin.Authorization;
using NetEvolve.ForgeCMS.Tests.Integration.Admin.Content;
using NetEvolve.Pulse;

public class DiagnosticsRouteAuthorizationTests
{
    private const string Prefix = "/cms";

    private sealed class OneEntry : IContentDiagnostics
    {
        public int DroppedCount => 0;

        public IReadOnlyList<ContentDiagnosticEntry> GetEntries(string? sourcePath = null) =>
            [new(ContentDiagnosticSeverity.Warning, "IgnoredFile", "blog/a.md", 1, 2, "Synthetic diagnostics message")];
    }

    private static async Task<WebApplication> StartAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var builder = WebApplication.CreateBuilder();
        _ = builder.WebHost.UseTestServer();
        _ = builder
            .Services.AddAuthentication(TestAuthHandler.SchemeName)
            .AddScheme<AuthenticationSchemeOptions, TestAuthHandler>(TestAuthHandler.SchemeName, null);
        _ = builder.Services.AddForgeCmsAdmin(AdminHost.RequireAdminRole);
        _ = builder.Services.AddLogging().AddPulse();
        var store = new InMemoryContentStore();
        _ = await store.SaveAsync(
            new ContentItem
            {
                Id = ContentId.New(),
                Collection = "blog",
                Path = new ContentPath("blog/a.md"),
                Title = "Synthetic title",
            },
            null,
            cancellationToken
        );
        _ = builder
            .Services.AddSingleton<IContentStore>(store)
            .AddSingleton<ISiteConfigurationProvider, FixedSiteConfigurationProvider>()
            .AddSingleton<IMarkdownRenderer, EchoMarkdownRenderer>()
            .AddSingleton<IContentDiagnostics>(new OneEntry());

        var app = builder.Build();
        _ = app.MapForgeCmsAdmin(Prefix);
        await app.StartAsync(cancellationToken);
        return app;
    }

    [Test]
    public async Task Request_Anonymous_IsChallenged(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        cancellationToken.ThrowIfCancellationRequested();
        await using var app = await StartAsync(cancellationToken);
        using var client = AdminHost.ClientFor(app, null);

        using var response = await client.GetAsync(
            new Uri(Prefix + "/diagnostics", UriKind.Relative),
            cancellationToken
        );

        _ = await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);
    }

    [Test]
    public async Task Request_AuthenticatedWithoutPermission_IsForbidden(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        cancellationToken.ThrowIfCancellationRequested();
        await using var app = await StartAsync(cancellationToken);
        using var client = AdminHost.ClientFor(app, "reader");

        using var response = await client.GetAsync(
            new Uri(Prefix + "/diagnostics", UriKind.Relative),
            cancellationToken
        );

        _ = await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.Forbidden);
    }

    [Test]
    public async Task Request_Permitted_RendersEntriesBelowThePrefix(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        cancellationToken.ThrowIfCancellationRequested();
        await using var app = await StartAsync(cancellationToken);
        using var client = AdminHost.ClientFor(app, AdminHost.RequiredRole);

        using var response = await client.GetAsync(
            new Uri(Prefix + "/diagnostics", UriKind.Relative),
            cancellationToken
        );

        _ = await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.OK);
        var html = await response.Content.ReadAsStringAsync(cancellationToken);
        _ = await Assert.That(html).Contains("Synthetic diagnostics message");
        _ = await Assert.That(html).Contains("href=\"http://localhost/cms/diagnostics\"");
        _ = await Assert.That(html).Contains("href=\"http://localhost/cms/content/blog/edit/blog/a.md\"");
    }
}
