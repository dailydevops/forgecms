namespace NetEvolve.ForgeCMS.Tests.Unit.Plugins;

using NetEvolve.ForgeCMS.Tests.Unit.Audit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using NetEvolve.ForgeCMS.Abstractions.Hosting;
using NetEvolve.ForgeCMS.Abstractions.Plugins;
using NetEvolve.ForgeCMS.Markdown.Directives;
using NetEvolve.ForgeCMS.Plugins;
using NetEvolve.ForgeCMS.SecurityHeaders;
using NetEvolve.ForgeCMS.Templates;
using NetEvolve.ForgeCMS.Tests.Unit.Theming;

public class PluginRegistrationTests
{
    private static ServiceProvider Provider(Action<IForgeCmsBuilder> configure)
    {
        var services = new ServiceCollection().AddLogging();
        var builder = services.AddForgeCms().UseTempAuditDirectory();
        _ = builder.ConfigureServices(s =>
            s.Configure<ForgeTemplateOptions>(o => o.CoreDefaults.Add(new TestTheme().Configure))
        );
        configure(builder);
        return services.BuildServiceProvider();
    }

    private static OptionsValidationException Start(ServiceProvider provider) =>
        Assert.Throws<OptionsValidationException>(() =>
            _ = provider.GetRequiredService<IOptions<ForgePluginOptions>>().Value
        );

    [Test]
    public async Task Add_RegistersOneValidatedRegistration()
    {
        using var provider = Provider(b => b.AddForgeCmsPlugin<SamplePlugin>());

        var registration = provider.GetRequiredService<ForgePluginRegistration>();

        _ = await Assert.That(registration.Name).IsEqualTo("sample");
        _ = await Assert.That(registration.PluginType).IsEqualTo(typeof(SamplePlugin));
        _ = await Assert.That(registration.Directives.Select(d => d.Name)).IsEquivalentTo(["widget-stamp"]);
        _ = await Assert.That(registration.Templates.Count).IsEqualTo(2);
        _ = await Assert.That(registration.HeadContributions).IsEquivalentTo([typeof(MetaHead)]);
        _ = await Assert.That(registration.AdminNavigation.Single().Title).IsEqualTo("Sample <b>");
    }

    [Test]
    public async Task Add_SamePluginTypeTwice_IsIgnored()
    {
        using var provider = Provider(b => b.AddForgeCmsPlugin<SamplePlugin>().AddForgeCmsPlugin<SamplePlugin>());

        _ = await Assert.That(provider.GetServices<ForgePluginRegistration>().Count()).IsEqualTo(1);
        _ = await Assert.That(provider.GetRequiredService<IOptions<ForgePluginOptions>>().Value).IsNotNull();
    }

    [Test]
    public async Task Add_InvalidName_ThrowsAtRegistration()
    {
        var services = new ServiceCollection();
        var builder = services.AddForgeCms().UseTempAuditDirectory();

        _ = await Assert.That(() => builder.AddForgeCmsPlugin<UpperNamePlugin>()).Throws<ArgumentException>();
        _ = await Assert.That(services.Any(d => d.ServiceType == typeof(ForgePluginRegistration))).IsFalse();
    }

    [Test]
    public async Task Add_RequiredSlot_ThrowsAtRegistration()
    {
        var builder = new ServiceCollection().AddForgeCms().UseTempAuditDirectory();

        _ = await Assert.That(() => builder.AddForgeCmsPlugin<RequiredSlotPlugin>()).Throws<ArgumentException>();
    }

    [Test]
    public async Task Add_NullBuilder_Throws() =>
        _ = await Assert
            .That(() => ((IForgeCmsBuilder)null!).AddForgeCmsPlugin<SamplePlugin>())
            .Throws<ArgumentNullException>();

    [Test]
    public async Task ConfigureServices_RunsImmediatelyOnTheSameServices()
    {
        var services = new ServiceCollection();
        var builder = services.AddForgeCms().UseTempAuditDirectory();
        var ran = false;

        var returned = builder.ConfigureServices(s =>
        {
            ran = true;
            _ = s.AddSingleton("marker");
        });

        _ = await Assert.That(ran).IsTrue();
        _ = await Assert.That(returned).IsSameReferenceAs(builder);
        _ = await Assert.That(services.Any(d => d.ServiceType == typeof(string))).IsTrue();
        _ = await Assert.That(() => builder.ConfigureServices(null!)).Throws<ArgumentNullException>();
    }

    [Test]
    public async Task Start_NoConflict_Passes()
    {
        using var provider = Provider(b =>
            b.AddForgeCmsPlugin<SamplePlugin>().AddForgeCmsPlugin<AlphaPlugin>().AddForgeCmsPlugin<CommentsPlugin>()
        );

        _ = await Assert.That(provider.GetRequiredService<IOptions<ForgePluginOptions>>().Value).IsNotNull();
    }

    [Test]
    public async Task Start_TwoPluginsWithTheSameName_Fails()
    {
        using var provider = Provider(b => b.AddForgeCmsPlugin<TwinOnePlugin>().AddForgeCmsPlugin<TwinTwoPlugin>());

        var ex = Start(provider);

        _ = await Assert
            .That(ex.Message)
            .Contains("'twin'")
            .And.Contains(nameof(TwinOnePlugin))
            .And.Contains(nameof(TwinTwoPlugin));
    }

    [Test]
    public async Task Start_TwoPluginsWithTheSameDirectiveName_Fails()
    {
        using var provider = Provider(b =>
            b.AddForgeCmsPlugin<DirectiveOnePlugin>().AddForgeCmsPlugin<DirectiveTwoPlugin>()
        );

        var ex = Start(provider);

        _ = await Assert
            .That(ex.Message)
            .Contains("directive name 'stamp'")
            .And.Contains("dir-one")
            .And.Contains("dir-two");
    }

    [Test]
    public async Task Start_PluginUsingABuiltInDirectiveName_Fails()
    {
        using var provider = Provider(b => b.AddForgeCmsPlugin<BuiltInNamePlugin>());

        var ex = Start(provider);

        _ = await Assert.That(ex.Message).Contains("built-in directive name 'note'");
    }

    [Test]
    public async Task Start_TwoPluginsFillingTheSameSlot_Fails()
    {
        using var provider = Provider(b =>
            b.AddForgeCmsPlugin<CommentsPlugin>().AddForgeCmsPlugin<OtherCommentsPlugin>()
        );

        var ex = Start(provider);

        _ = await Assert
            .That(ex.Message)
            .Contains("slot Comments")
            .And.Contains("commenting")
            .And.Contains("commenting-other");
    }

    [Test]
    public async Task Start_ConflictFailsInEveryRegistrationOrder()
    {
        using var first = Provider(b =>
            b.AddForgeCmsPlugin<DirectiveTwoPlugin>().AddForgeCmsPlugin<DirectiveOnePlugin>()
        );

        _ = await Assert.That(Start(first).Message).Contains("directive name 'stamp'");
    }

    [Test]
    public async Task Directives_ArePartOfTheRegistryAndTheTemplates()
    {
        using var provider = Provider(b => b.AddForgeCmsPlugin<SamplePlugin>());

        var directives = provider.GetRequiredService<IOptions<DirectiveOptions>>().Value;
        var registry = provider.GetRequiredService<ForgeTemplateRegistry>();

        _ = await Assert.That(directives.Registrations.ContainsKey("widget-stamp")).IsTrue();
        _ = await Assert.That(directives.Registrations.ContainsKey("note")).IsTrue();
        _ = await Assert.That(registry.Resolve(typeof(WidgetStamp))).IsEqualTo(typeof(WidgetStampComponent));
        _ = await Assert.That(registry.Resolve(typeof(WidgetPanel))).IsEqualTo(typeof(WidgetPanelComponent));
    }

    [Test]
    public async Task Directive_OfTheHostWithTheSameName_Wins()
    {
        using var provider = Provider(b =>
            b.AddForgeCmsPlugin<SamplePlugin>()
                .AddDirective<OtherStamp>("widget-stamp")
                .ReplaceTemplate<OtherStamp, OtherStampComponent>()
        );

        var directives = provider.GetRequiredService<IOptions<DirectiveOptions>>().Value;

        _ = await Assert.That(directives.Registrations["widget-stamp"].Slot).IsEqualTo(typeof(OtherStamp));
    }

    [Test]
    public async Task Csp_PluginSources_AreAddedToTheMatchingListsOnce()
    {
        using var provider = Provider(b =>
            b.AddForgeCmsPlugin<SamplePlugin>()
                .ConfigureServices(s =>
                    s.Configure<SecurityHeaderOptions>(o => o.FrameSources.Add("https://widgets.example.org"))
                )
        );

        var options = provider.GetRequiredService<IOptions<SecurityHeaderOptions>>().Value;

        _ = await Assert.That(options.FrameSources).IsEquivalentTo(["https://widgets.example.org"]);
        _ = await Assert.That(options.ImageSources).IsEquivalentTo(["https://img.example.org:8443"]);
        _ = await Assert.That(options.ScriptSources).IsEmpty();
        _ = await Assert.That(options.StyleSources).IsEmpty();
        _ = await Assert.That(options.DefaultSources).IsEmpty();
        _ = await Assert.That(options.FormActionSources).IsEmpty();
    }
}
