namespace NetEvolve.ForgeCMS.Tests.Unit.Theming;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using NetEvolve.ForgeCMS.Abstractions.Hosting;
using NetEvolve.ForgeCMS.Abstractions.Templates;
using NetEvolve.ForgeCMS.Templates;
using NetEvolve.ForgeCMS.Tests.Unit.Audit;
using NetEvolve.ForgeCMS.Tests.Unit.Templates;
using NetEvolve.ForgeCMS.Theming;

public class ForgeThemeTests
{
    private static ServiceProvider Provider(Action<IForgeCmsBuilder> configure)
    {
        var services = new ServiceCollection();
        configure(services.AddForgeCms().UseTempAuditDirectory());
        return services.BuildServiceProvider();
    }

    [Test]
    public async Task Theme_RegistersSlotsColorModesAndAssets()
    {
        using var provider = Provider(b => b.AddForgeCmsTheme<TestTheme>());

        var registry = provider.GetRequiredService<ForgeTemplateRegistry>();
        var theme = provider.GetRequiredService<IOptions<ForgeThemeOptions>>().Value;

        _ = await Assert.That(registry.Resolve(typeof(PostCard))).IsEqualTo(typeof(DefaultCard));
        _ = await Assert.That(theme.SupportedColorModes).IsEqualTo(ColorModes.Dark);
        _ = await Assert.That(theme.AssetBasePath).IsEqualTo("/_content/NetEvolve.ForgeCMS.Tests.Unit");
    }

    [Test]
    public async Task Validation_NoTheme_FailsWithNoTheme()
    {
        using var provider = Provider(_ => { });

        var ex = Assert.Throws<OptionsValidationException>(() =>
            _ = provider.GetRequiredService<IOptions<ForgeThemeOptions>>().Value
        );

        _ = await Assert.That(ex.Message).Contains("no theme");
    }

    [Test]
    public async Task Validation_TwoThemes_Fails()
    {
        using var provider = Provider(b => b.AddForgeCmsTheme<TestTheme>().AddForgeCmsTheme<OtherTheme>());

        var ex = Assert.Throws<OptionsValidationException>(() =>
            _ = provider.GetRequiredService<IOptions<ForgeThemeOptions>>().Value
        );

        _ = await Assert.That(ex.Message).Contains("more than one theme");
    }

    [Test]
    public async Task ReplaceTemplate_BeforeTheme_StillWins()
    {
        using var provider = Provider(b =>
            b.ReplaceTemplate<PostCard, ReplacementCard>().AddForgeCmsTheme<TestTheme>()
        );

        _ = await Assert
            .That(provider.GetRequiredService<ForgeTemplateRegistry>().Resolve(typeof(PostCard)))
            .IsEqualTo(typeof(ReplacementCard));
    }

    [Test]
    public async Task ReplaceTemplate_AfterTheme_Wins()
    {
        using var provider = Provider(b =>
            b.AddForgeCmsTheme<TestTheme>().ReplaceTemplate<PostCard, ReplacementCard>()
        );

        _ = await Assert
            .That(provider.GetRequiredService<ForgeTemplateRegistry>().Resolve(typeof(PostCard)))
            .IsEqualTo(typeof(ReplacementCard));
    }

    [Test]
    public async Task AddForgeCmsTheme_NullBuilder_Throws() =>
        await Assert
            .That(() => ForgeThemeBuilderExtensions.AddForgeCmsTheme<TestTheme>(null!))
            .Throws<ArgumentNullException>();

    [Test]
    public async Task Options_NoTheme_ReturnsNoColorModesAndNoAssetPath()
    {
        var options = new ForgeThemeOptions();

        _ = await Assert.That(options.SupportedColorModes).IsEqualTo(ColorModes.None);
        _ = await Assert.That(options.AssetBasePath).IsNull();
    }

    [Test]
    public async Task Options_TwoThemes_ReturnsNoColorModesAndNoAssetPath()
    {
        var options = new ForgeThemeOptions();
        options.Themes.Add(new TestTheme());
        options.Themes.Add(new OtherTheme());

        _ = await Assert.That(options.SupportedColorModes).IsEqualTo(ColorModes.None);
        _ = await Assert.That(options.AssetBasePath).IsNull();
    }
}
