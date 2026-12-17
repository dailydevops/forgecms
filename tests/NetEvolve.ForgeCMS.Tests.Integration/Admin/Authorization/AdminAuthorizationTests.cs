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
    public async Task Start_WithoutPolicy_FailsWithOptionsValidationError(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _ = await Assert.ThrowsAsync<OptionsValidationException>(() =>
            AdminHost.StartAsync(null, cancellationToken: cancellationToken)
        );
    }

    [Test]
    public async Task Start_WithEmptyRequirePolicyCall_StillValidatesWhenPolicyMissing(
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        _ = await Assert.ThrowsAsync<OptionsValidationException>(() =>
            AdminHost.StartAsync(_ => { }, "/admin", cancellationToken)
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
    public async Task AddForgeCmsAdmin_NullArguments_Throw(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _ = await Assert
            .That(() => ((IServiceCollection)null!).AddForgeCmsAdmin(_ => { }))
            .Throws<ArgumentNullException>();
        _ = await Assert.That(() => new ServiceCollection().AddForgeCmsAdmin(null!)).Throws<ArgumentNullException>();
    }

    [Test]
    [Arguments("/admin")]
    [Arguments("/admin/")]
    [Arguments("/_blazor/negotiate")]
    public async Task Request_Anonymous_IsChallenged(string path, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await using var app = await AdminHost.StartAsync(
            AdminHost.RequireAdminRole,
            cancellationToken: cancellationToken
        );
        using var client = AdminHost.ClientFor(app, null);

        using var response = await client.GetAsync(Rel(path), cancellationToken);

        _ = await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);
    }

    [Test]
    [Arguments("/admin")]
    [Arguments("/admin/")]
    [Arguments("/_blazor/negotiate")]
    public async Task Request_AuthenticatedWithoutPermission_IsForbidden(
        string path,
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        await using var app = await AdminHost.StartAsync(
            AdminHost.RequireAdminRole,
            cancellationToken: cancellationToken
        );
        using var client = AdminHost.ClientFor(app, "reader");

        using var response = await client.GetAsync(Rel(path), cancellationToken);

        _ = await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.Forbidden);
    }

    [Test]
    public async Task Request_AuthenticatedWithPermission_ReturnsAdminShell(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await using var app = await AdminHost.StartAsync(
            AdminHost.RequireAdminRole,
            cancellationToken: cancellationToken
        );
        using var client = AdminHost.ClientFor(app, AdminHost.RequiredRole);

        using var response = await client.GetAsync(Rel("/admin"), cancellationToken);

        _ = await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.OK);
        var html = await response.Content.ReadAsStringAsync(cancellationToken);
        _ = await Assert.That(html).Contains("synthetic-user");
        _ = await Assert.That(html).Contains("Sign out");
    }

    [Test]
    public async Task Request_HubNegotiate_AuthorizedUser_IsNotRejected(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await using var app = await AdminHost.StartAsync(
            AdminHost.RequireAdminRole,
            cancellationToken: cancellationToken
        );
        using var client = AdminHost.ClientFor(app, AdminHost.RequiredRole);

        using var response = await client.PostAsync(
            Rel("/_blazor/negotiate?negotiateVersion=1"),
            null,
            cancellationToken
        );

        _ = await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.OK);
    }

    [Test]
    public async Task Request_OutsideAdminPath_IsNotServedByAdmin(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await using var app = await AdminHost.StartAsync(
            AdminHost.RequireAdminRole,
            cancellationToken: cancellationToken
        );
        using var client = AdminHost.ClientFor(app, AdminHost.RequiredRole);

        using var response = await client.GetAsync(Rel("/other"), cancellationToken);

        _ = await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.NotFound);
    }

    [Test]
    public async Task SignOut_Anonymous_IsChallenged(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await using var app = await AdminHost.StartAsync(
            AdminHost.RequireAdminRole,
            cancellationToken: cancellationToken
        );
        using var client = AdminHost.ClientFor(app, null);

        using var response = await client.PostAsync(Rel("/admin/sign-out"), null, cancellationToken);

        _ = await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);
    }

    [Test]
    public async Task MapForgeCmsAdmin_InvalidPath_Throws(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var builder = WebApplication.CreateBuilder();
        _ = builder.Services.AddForgeCmsAdmin(AdminHost.RequireAdminRole);
        await using var app = builder.Build();

        _ = await Assert.That(() => app.MapForgeCmsAdmin(" ")).Throws<ArgumentException>();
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
    public async Task MapForgeCmsAdmin_OtherPath_Throws(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var builder = WebApplication.CreateBuilder();
        _ = builder.Services.AddForgeCmsAdmin(AdminHost.RequireAdminRole);
        await using var app = builder.Build();

        _ = await Assert.That(() => app.MapForgeCmsAdmin("/cms")).Throws<ArgumentException>();
    }
}
