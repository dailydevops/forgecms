namespace NetEvolve.ForgeCMS.Tests.Integration.Admin.StaticAssets;

using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Admin.Authorization;
using NetEvolve.ForgeCMS.Admin.Shell;
using NetEvolve.ForgeCMS.Tests.Integration.Admin.Authorization;

public class AdminStaticAssetsTests
{
    private const string AssetContent = "synthetic-asset";

    private static Uri Rel(string path) => new(path, UriKind.Relative);

    /// <summary>Starts a host whose application name has its own manifest, written next to the test binaries.</summary>
    private static async Task<(WebApplication App, Action Cleanup)> StartWithManifestAsync(
        string prefix,
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        var applicationName = "AdminAssets" + Guid.NewGuid().ToString("N");
        var webRoot = Directory.CreateTempSubdirectory(applicationName);
        await File.WriteAllTextAsync(Path.Combine(webRoot.FullName, "test.js"), AssetContent, cancellationToken);
        var manifestPath = Path.Combine(AppContext.BaseDirectory, applicationName + ".staticwebassets.endpoints.json");
        await File.WriteAllTextAsync(
            manifestPath,
            $$"""
            {"Version":1,"ManifestType":"Build","Endpoints":[{"Route":"_framework/test.js","AssetFile":"test.js","Selectors":[],"ResponseHeaders":[{"Name":"Content-Length","Value":"{{AssetContent.Length}}"},{"Name":"Content-Type","Value":"text/javascript"},{"Name":"ETag","Value":"\"synthetic\""},{"Name":"Last-Modified","Value":"Mon, 01 Jan 2024 00:00:00 GMT"}],"EndpointProperties":[]}]}
            """,
            cancellationToken
        );

        var builder = WebApplication.CreateBuilder(
            new WebApplicationOptions { ApplicationName = applicationName, WebRootPath = webRoot.FullName }
        );
        _ = builder.WebHost.UseSetting(WebHostDefaults.PreventHostingStartupKey, "true").UseTestServer();
        _ = builder
            .Services.AddAuthentication(TestAuthHandler.SchemeName)
            .AddScheme<Microsoft.AspNetCore.Authentication.AuthenticationSchemeOptions, TestAuthHandler>(
                TestAuthHandler.SchemeName,
                null
            );
        _ = builder.Services.AddForgeCmsAdmin(AdminHost.RequireAdminRole);
        var app = builder.Build();
        _ = app.MapForgeCmsAdmin(prefix);
        await app.StartAsync(cancellationToken);
        return (app, () =>
        {
            File.Delete(manifestPath);
            webRoot.Delete(true);
        });
    }

    [Test]
    public async Task Request_AssetListedInManifest_IsServedBelowPrefixAnonymously(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var (app, cleanup) = await StartWithManifestAsync("/cms", cancellationToken);
        try
        {
            using var client = AdminHost.ClientFor(app, null);

            using var response = await client.GetAsync(Rel("/cms/_framework/test.js"), cancellationToken);

            _ = await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.OK);
            _ = await Assert.That(await response.Content.ReadAsStringAsync(cancellationToken)).IsEqualTo(AssetContent);
        }
        finally
        {
            await app.DisposeAsync();
            cleanup();
        }
    }

    [Test]
    [Arguments("GET", "/cms/")]
    [Arguments("POST", "/cms/_blazor/negotiate")]
    [Arguments("POST", "/cms/sign-out")]
    public async Task Request_WithManifest_ProtectedEndpointsStayBehindPolicy(
        string method,
        string path,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(method);
        cancellationToken.ThrowIfCancellationRequested();
        var (app, cleanup) = await StartWithManifestAsync("/cms", cancellationToken);
        try
        {
            using var client = AdminHost.ClientFor(app, null);
            using var request = new HttpRequestMessage(new HttpMethod(method), Rel(path));

            using var response = await client.SendAsync(request, cancellationToken);

            _ = await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);
        }
        finally
        {
            await app.DisposeAsync();
            cleanup();
        }
    }

    [Test]
    [Arguments("GET", "/cms/_framework/missing.js", null, HttpStatusCode.Unauthorized)]
    [Arguments("GET", "/cms/_framework/missing.js", "other-role", HttpStatusCode.Forbidden)]
    [Arguments("GET", "/cms/_framework/missing.js", "cms-admin", HttpStatusCode.NotFound)]
    [Arguments("POST", "/cms/_framework/test.js", null, HttpStatusCode.Unauthorized)]
    [Arguments("GET", "/cms/sign-out", null, HttpStatusCode.Unauthorized)]
    [Arguments("GET", "/cms/_blazor", null, HttpStatusCode.Unauthorized)]
    public async Task Request_WithManifest_OnlyListedAssetsArePublic(
        string method,
        string path,
        string? role,
        HttpStatusCode expected,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(method);
        cancellationToken.ThrowIfCancellationRequested();
        var (app, cleanup) = await StartWithManifestAsync("/cms", cancellationToken);
        try
        {
            using var client = AdminHost.ClientFor(app, role);
            using var request = new HttpRequestMessage(new HttpMethod(method), Rel(path));

            using var response = await client.SendAsync(request, cancellationToken);

            _ = await Assert.That(response.StatusCode).IsEqualTo(expected);
        }
        finally
        {
            await app.DisposeAsync();
            cleanup();
        }
    }
}
