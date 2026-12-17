namespace NetEvolve.ForgeCMS.Tests.Integration.Admin.Sample;

using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NetEvolve.ForgeCMS.Abstractions.Hosting;
using NetEvolve.ForgeCMS.Admin.Authorization;
using NetEvolve.ForgeCMS.Admin.Shell;
using NetEvolve.ForgeCMS.Tests.Integration.Admin.Authorization;
using NetEvolve.ForgeCMS.Tests.Integration.Routing;

/// <summary>
/// The Content-Security-Policy of admin responses in three hosts: with the ForgeCMS security-headers middleware (full default policy),
/// without it (the admin's own <c>frame-ancestors 'none'</c>) and with a host header (kept untouched).
/// </summary>
public class AdminContentSecurityPolicyTests
{
    private const string DefaultPolicy =
        "default-src 'self'; script-src 'self'; style-src 'self'; img-src 'self' data:; object-src 'none'; base-uri 'self'; form-action 'self'; frame-ancestors 'none'";
    private const string AdminOnlyPolicy = "frame-ancestors 'none'";
    private const string HostPolicy = "default-src 'none'";
    private const string AssetPath = "/cms/_framework/test.js";
    private const string Csp = "Content-Security-Policy";

    private static Uri Rel(string path) => new(path, UriKind.Relative);

    /// <summary>Response kinds: method, path, role, expected status. The asset exists only in the manifest host.</summary>
    public static IEnumerable<(string Method, string Path, string? Role, HttpStatusCode Status)> Kinds()
    {
        yield return ("GET", "/cms", AdminHost.RequiredRole, HttpStatusCode.OK);
        yield return ("GET", "/cms", null, HttpStatusCode.Unauthorized);
        yield return ("GET", "/cms", "other-role", HttpStatusCode.Forbidden);
        yield return ("GET", "/cms/does-not-exist", AdminHost.RequiredRole, HttpStatusCode.NotFound);
        yield return ("GET", AssetPath, null, HttpStatusCode.OK);
        yield return ("POST", "/cms/_blazor/negotiate", AdminHost.RequiredRole, HttpStatusCode.OK);
    }

    private static async Task<(WebApplication App, Action Cleanup)> StartAsync(
        Action<WebApplication>? before,
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        var applicationName = "AdminCsp" + Guid.NewGuid().ToString("N");
        var webRoot = Directory.CreateTempSubdirectory(applicationName);
        await File.WriteAllTextAsync(Path.Combine(webRoot.FullName, "test.js"), "x", cancellationToken);
        var manifestPath = Path.Combine(AppContext.BaseDirectory, applicationName + ".staticwebassets.endpoints.json");
        await File.WriteAllTextAsync(
            manifestPath,
            """
            {"Version":1,"ManifestType":"Build","Endpoints":[{"Route":"_framework/test.js","AssetFile":"test.js","Selectors":[],"ResponseHeaders":[{"Name":"Content-Length","Value":"1"},{"Name":"Content-Type","Value":"text/javascript"},{"Name":"ETag","Value":"\"synthetic\""},{"Name":"Last-Modified","Value":"Mon, 01 Jan 2024 00:00:00 GMT"}],"EndpointProperties":[]}]}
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
        before?.Invoke(app);
        _ = app.MapForgeCmsAdmin("/cms");
        await app.StartAsync(cancellationToken);
        return (app, () =>
        {
            File.Delete(manifestPath);
            webRoot.Delete(true);
        });
    }

    private static async Task<List<string>> CspAsync(
        HttpClient client,
        (string Method, string Path, string? Role, HttpStatusCode Status) kind,
        Action<HttpRequestMessage>? configure,
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var request = new HttpRequestMessage(new HttpMethod(kind.Method), Rel(kind.Path));
        if (kind.Role is not null)
        {
            request.Headers.Add(TestAuthHandler.RoleHeader, kind.Role);
        }

        configure?.Invoke(request);
        using var response = await client.SendAsync(request, cancellationToken);
        _ = await Assert.That(response.StatusCode).IsEqualTo(kind.Status);
        return response.Headers.TryGetValues(Csp, out var values) ? [.. values] : [];
    }

    [Test]
    [MethodDataSource(nameof(Kinds))]
    public async Task WithoutMiddleware_AdminSendsExactlyItsFrameAncestorsPolicy(
        string method,
        string path,
        string? role,
        HttpStatusCode status,
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        var (app, cleanup) = await StartAsync(null, cancellationToken);
        try
        {
            using var client = app.GetTestClient();

            var policies = await CspAsync(client, (method, path, role, status), null, cancellationToken);

            _ = await Assert.That(policies).HasSingleItem();
            _ = await Assert.That(policies[0]).IsEqualTo(AdminOnlyPolicy);
        }
        finally
        {
            await app.DisposeAsync();
            cleanup();
        }
    }

    [Test]
    [MethodDataSource(nameof(Kinds))]
    public async Task WithoutMiddleware_AForgedRequestHeaderChangesNothing(
        string method,
        string path,
        string? role,
        HttpStatusCode status,
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        var (app, cleanup) = await StartAsync(null, cancellationToken);
        try
        {
            using var client = app.GetTestClient();

            // HttpContext.Items is server-side state; a request header with the key's name is just a header.
            var policies = await CspAsync(
                client,
                (method, path, role, status),
                r => r.Headers.Add(ForgeCmsHttpContextItems.SecurityHeadersApplied, "true"),
                cancellationToken
            );

            _ = await Assert.That(policies).HasSingleItem();
            _ = await Assert.That(policies[0]).IsEqualTo(AdminOnlyPolicy);
        }
        finally
        {
            await app.DisposeAsync();
            cleanup();
        }
    }

    [Test]
    [MethodDataSource(nameof(Kinds))]
    public async Task WithHostHeaderAndWithoutMiddleware_TheHostHeaderStaysAlone(
        string method,
        string path,
        string? role,
        HttpStatusCode status,
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        var (app, cleanup) = await StartAsync(
            a =>
                a.Use(
                    (HttpContext context, RequestDelegate next) =>
                    {
                        // Set while the request is handled: the admin finds the header when its response starts.
                        context.Response.Headers[Csp] = HostPolicy;
                        return next(context);
                    }
                ),
            cancellationToken
        );
        try
        {
            using var client = app.GetTestClient();

            var policies = await CspAsync(client, (method, path, role, status), null, cancellationToken);

            _ = await Assert.That(policies).HasSingleItem();
            _ = await Assert.That(policies[0]).IsEqualTo(HostPolicy);
        }
        finally
        {
            await app.DisposeAsync();
            cleanup();
        }
    }

    [Test]
    [MethodDataSource(nameof(Kinds))]
    public async Task WithMiddleware_AdminLeavesTheFullDefaultPolicy(
        string method,
        string path,
        string? role,
        HttpStatusCode status,
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        // The sample host has the middleware; the public asset there is the real framework script.
        var samplePath = path == AssetPath ? "/cms/_framework/blazor.web.js" : path;
        using var logs = new LogCapture();
        await using var factory = new SampleFactory("Development", true, logs);
        using var client = factory.CreateClient();

        var policies = await CspAsync(client, (method, samplePath, role, status), null, cancellationToken);

        _ = await Assert.That(policies).HasSingleItem();
        _ = await Assert.That(policies[0]).IsEqualTo(DefaultPolicy);
        _ = await Assert
            .That(
                logs.Entries.Any(e =>
                    e.Level >= LogLevel.Warning
                    && e.Message.Contains("already has the header", StringComparison.Ordinal)
                )
            )
            .IsFalse();
    }
}
