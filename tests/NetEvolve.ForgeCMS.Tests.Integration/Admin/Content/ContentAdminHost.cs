namespace NetEvolve.ForgeCMS.Tests.Integration.Admin.Content;

using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Markdown;
using NetEvolve.ForgeCMS.Admin.Authorization;
using NetEvolve.ForgeCMS.Admin.Shell;
using NetEvolve.ForgeCMS.Tests.Contracts.Content;
using NetEvolve.ForgeCMS.Tests.Integration.Admin.Authorization;
using NetEvolve.Pulse;

internal static class ContentAdminHost
{
    public static async Task<WebApplication> StartAsync(string path, CancellationToken cancellationToken)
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
            .AddSingleton<IMarkdownRenderer, EchoMarkdownRenderer>();

        var app = builder.Build();
        _ = app.MapForgeCmsAdmin(path);
        await app.StartAsync(cancellationToken);
        return app;
    }
}
