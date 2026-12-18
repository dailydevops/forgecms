namespace NetEvolve.ForgeCMS.Tests.Unit.Templates;

using NetEvolve.ForgeCMS.Tests.Unit.Audit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NetEvolve.ForgeCMS.Abstractions.Hosting;
using NetEvolve.ForgeCMS.Abstractions.Templates;
using NetEvolve.ForgeCMS.Templates;

public class TemplateSlotEngineTests
{
    internal static readonly PostCardModel Card = new(
        new Uri("https://example.test/p"),
        "Synthetic title",
        default,
        "S"
    );

    private abstract class UnregisteredSlot : ForgeTemplate<PostCardModel>;

    private static void RegisterAllSlots(IForgeTemplateRegistry r) =>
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
        configure(services.AddForgeCms().UseTempAuditDirectory());
        return services.BuildServiceProvider();
    }

    private static async Task<string> RenderAsync(IServiceProvider provider, Type slot)
    {
        await using var renderer = new HtmlRenderer(provider, provider.GetRequiredService<ILoggerFactory>());
        return await renderer.Dispatcher.InvokeAsync(async () =>
        {
            var output = await renderer.RenderComponentAsync<Host>(
                ParameterView.FromDictionary(new Dictionary<string, object?> { ["Slot"] = slot })
            );
            return output.ToHtmlString();
        });
    }

    [Test]
    public async Task Render_ReplacedSlot_RendersReplacement()
    {
        using var provider = Provider(s =>
        {
            _ = s.Services.Configure<ForgeTemplateOptions>(o => o.Registrations.Add(RegisterAllSlots));
            _ = s.ReplaceTemplate<PostCard, ReplacementCard>();
        });

        _ = await Assert.That(await RenderAsync(provider, typeof(PostCard))).IsEqualTo("replaced:Synthetic title");
    }

    [Test]
    public async Task Render_UnreplacedSlot_RendersRegisteredComponent()
    {
        using var provider = Provider(s =>
            s.Services.Configure<ForgeTemplateOptions>(o => o.Registrations.Add(RegisterAllSlots))
        );

        _ = await Assert.That(await RenderAsync(provider, typeof(PostCard))).IsEqualTo("default:Synthetic title");
    }

    [Test]
    public async Task Render_SlotWithoutComponent_Throws()
    {
        using var provider = Provider(s =>
            s.Services.Configure<ForgeTemplateOptions>(o => o.Registrations.Add(RegisterAllSlots))
        );

        _ = await Assert.ThrowsAsync<InvalidOperationException>(async () =>
            await RenderAsync(provider, typeof(UnregisteredSlot))
        );
    }

    [Test]
    public async Task Validation_MissingSlots_FailsWithSlotNames()
    {
        using var provider = Provider(s => s.ReplaceTemplate<PostCard, ReplacementCard>());

        var ex = Assert.Throws<OptionsValidationException>(() =>
            _ = provider.GetRequiredService<IOptions<ForgeTemplateOptions>>().Value
        );

        _ = await Assert
            .That(ex.Message)
            .Contains(nameof(SiteLayout))
            .And.Contains(nameof(PageLayout))
            .And.Contains(nameof(Sidebar))
            .And.Contains(nameof(NoteDirective))
            .And.DoesNotContain(nameof(PostCard) + ",");
    }

    [Test]
    public async Task Validation_AllSlotsRegistered_Passes()
    {
        using var provider = Provider(s =>
            s.Services.Configure<ForgeTemplateOptions>(o => o.Registrations.Add(RegisterAllSlots))
        );

        _ = await Assert.That(provider.GetRequiredService<IOptions<ForgeTemplateOptions>>().Value).IsNotNull();
    }

    [Test]
    public async Task Registry_LastRegistrationWins()
    {
        var registry = new ForgeTemplateRegistry();
        _ = registry.Use<PostCard, DefaultCard>().Use<PostCard, ReplacementCard>();

        _ = await Assert.That(registry.Resolve(typeof(PostCard))).IsEqualTo(typeof(ReplacementCard));
    }

    [Test]
    public async Task Registry_AfterFreeze_RejectsRegistration()
    {
        var registry = new ForgeTemplateRegistry();
        registry.Freeze();

        _ = await Assert.That(() => registry.Use<PostCard, DefaultCard>()).Throws<InvalidOperationException>();
    }

    [Test]
    public async Task Resolve_Unregistered_ReturnsNull() =>
        await Assert.That(new ForgeTemplateRegistry().Resolve(typeof(PostCard))).IsNull();

    [Test]
    public async Task ReplaceTemplate_NullServices_Throws() =>
        await Assert
            .That(() => ForgeTemplateBuilderExtensions.ReplaceTemplate<PostCard, ReplacementCard>(null!))
            .Throws<ArgumentNullException>();

    private static string[] Compile(string code)
    {
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
            .Split(Path.PathSeparator)
            .Select(p => MetadataReference.CreateFromFile(p));
        var source = $$"""
            using Microsoft.Extensions.DependencyInjection;
            using NetEvolve.ForgeCMS.Abstractions.Hosting;
            using NetEvolve.ForgeCMS.Abstractions.Templates;
            using NetEvolve.ForgeCMS.Templates;
            {{code}}
            """;
        var compilation = CSharpCompilation.Create(
            "ReplaceProbe",
            [CSharpSyntaxTree.ParseText(source)],
            references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary)
        );
        return [.. compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).Select(d => d.Id)];
    }

    [Test]
    public async Task ReplaceTemplate_ComponentInheritsSlot_Compiles()
    {
        var errors = Compile(
            """
            public sealed class MyCard : PostCard;
            public static class P { public static IForgeCmsBuilder Run(IForgeCmsBuilder s) => s.ReplaceTemplate<PostCard, MyCard>(); }
            """
        );

        _ = await Assert.That(errors).IsEmpty();
    }

    [Test]
    public async Task ReplaceTemplate_ComponentOfOtherModel_FailsWithCS0311()
    {
        var errors = Compile(
            """
            public sealed class MyList : PostList;
            public static class P { public static IForgeCmsBuilder Run(IForgeCmsBuilder s) => s.ReplaceTemplate<PostCard, MyList>(); }
            """
        );

        _ = await Assert.That(errors).IsEquivalentTo(["CS0311"]);
    }
}
