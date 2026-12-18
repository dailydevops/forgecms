namespace NetEvolve.ForgeCMS.Tests.Unit.Templates;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NetEvolve.ForgeCMS.Abstractions.Hosting;
using NetEvolve.ForgeCMS.Abstractions.Templates;
using NetEvolve.ForgeCMS.Markdown.Directives;
using NetEvolve.ForgeCMS.Templates;
using NetEvolve.ForgeCMS.Tests.Unit.Audit;
using NetEvolve.ForgeCMS.Tests.Unit.Markdown.Directives;

public class DirectiveStartValidationTests
{
    private static void RegisterBuiltIns(IForgeTemplateRegistry r) =>
        r.Use<PageLayout, A>()
            .Use<PostLayout, B>()
            .Use<PostList, C>()
            .Use<PostCard, DefaultCard>()
            .Use<Navigation, D>()
            .Use<Header, E>()
            .Use<Footer, F>()
            .Use<Sidebar, K>()
            .Use<NotFound, G>()
            .Use<ThemeToggle, H>()
            .Use<NoteDirective, I>()
            .Use<SiteLayout, J>();

    private static ServiceProvider Provider(Action<IForgeCmsBuilder> configure)
    {
        var services = new ServiceCollection().AddLogging();
        var builder = services.AddForgeCms().UseTempAuditDirectory();
        _ = services.Configure<ForgeTemplateOptions>(o => o.Registrations.Add(RegisterBuiltIns));
        configure(builder);
        return services.BuildServiceProvider();
    }

    private static OptionsValidationException Start(ServiceProvider provider) =>
        Assert.Throws<OptionsValidationException>(() =>
            _ = provider.GetRequiredService<IOptions<ForgeTemplateOptions>>().Value
        );

    private static async Task<string> RenderAsync(IServiceProvider provider, Type slot)
    {
        await using var renderer = new HtmlRenderer(provider, provider.GetRequiredService<ILoggerFactory>());
        return await renderer.Dispatcher.InvokeAsync(async () =>
        {
            var output = await renderer.RenderComponentAsync<DirectiveSlotHost>(
                ParameterView.FromDictionary(new Dictionary<string, object?> { ["Slot"] = slot })
            );
            return output.ToHtmlString();
        });
    }

    [Test]
    public async Task Start_ConcreteComponentAsDirective_FailsNamingDirectiveAndSlot()
    {
        using var provider = Provider(b => b.AddDirective<ConcreteDirective>("x"));

        var ex = Start(provider);

        _ = await Assert
            .That(ex.Message)
            .Contains("'x'")
            .And.Contains(nameof(ConcreteDirective))
            .And.Contains("ForgeDirective<TModel>")
            .And.Contains("ReplaceTemplate");
    }

    [Test]
    public async Task Start_SlotWithoutComponent_FailsNamingDirectiveAndSlot()
    {
        using var provider = Provider(b => b.AddDirective<BadgeDirective>("badge"));

        var ex = Start(provider);

        _ = await Assert.That(ex.Message).Contains("'badge'").And.Contains(nameof(BadgeDirective));
    }

    [Test]
    public async Task Start_SeveralDirectivesAndMissingBuiltIns_OneMessageListsAll()
    {
        var services = new ServiceCollection().AddLogging();
        var builder = services
            .AddForgeCms()
            .UseTempAuditDirectory()
            .AddDirective<BadgeDirective>("badge")
            .AddDirective<StampDirective>("stamp");
        using var provider = services.BuildServiceProvider();

        var ex = Start(provider);

        _ = await Assert
            .That(ex.Message)
            .Contains("'badge'")
            .And.Contains("'stamp'")
            .And.Contains(nameof(StampDirective))
            .And.Contains(nameof(SiteLayout));
        _ = await Assert.That(builder).IsNotNull();
    }

    [Test]
    public async Task Start_RegisteredDirective_RendersComponent()
    {
        using var provider = Provider(b =>
            b.AddDirective<BadgeDirective>("badge").ReplaceTemplate<BadgeDirective, BadgeComponent>()
        );

        _ = await Assert.That(provider.GetRequiredService<IOptions<ForgeTemplateOptions>>().Value).IsNotNull();
        _ = await Assert.That(await RenderAsync(provider, typeof(BadgeDirective))).IsEqualTo("badge:t");
    }

    [Test]
    public async Task Start_ReplaceTemplateBeforeAddDirective_Passes()
    {
        using var provider = Provider(b =>
            b.ReplaceTemplate<BadgeDirective, BadgeComponent>().AddDirective<BadgeDirective>("badge")
        );

        _ = await Assert.That(provider.GetRequiredService<IOptions<ForgeTemplateOptions>>().Value).IsNotNull();
    }

    [Test]
    public async Task Start_ThemeReplacedLater_ValidatesFinalState()
    {
        using var provider = Provider(b =>
            b.ReplaceTemplate<BadgeDirective, BadgeComponent>()
                .AddDirective<BadgeDirective>("badge")
                .ReplaceTemplate<BadgeDirective, OtherBadgeComponent>()
        );

        _ = await Assert.That(provider.GetRequiredService<IOptions<ForgeTemplateOptions>>().Value).IsNotNull();
        _ = await Assert.That(await RenderAsync(provider, typeof(BadgeDirective))).IsEqualTo("other:t");
    }

    [Test]
    public async Task Start_UnknownDirectiveInContent_DoesNotFail(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var host = new DirectiveTestHost();

        var html = await host.RenderAsync(":::nope\ntext\n:::", cancellationToken);

        _ = await Assert.That(html).Contains("text");
        _ = await Assert.That(host.Services.GetRequiredService<IOptions<ForgeTemplateOptions>>()).IsNotNull();
    }
}
