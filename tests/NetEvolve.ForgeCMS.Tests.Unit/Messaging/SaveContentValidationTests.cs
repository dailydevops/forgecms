namespace NetEvolve.ForgeCMS.Tests.Unit.Messaging;

using System.ComponentModel.DataAnnotations;
using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Authorization;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.ContentTypes;
using NetEvolve.ForgeCMS.Abstractions.Messaging;
using NetEvolve.ForgeCMS.Tests.Contracts.Authorization;
using NetEvolve.ForgeCMS.Tests.Contracts.Content;
using NetEvolve.ForgeCMS.Tests.Unit.Audit;
using NetEvolve.Pulse.Extensibility;

public class SaveContentValidationTests
{
    private sealed class Doc
    {
        [Required]
        public string? Summary { get; set; }
    }

    private static ContentItem Item(string collection, params (string Key, object? Value)[] meta) =>
        new()
        {
            Id = ContentId.New(),
            Collection = collection,
            Path = new ContentPath($"{collection}/a.md"),
            Title = "A",
            Metadata = meta.ToDictionary(m => m.Key, m => m.Value),
        };

    private static (ServiceProvider Provider, InMemoryContentStore Store) Build(bool withType = true)
    {
        var store = new InMemoryContentStore();
        var services = new ServiceCollection();
        _ = services
            .AddLogging()
            .AddSingleton<ICmsAuthorizer>(FixedRightsAuthorizer.AllowAll)
            .AddSingleton<ICurrentActorService>(new FixedActorService())
            .AddSingleton<IContentStore>(store)
            .AddSingleton<NetEvolve.ForgeCMS.Abstractions.Routing.IContentRouteIndex>(
                new NetEvolve.ForgeCMS.Tests.Contracts.Routing.InMemoryContentRouteIndex([], [])
            );
        var builder = services.AddForgeCms().UseTempAuditDirectory();
        if (withType)
        {
            _ = builder.AddContentType<Doc>("docs");
        }

        return (services.BuildServiceProvider(), store);
    }

    private static async Task<ContentItem> SendAsync(ServiceProvider provider, ContentItem item)
    {
        using var scope = provider.CreateScope();
        return await scope
            .ServiceProvider.GetRequiredService<IMediator>()
            .SendAsync<SaveContent, ContentItem>(new SaveContent(item, null), default);
    }

    [Test]
    public async Task Save_InvalidForContentType_ThrowsWithFieldErrorsAndStoresNothing()
    {
        var (provider, store) = Build();
        using var owned = provider;

        var ex = await Assert
            .That(async () => await SendAsync(provider, Item("docs")))
            .Throws<ContentValidationException>();

        _ = await Assert.That(ex!.Errors.Select(e => e.Field)).IsEquivalentTo(["Summary"]);
        _ = await Assert.That(await store.GetAsync(new ContentPath("docs/a.md"), default)).IsNull();
    }

    [Test]
    public async Task Save_ValidForContentType_Stores()
    {
        var (provider, store) = Build();
        using var owned = provider;

        _ = await SendAsync(provider, Item("docs", ("summary", "Fine")));

        _ = await Assert.That(await store.GetAsync(new ContentPath("docs/a.md"), default)).IsNotNull();
    }

    [Test]
    public async Task Save_CollectionWithoutContentType_IsNotValidated()
    {
        var (provider, store) = Build();
        using var owned = provider;

        _ = await SendAsync(provider, Item("blog"));

        _ = await Assert.That(await store.GetAsync(new ContentPath("blog/a.md"), default)).IsNotNull();
    }

    [Test]
    public async Task Save_NoContentTypesRegistered_Stores()
    {
        var (provider, store) = Build(withType: false);
        using var owned = provider;

        _ = await SendAsync(provider, Item("docs"));

        _ = await Assert.That(await store.GetAsync(new ContentPath("docs/a.md"), default)).IsNotNull();
    }
}
