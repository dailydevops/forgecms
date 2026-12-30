namespace NetEvolve.ForgeCMS.Tests.Unit.Enrichers;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NetEvolve.ForgeCMS.Abstractions.Enrichers;
using NetEvolve.ForgeCMS.Abstractions.Templates;
using NetEvolve.ForgeCMS.Enrichers;
using NetEvolve.ForgeCMS.Templates;
using NetEvolve.ForgeCMS.Tests.Unit.Audit;
using NetEvolve.ForgeCMS.Theme.Standard;
using NetEvolve.ForgeCMS.Theming;

public class ModelEnrichmentTests
{
    private static readonly PostCardModel Card = new(new Uri("https://example.test/p"), "Synthetic", default, "S");

    private static ServiceProvider Provider(Action<NetEvolve.ForgeCMS.Abstractions.Hosting.IForgeCmsBuilder> configure)
    {
        var services = new ServiceCollection().AddLogging();
        configure(services.AddForgeCms().UseTempAuditDirectory().AddForgeCmsTheme<DefaultTheme>());
        return services.BuildServiceProvider();
    }

    [Test]
    public async Task Pipeline_MatchingTypesAndBaseTypes_RunsInRegistrationOrder(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var provider = Provider(b =>
            b.AddModelEnricher<ForgeModel, AnyEnricher>()
                .AddModelEnricher<PostCardModel, CardEnricher>()
                .AddModelEnricher<NavigationModel, NavEnricher>()
                .AddModelEnricher<ForgeModel, LastEnricher>()
        );
        using var scope = provider.CreateScope();

        var result = await scope
            .ServiceProvider.GetRequiredService<IModelEnrichmentPipeline>()
            .EnrichAsync(Card, cancellationToken);

        _ = await Assert.That(result.GetExtension<EnrichmentTrace>()!.Value).IsEqualTo("ACL");
        _ = await Assert.That(result).IsTypeOf<PostCardModel>();
    }

    [Test]
    public async Task Pipeline_NoMatchingEnricher_ReturnsSameInstance(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var provider = Provider(b => b.AddModelEnricher<NavigationModel, NavEnricher>());
        using var scope = provider.CreateScope();

        var result = await scope
            .ServiceProvider.GetRequiredService<IModelEnrichmentPipeline>()
            .EnrichAsync(Card, cancellationToken);

        _ = await Assert.That(result).IsSameReferenceAs(Card);
    }

    private static async Task<string> RenderAsync(IServiceProvider provider)
    {
        await using var renderer = new HtmlRenderer(provider, provider.GetRequiredService<ILoggerFactory>());
        return await renderer.Dispatcher.InvokeAsync(async () =>
            (
                await renderer.RenderComponentAsync<ForgeTemplate>(
                    ParameterView.FromDictionary(
                        new Dictionary<string, object?> { ["Slot"] = typeof(PostCard), ["Model"] = Card }
                    )
                )
            ).ToHtmlString()
        );
    }

    [Test]
    public async Task Render_TemplateReadsEnricherData_ThroughGetExtension()
    {
        using var provider = Provider(b =>
            b.ReplaceTemplate<PostCard, TraceCard>().AddModelEnricher<PostCardModel, CardEnricher>()
        );

        _ = await Assert.That(await RenderAsync(provider)).IsEqualTo("trace:C");
    }

    [Test]
    public async Task Render_WithoutEnrichers_PassesModelThrough()
    {
        using var provider = Provider(b => b.ReplaceTemplate<PostCard, TraceCard>());

        _ = await Assert.That(await RenderAsync(provider)).IsEqualTo("trace:");
    }
}
