namespace NetEvolve.ForgeCMS.Tests.Integration.Preview;

using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Preview;
using NetEvolve.ForgeCMS.Abstractions.Templates;
using NetEvolve.ForgeCMS.Templates;
using NetEvolve.ForgeCMS.Tests.Integration.Assets;
using NetEvolve.ForgeCMS.Tests.Integration.Routing;

/// <summary>Starts the routing test host with the preview theme, a test authorizer (or none) and a draft site.</summary>
internal static class PreviewHost
{
    internal static async Task<(
        RoutingHost Host,
        TestPreviewAuthorizer? Authorizer,
        RecordingAssetStore Assets
    )> StartAsync(
        CancellationToken ct,
        bool withAuthorizer = true,
        IReadOnlyList<SeedPage>? extraPages = null,
        IPreviewAuthorizer? custom = null
    )
    {
        ct.ThrowIfCancellationRequested();
        var authorizer = withAuthorizer ? new TestPreviewAuthorizer() : null;
        var assets = new RecordingAssetStore();
        await assets.AddAsync("pages/hidden/file.png", "secret-bytes", "image/png", ct);
        var host = await RoutingHost.StartAsync(
            StandardSite.Collections(),
            [
                .. StandardSite.Pages(),
                new SeedPage("pages/draft.md", "Draft title", "Draft body", StandardSite.Meta(("draft", true))),
                new SeedPage(
                    "pages/wip.md",
                    "WIP title",
                    "WIP body",
                    StandardSite.Meta(("permalink", "/hidden/place"), ("draft", true))
                ),
                new SeedPage(
                    "posts/draft-post.md",
                    "Draft post",
                    "x",
                    StandardSite.Meta(("draft", true)),
                    StandardSite.Day.AddDays(99)
                ),
                new SeedPage("pages/hidden/file.png", "file"),
                new SeedPage("pages/hidden/missing.png", "missing"),
                new SeedPage("pages/hidden/index.md", "Hidden", "x", StandardSite.Meta(("draft", true))),
                .. extraPages ?? [],
            ],
            services: s =>
            {
                _ = s.AddSingleton<IAssetStore>(assets);
                _ = s.Configure<ForgeTemplateOptions>(o =>
                    o.Registrations.Add(r => r.Use<SiteLayout, PreviewSiteLayout>())
                );
                if (custom is not null)
                {
                    _ = s.AddSingleton(custom);
                }
                else if (authorizer is not null)
                {
                    _ = s.AddSingleton<IPreviewAuthorizer>(authorizer);
                }
            },
            cancellationToken: ct
        );
        return (host, authorizer, assets);
    }

    internal static void Editor(IHeaderDictionary headers) => headers[TestPreviewAuthorizer.Header] = "1";
}
