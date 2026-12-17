namespace NetEvolve.ForgeCMS.Tests.Integration.Admin.Authorization;

using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using NetEvolve.ForgeCMS.Admin.Authorization;
using NetEvolve.ForgeCMS.Admin.Shell;

public class AdminAuthorizationTests
{
    private static Uri Rel(string path) => new(path, UriKind.Relative);

    [Test]
    [Arguments("/admin")]
    [Arguments("/cms")]
    public async Task Start_WithoutPolicy_FailsWithOptionsValidationError(
        string prefix,
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        _ = await Assert.ThrowsAsync<OptionsValidationException>(() =>
            AdminHost.StartAsync(null, prefix, cancellationToken)
        );
    }

    [Test]
    public async Task Start_WithConfigureThatSetsNoPolicy_Fails(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _ = await Assert.ThrowsAsync<OptionsValidationException>(() =>
            AdminHost.StartAsync(_ => { }, "/cms", cancellationToken)
        );
    }

    [Test]
    public async Task RequirePolicy_NullConfigure_Throws(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var options = new ForgeCmsAdminOptions();
        _ = await Assert.That(() => options.RequirePolicy(null!)).Throws<ArgumentNullException>();
    }

    [Test]
    public async Task RequirePolicy_OnlyAuthenticatedUser_Throws(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var options = new ForgeCmsAdminOptions();

        _ = await Assert.That(() => options.RequirePolicy(_ => { })).Throws<InvalidOperationException>();
        _ = await Assert.That(options.Policy).IsNull();
    }

    [Test]
    public async Task AddForgeCmsAdmin_NullArguments_Throw(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _ = await Assert
            .That(() => ((IServiceCollection)null!).AddForgeCmsAdmin(_ => { }))
            .Throws<ArgumentNullException>();
        _ = await Assert.That(() => new ServiceCollection().AddForgeCmsAdmin(null!)).Throws<ArgumentNullException>();
    }

    private static Task<HttpResponseMessage> SendAsync(
        HttpClient client,
        string path,
        CancellationToken cancellationToken
    ) =>
        path.EndsWith("negotiate", StringComparison.Ordinal)
            ? client.PostAsync(Rel(path), null, cancellationToken)
            : client.GetAsync(Rel(path), cancellationToken);

    [Test]
    [Arguments("/admin", "/admin")]
    [Arguments("/admin/", "/admin")]
    [Arguments("/cms", "/cms")]
    [Arguments("/cms/", "/cms")]
    [Arguments("/cms/_blazor/negotiate", "/cms")]
    public async Task Request_Anonymous_IsChallenged(string path, string prefix, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(path);
        cancellationToken.ThrowIfCancellationRequested();
        await using var app = await AdminHost.StartAsync(AdminHost.RequireAdminRole, prefix, cancellationToken);
        using var client = AdminHost.ClientFor(app, null);

        using var response = await SendAsync(client, path, cancellationToken);

        _ = await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);
    }

    [Test]
    [Arguments("/cms/")]
    [Arguments("/cms/_blazor/negotiate")]
    public async Task Request_AuthenticatedWithoutPermission_IsForbidden(
        string path,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(path);
        cancellationToken.ThrowIfCancellationRequested();
        await using var app = await AdminHost.StartAsync(AdminHost.RequireAdminRole, "/cms", cancellationToken);
        using var client = AdminHost.ClientFor(app, "reader");

        using var response = await SendAsync(client, path, cancellationToken);

        _ = await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.Forbidden);
    }

    [Test]
    [Arguments("/admin")]
    [Arguments("/cms")]
    public async Task Request_AuthenticatedWithPermission_ReturnsShellHonoringPrefix(
        string prefix,
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        await using var app = await AdminHost.StartAsync(AdminHost.RequireAdminRole, prefix, cancellationToken);
        using var client = AdminHost.ClientFor(app, AdminHost.RequiredRole);

        using var response = await client.GetAsync(Rel(prefix + "/"), cancellationToken);

        _ = await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.OK);
        var html = await response.Content.ReadAsStringAsync(cancellationToken);
        _ = await Assert.That(html).Contains("synthetic-user");
        _ = await Assert.That(html).Contains("Sign out");
        _ = await Assert.That(html).Contains($"<base href=\"http://localhost{prefix}/\"");
        _ = await Assert.That(html).Contains($"href=\"http://localhost{prefix}/\"");
        _ = await Assert.That(html).Contains($"action=\"http://localhost{prefix}/sign-out\"");
        _ = await Assert.That(html).Contains("src=\"_framework/blazor.web.js\"");
    }

    [Test]
    public async Task Request_HubNegotiate_AuthorizedUser_IsNotRejected(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await using var app = await AdminHost.StartAsync(AdminHost.RequireAdminRole, "/cms", cancellationToken);
        using var client = AdminHost.ClientFor(app, AdminHost.RequiredRole);

        using var response = await client.PostAsync(
            Rel("/cms/_blazor/negotiate?negotiateVersion=1"),
            null,
            cancellationToken
        );

        _ = await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.OK);
    }

    [Test]
    [Arguments("/_blazor/negotiate")]
    [Arguments("/_framework/blazor.web.js")]
    [Arguments("/")]
    [Arguments("/other")]
    public async Task Request_OutsidePrefix_IsNotServedByAdmin(string path, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await using var app = await AdminHost.StartAsync(AdminHost.RequireAdminRole, "/cms", cancellationToken);
        using var client = AdminHost.ClientFor(app, AdminHost.RequiredRole);

        using var response = await client.PostAsync(Rel(path), null, cancellationToken);

        _ = await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.NotFound);
    }

    [Test]
    public async Task SignOut_Anonymous_IsChallenged(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await using var app = await AdminHost.StartAsync(AdminHost.RequireAdminRole, "/cms", cancellationToken);
        using var client = AdminHost.ClientFor(app, null);

        using var response = await client.PostAsync(Rel("/cms/sign-out"), null, cancellationToken);

        _ = await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);
    }

    [Test]
    public async Task SignOut_WithoutPermission_IsForbidden(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await using var app = await AdminHost.StartAsync(AdminHost.RequireAdminRole, "/cms", cancellationToken);
        using var client = AdminHost.ClientFor(app, "reader");

        using var response = await client.PostAsync(Rel("/cms/sign-out"), null, cancellationToken);

        _ = await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.Forbidden);
    }

    [Test]
    [Arguments("")]
    [Arguments("/")]
    [Arguments("admin")]
    [Arguments("/admin/")]
    [Arguments(" ")]
    [Arguments("/ad min")]
    [Arguments("/admin ")]
    public async Task MapForgeCmsAdmin_InvalidPath_Throws(string path, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var builder = WebApplication.CreateBuilder();
        _ = builder.Services.AddForgeCmsAdmin(AdminHost.RequireAdminRole);
        await using var app = builder.Build();

        _ = await Assert.That(() => app.MapForgeCmsAdmin(path)).Throws<ArgumentException>();
    }

    [Test]
    public async Task MapForgeCmsAdmin_NullApp_Throws(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _ = await Assert
            .That(() => ForgeCmsAdminEndpointRouteBuilderExtensions.MapForgeCmsAdmin(null!))
            .Throws<ArgumentNullException>();
    }
}
