namespace NetEvolve.ForgeCMS.Tests.Integration.Documents;

using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Documents;
using NetEvolve.ForgeCMS.Templates;
using NetEvolve.ForgeCMS.Tests.Integration.Routing;

/// <summary>Starts routing test hosts with the test documents registered.</summary>
internal static class DocumentHost
{
    internal static DocumentDefinition Xml(
        string address = "/sitemap.xml",
        DocumentContentType type = DocumentContentType.Xml
    ) => new(address, type, typeof(TestXmlSlot), Model);

    internal static DocumentDefinition Atom(string address = "/feed.xml") =>
        new(address, DocumentContentType.Atom, typeof(TestAtomSlot), Model);

    internal static DocumentDefinition Text(string address = "/robots.txt") =>
        new(address, DocumentContentType.Text, typeof(TestTextSlot), Model);

    internal static async ValueTask<NetEvolve.ForgeCMS.Abstractions.Templates.ForgeModel> Model(
        IServiceProvider services,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        var state = services.GetRequiredService<TestDocumentState>();
        await Task.Yield();
        return state.Fail
            ? throw new InvalidOperationException("The document cannot be built.")
            : new TestDocumentModel(state.Text);
    }

    /// <summary>Registers the documents, the slot components and the shared state.</summary>
    internal static void Register(
        IServiceCollection services,
        TestDocumentState state,
        params DocumentDefinition[] documents
    )
    {
        _ = services.AddSingleton(state);
        _ = services.Configure<ForgeTemplateOptions>(o =>
            o.Registrations.Add(r =>
                r.Use<TestXmlSlot, TestXmlComponent>()
                    .Use<TestTextSlot, TestTextComponent>()
                    .Use<TestAtomSlot, TestAtomComponent>()
            )
        );
        foreach (var document in documents)
        {
            _ = services.AddForgeDocument(document);
        }
    }

    internal static Task<RoutingHost> StartAsync(
        IReadOnlyList<SeedPage> pages,
        TestDocumentState state,
        DocumentDefinition[] documents,
        Action<NetEvolve.ForgeCMS.ForgeCmsOptions>? options = null,
        Action<IServiceCollection>? services = null,
        Action<Microsoft.AspNetCore.Builder.WebApplication>? endpoints = null,
        IReadOnlyList<NetEvolve.ForgeCMS.Abstractions.Configuration.CollectionDefinition>? collections = null,
        CancellationToken ct = default
    ) =>
        RoutingHost.StartAsync(
            collections ?? StandardSite.Collections(),
            pages,
            options,
            s =>
            {
                Register(s, state, documents);
                services?.Invoke(s);
            },
            endpoints: endpoints,
            cancellationToken: ct
        );
}
