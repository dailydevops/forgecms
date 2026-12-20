namespace NetEvolve.ForgeCMS.Tests.Unit.Plugins;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using NetEvolve.ForgeCMS.Abstractions.Diagnostics;
using NetEvolve.ForgeCMS.Abstractions.Hosting;
using NetEvolve.ForgeCMS.Abstractions.Plugins;
using NetEvolve.ForgeCMS.Plugins;
using NetEvolve.ForgeCMS.Tests.Unit.Audit;
using NetEvolve.ForgeCMS.Tests.Unit.Theming;

public class PluginDiagnosticCodeTests
{
    private static (ForgePluginBuilder Builder, ForgePluginRegistration Registration) Create(string name = "texty")
    {
        var registration = new ForgePluginRegistration(typeof(AlphaPlugin), name);
        return (new ForgePluginBuilder(registration), registration);
    }

    [Test]
    public async Task Add_StoresTheCodesAndTheResources_AndReturnsTheBuilder()
    {
        var (builder, registration) = Create();

        var returned = builder.AddDiagnosticTexts<PluginDiagnosticCodeTests>(
            new ForgePluginDiagnosticCode("TextyFirst", "name", "count"),
            new ForgePluginDiagnosticCode("textySecond")
        );

        _ = await Assert.That(returned).IsSameReferenceAs(builder);
        var texts = registration.DiagnosticTexts.Single();
        _ = await Assert.That(texts.Resources).IsEqualTo(typeof(PluginDiagnosticCodeTests));
        _ = await Assert.That(texts.Codes.Select(c => c.Code)).IsEquivalentTo(["TextyFirst", "textySecond"]);
        _ = await Assert.That(texts.Codes[0].Arguments).IsEquivalentTo(["name", "count"]);
    }

    [Test]
    public async Task Code_CopiesTheArguments()
    {
        var arguments = new[] { "name" };
        var code = new ForgePluginDiagnosticCode("TextyFirst", arguments);

        arguments[0] = "other";

        _ = await Assert.That(code.Arguments).IsEquivalentTo(["name"]);
    }

    [Test]
    public async Task NullArguments_Throw()
    {
        var (builder, _) = Create();

        _ = await Assert.That(() => new ForgePluginDiagnosticCode(null!)).Throws<ArgumentNullException>();
        _ = await Assert
            .That(() => new ForgePluginDiagnosticCode("TextyA", (string[])null!))
            .Throws<ArgumentNullException>();
        _ = await Assert.That(() => new ForgePluginDiagnosticCode("TextyA", [null!])).Throws<ArgumentNullException>();
        _ = await Assert
            .That(() => builder.AddDiagnosticTexts<PluginDiagnosticCodeTests>(null!))
            .Throws<ArgumentNullException>();
        _ = await Assert
            .That(() => builder.AddDiagnosticTexts<PluginDiagnosticCodeTests>([null!]))
            .Throws<ArgumentNullException>();
    }

    [Test]
    [Arguments("")]
    [Arguments("1Texty")]
    [Arguments("Texty-One")]
    [Arguments("Texty One")]
    [Arguments("Texty_One")]
    [Arguments("TextyÄ")]
    public async Task ACodeOutsideThePattern_Throws(string code)
    {
        var (builder, registration) = Create();

        _ = await Assert
            .That(() => builder.AddDiagnosticTexts<PluginDiagnosticCodeTests>(new ForgePluginDiagnosticCode(code)))
            .Throws<ArgumentException>();
        _ = await Assert.That(registration.DiagnosticTexts).IsEmpty();
    }

    [Test]
    public async Task TheLengthOfACode_IsLimitedTo64()
    {
        var (builder, _) = Create();

        _ = builder.AddDiagnosticTexts<PluginDiagnosticCodeTests>(
            new ForgePluginDiagnosticCode("Texty" + new string('a', 59))
        );
        _ = await Assert
            .That(() =>
                builder.AddDiagnosticTexts<PluginDiagnosticCodeTests>(
                    new ForgePluginDiagnosticCode("Texty" + new string('b', 60))
                )
            )
            .Throws<ArgumentException>();
    }

    [Test]
    public async Task ACodeWithoutThePluginNameAsPrefix_Throws()
    {
        var (builder, _) = Create();

        _ = await Assert
            .That(() =>
                builder.AddDiagnosticTexts<PluginDiagnosticCodeTests>(new ForgePluginDiagnosticCode("OtherFailed"))
            )
            .Throws<ArgumentException>();
        _ = builder.AddDiagnosticTexts<PluginDiagnosticCodeTests>(new ForgePluginDiagnosticCode("TEXTYFailed"));
    }

    [Test]
    public async Task AHyphenOfThePluginName_IsLeftOutOfThePrefix()
    {
        var (builder, registration) = Create("comments-giscus");

        _ = builder.AddDiagnosticTexts<PluginDiagnosticCodeTests>(
            new ForgePluginDiagnosticCode("CommentsGiscusFailed")
        );

        _ = await Assert.That(registration.DiagnosticTexts.Count).IsEqualTo(1);
    }

    [Test]
    public async Task ACoreCode_Throws_EvenWhenThePluginNameFits()
    {
        var (builder, _) = Create("invalid-front");
        var code = ContentDiagnosticCodes.InvalidFrontMatter;

        var ex = Assert.Throws<ArgumentException>(() =>
            builder.AddDiagnosticTexts<PluginDiagnosticCodeTests>(new ForgePluginDiagnosticCode(code))
        );
        _ = await Assert.That(ex.Message).Contains("core code");
        _ = await Assert
            .That(() =>
                builder.AddDiagnosticTexts<PluginDiagnosticCodeTests>(
                    new ForgePluginDiagnosticCode(code.ToUpperInvariant())
                )
            )
            .Throws<ArgumentException>();
    }

    [Test]
    public async Task ADuplicate_InOneCallOrAcrossCalls_Throws()
    {
        var (builder, _) = Create();

        _ = await Assert
            .That(() =>
                builder.AddDiagnosticTexts<PluginDiagnosticCodeTests>(
                    new ForgePluginDiagnosticCode("TextyA"),
                    new ForgePluginDiagnosticCode("TextyA")
                )
            )
            .Throws<ArgumentException>();
        _ = builder.AddDiagnosticTexts<PluginDiagnosticCodeTests>(new ForgePluginDiagnosticCode("TextyB"));
        _ = await Assert
            .That(() => builder.AddDiagnosticTexts<PluginDiagnosticCodeTests>(new ForgePluginDiagnosticCode("textyb")))
            .Throws<ArgumentException>();
    }

    [Test]
    public async Task AtMost50Codes_AreAllowed()
    {
        var (builder, registration) = Create();
        var codes = Enumerable.Range(0, 50).Select(i => new ForgePluginDiagnosticCode($"Texty{i}")).ToArray();

        _ = builder.AddDiagnosticTexts<PluginDiagnosticCodeTests>(codes);
        _ = await Assert.That(registration.DiagnosticTexts.Single().Codes.Count).IsEqualTo(50);
        _ = await Assert
            .That(() =>
                builder.AddDiagnosticTexts<PluginDiagnosticCodeTests>(new ForgePluginDiagnosticCode("TextyMore"))
            )
            .Throws<ArgumentException>();
    }

    [Test]
    public async Task ABadOrDuplicateArgumentName_OrTooManyArguments_Throws()
    {
        var (builder, _) = Create();
        string[][] bad =
        [
            [""],
            ["1a"],
            ["a-b"],
            [new string('a', 33)],
            ["a", "a"],
            ["a", "b", "c", "d", "e", "f", "g"],
        ];

        foreach (var arguments in bad)
        {
            _ = await Assert
                .That(() =>
                    builder.AddDiagnosticTexts<PluginDiagnosticCodeTests>(
                        new ForgePluginDiagnosticCode("TextyArgs", arguments)
                    )
                )
                .Throws<ArgumentException>();
        }
    }

    private static ServiceProvider Provider(Action<IForgeCmsBuilder> configure)
    {
        var services = new ServiceCollection().AddLogging();
        var builder = services.AddForgeCms().UseTempAuditDirectory();
        _ = builder.ConfigureServices(s =>
            s.Configure<NetEvolve.ForgeCMS.Templates.ForgeTemplateOptions>(o =>
                o.CoreDefaults.Add(new TestTheme().Configure)
            )
        );
        configure(builder);
        return services.BuildServiceProvider();
    }

    [Test]
    public async Task Start_ACodeClaimedByTwoPlugins_Fails()
    {
        using var provider = Provider(b => b.AddForgeCmsPlugin<ClaimPlugin>().AddForgeCmsPlugin<ClaimantPlugin>());

        var ex = Assert.Throws<OptionsValidationException>(() =>
            _ = provider.GetRequiredService<IOptions<ForgePluginOptions>>().Value
        );

        _ = await Assert.That(ex.Message).Contains("ClaimantShared").And.Contains("claim").And.Contains("claimant");
    }

    [Test]
    public async Task AddForgeCmsPlugin_ARegisteredPluginWithDiagnosticTexts_IsAvailableToTheAdmin()
    {
        using var provider = Provider(b => b.AddForgeCmsPlugin<ClaimantPlugin>());

        var registration = provider.GetRequiredService<ForgePluginRegistration>();

        _ = await Assert.That(registration.DiagnosticTexts.Single().Codes.Single().Code).IsEqualTo("ClaimantShared");
        _ = await Assert.That(provider.GetRequiredService<IOptions<ForgePluginOptions>>().Value).IsNotNull();
    }
}
