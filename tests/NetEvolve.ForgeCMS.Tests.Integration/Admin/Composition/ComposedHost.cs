namespace NetEvolve.ForgeCMS.Tests.Integration.Admin.Composition;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Routing;
using NetEvolve.ForgeCMS.Admin.Authorization;
using NetEvolve.ForgeCMS.Admin.Shell;
using NetEvolve.ForgeCMS.Routing;
using NetEvolve.ForgeCMS.Tests.Contracts.Assets;
using NetEvolve.ForgeCMS.Tests.Integration.Admin.Authorization;
using NetEvolve.ForgeCMS.Tests.Integration.Routing;
using NetEvolve.ForgeCMS.Tests.Integration.Routing.Theme;
using NetEvolve.ForgeCMS.Theming;

/// <summary>The call orders a host author can write for <c>UseRouting</c>, <c>MapForgeCms</c> and <c>MapForgeCmsAdmin</c>.</summary>
public enum CompositionOrder
{
    AdminThenCms,
    CmsThenAdmin,
    UseRoutingAdminCms,
    UseRoutingCmsAdmin,
    AdminUseRoutingCms,
    CmsUseRoutingAdmin,
}

/// <summary>One host with the CMS fallback route and the admin, composed in the given order.</summary>
internal static class ComposedHost
{
    internal static async Task<WebApplication> StartAsync(
        CompositionOrder order,
        string prefix,
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        var parts = new RoutingHostParts(
            StandardSite.Collections(),
            [.. StandardSite.Pages(), new SeedPage("pages/administration.md", "Administration page", "Not the admin")]
        );
        foreach (var item in parts.Items)
        {
            _ = await parts.Store.SaveAsync(item, null, cancellationToken);
        }

        var builder = WebApplication.CreateBuilder();
        _ = builder.WebHost.UseTestServer();
        _ = builder.Logging.ClearProviders();
        _ = builder
            .Services.AddSingleton<IContentStore>(parts.CountingStore)
            .AddSingleton<IAssetStore>(new InMemoryAssetStore())
            .AddSingleton<IContentRouteIndex>(parts.CountingIndex)
            .AddSingleton<ISiteConfigurationProvider>(parts.Configuration)
            .AddSingleton(parts.Counter);
        _ = builder.Services.AddForgeCms().AddForgeCmsTheme<TestTheme>();
        _ = builder
            .Services.AddAuthentication(TestAuthHandler.SchemeName)
            .AddScheme<Microsoft.AspNetCore.Authentication.AuthenticationSchemeOptions, TestAuthHandler>(
                TestAuthHandler.SchemeName,
                null
            );
        _ = builder.Services.AddForgeCmsAdmin(AdminHost.RequireAdminRole);

        var app = builder.Build();
        switch (order)
        {
            case CompositionOrder.AdminThenCms:
                _ = app.MapForgeCmsAdmin(prefix);
                _ = app.MapForgeCms();
                break;
            case CompositionOrder.CmsThenAdmin:
                _ = app.MapForgeCms();
                _ = app.MapForgeCmsAdmin(prefix);
                break;
            case CompositionOrder.UseRoutingAdminCms:
                _ = app.UseRouting();
                _ = app.MapForgeCmsAdmin(prefix);
                _ = app.MapForgeCms();
                break;
            case CompositionOrder.UseRoutingCmsAdmin:
                _ = app.UseRouting();
                _ = app.MapForgeCms();
                _ = app.MapForgeCmsAdmin(prefix);
                break;
            case CompositionOrder.AdminUseRoutingCms:
                _ = app.MapForgeCmsAdmin(prefix);
                _ = app.UseRouting();
                _ = app.MapForgeCms();
                break;
            default:
                _ = app.MapForgeCms();
                _ = app.UseRouting();
                _ = app.MapForgeCmsAdmin(prefix);
                break;
        }

        await app.StartAsync(cancellationToken);
        return app;
    }
}
