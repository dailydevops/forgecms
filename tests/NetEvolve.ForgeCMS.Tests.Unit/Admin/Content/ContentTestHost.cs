namespace NetEvolve.ForgeCMS.Tests.Unit.Admin.Content;

using Bunit;
using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Authorization;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Markdown;
using NetEvolve.ForgeCMS.Tests.Contracts.Authorization;
using NetEvolve.ForgeCMS.Tests.Contracts.Content;
using NetEvolve.ForgeCMS.Tests.Unit.Audit;

internal sealed class ContentTestHost : IDisposable
{
    public ContentTestHost()
    {
        Context.JSInterop.Mode = JSRuntimeMode.Loose;
        _ = Context
            .Services.AddLogging()
            .AddLocalization()
            // Test setup: the commands the pages send run for a permissive actor.
            .AddSingleton<ICmsAuthorizer>(FixedRightsAuthorizer.AllowAll)
            .AddSingleton<ICurrentActorService>(new FixedActorService())
            .AddSingleton<IContentStore>(Store)
            .AddSingleton<NetEvolve.ForgeCMS.Abstractions.Routing.IContentRouteIndex>(
                new NetEvolve.ForgeCMS.Tests.Contracts.Routing.InMemoryContentRouteIndex([], [])
            )
            .AddSingleton<ISiteConfigurationProvider, FakeSiteConfigurationProvider>()
            .AddSingleton<IMarkdownRenderer, EchoMarkdownRenderer>();
        _ = Context.Services.AddForgeCms().UseTempAuditDirectory();
    }

    public BunitContext Context { get; } = new();

    public InMemoryContentStore Store { get; } = new();

    public async Task<ContentItem> SeedAsync(
        string slug,
        string title,
        bool draft = false,
        string body = "Body",
        IReadOnlyDictionary<string, object?>? metadata = null
    ) =>
        await Store.SaveAsync(
            new ContentItem
            {
                Id = ContentId.New(),
                Collection = "blog",
                Path = new ContentPath($"blog/{slug}.md"),
                Title = title,
                Draft = draft,
                Body = body,
                Order = 7,
                Metadata = metadata ?? new Dictionary<string, object?>(),
            },
            null,
            default
        );

    public void Dispose() => Context.Dispose();
}
