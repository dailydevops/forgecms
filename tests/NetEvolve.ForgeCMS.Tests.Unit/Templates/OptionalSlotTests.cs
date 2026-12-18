namespace NetEvolve.ForgeCMS.Tests.Unit.Templates;

using NetEvolve.ForgeCMS.Tests.Unit.Audit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NetEvolve.ForgeCMS.Abstractions.Hosting;
using NetEvolve.ForgeCMS.Abstractions.Templates;
using NetEvolve.ForgeCMS.Templates;
using NetEvolve.ForgeCMS.Theme.Standard;
using NetEvolve.ForgeCMS.Theming;

public class OptionalSlotTests
{
    private abstract class UnregisteredRequiredSlot : ForgeTemplate<PostCardModel>;

    private static ServiceProvider Provider(Action<IForgeCmsBuilder>? configure = null, bool theme = true)
    {
        var services = new ServiceCollection().AddLogging();
        var builder = services.AddForgeCms().UseTempAuditDirectory();
        if (theme)
        {
            _ = builder.AddForgeCmsTheme<DefaultTheme>();
        }
        configure?.Invoke(builder);
        return services.BuildServiceProvider();
    }

    private static async Task<string> RenderAsync(IServiceProvider provider, Type slot, ForgeModel model)
    {
        await using var renderer = new HtmlRenderer(provider, provider.GetRequiredService<ILoggerFactory>());
        return await renderer.Dispatcher.InvokeAsync(async () =>
            (
                await renderer.RenderComponentAsync<ForgeTemplate>(
                    ParameterView.FromDictionary(new Dictionary<string, object?> { ["Slot"] = slot, ["Model"] = model })
                )
            ).ToHtmlString()
        );
    }

    private static readonly CommentsModel Model = new(new Uri("https://example.test/p"), "Hello", "en");

    [Test]
    public async Task Render_OptionalSlotWithoutComponent_RendersNothing()
    {
        using var provider = Provider();

        _ = await Assert.That(await RenderAsync(provider, typeof(Comments), Model)).IsEqualTo(string.Empty);
    }

    [Test]
    public async Task Render_OptionalSlotWithComponent_RendersComponent()
    {
        using var provider = Provider(b => b.ReplaceTemplate<Comments, FakeComments>());

        _ = await Assert.That(await RenderAsync(provider, typeof(Comments), Model)).IsEqualTo("comments:Hello");
    }

    [Test]
    public async Task Render_RequiredSlotWithoutComponent_Throws()
    {
        using var provider = Provider();

        _ = await Assert.ThrowsAsync<InvalidOperationException>(async () =>
            await RenderAsync(provider, typeof(UnregisteredRequiredSlot), TemplateSlotEngineTests.Card)
        );
    }

    [Test]
    public async Task Validation_OptionalSlotsMissing_DoNotAppearInTheError()
    {
        using var provider = Provider(b => b.ReplaceTemplate<PostCard, ReplacementCard>(), theme: false);

        var ex = Assert.Throws<OptionsValidationException>(() =>
            _ = provider.GetRequiredService<IOptions<ForgeTemplateOptions>>().Value
        );

        _ = await Assert
            .That(ex.Message)
            .Contains(nameof(SiteLayout))
            .And.DoesNotContain(nameof(Comments) + ",")
            .And.DoesNotContain(nameof(Head) + ",")
            .And.DoesNotContain(nameof(AuthorBox) + ",")
            .And.DoesNotContain(nameof(FeedTemplate) + ",");
    }

    [Test]
    public async Task Registry_MissingSlots_ListsOnlyTheTwelveRequiredSlots()
    {
        var missing = new ForgeTemplateRegistry().MissingSlots();

        _ = await Assert.That(missing.Count).IsEqualTo(12);
    }
}
