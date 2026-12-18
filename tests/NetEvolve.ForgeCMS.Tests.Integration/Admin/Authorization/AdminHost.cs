namespace NetEvolve.ForgeCMS.Tests.Integration.Admin.Authorization;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Admin.Authorization;
using NetEvolve.ForgeCMS.Admin.Roles;
using NetEvolve.ForgeCMS.Admin.Shell;

internal static class AdminHost
{
    public const string RequiredRole = "cms-admin";

    /// <summary>Starts an in-memory host; <paramref name="configureAdmin"/> null means no admin registration options.</summary>
    public static async Task<WebApplication> StartAsync(
        Action<ForgeCmsAdminOptions>? configureAdmin,
        string path = "/admin",
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        var builder = WebApplication.CreateBuilder();
        _ = builder.WebHost.UseTestServer();
        _ = builder
            .Services.AddAuthentication(TestAuthHandler.SchemeName)
            .AddScheme<Microsoft.AspNetCore.Authentication.AuthenticationSchemeOptions, TestAuthHandler>(
                TestAuthHandler.SchemeName,
                null
            );
        _ = builder.Services.AddForgeCmsAdmin(configureAdmin ?? (_ => { }));

        var app = builder.Build();
        _ = app.MapForgeCmsAdmin(path);
        await app.StartAsync(cancellationToken);
        return app;
    }

    public static Action<ForgeCmsAdminOptions> RequireAdminRole { get; } =
        o =>
        {
            o.RequirePolicy(p => p.RequireClaim("role", RequiredRole));
            o.MapRoles("role", RequiredRole, AdminRole.Admin);
        };

    public static HttpClient ClientFor(WebApplication app, string? role)
    {
        var client = app.GetTestClient();
        if (role is not null)
        {
            client.DefaultRequestHeaders.Add(TestAuthHandler.RoleHeader, role);
        }
        return client;
    }
}
