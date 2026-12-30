namespace NetEvolve.ForgeCMS.Tests.Unit.Plugins;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using NetEvolve.ForgeCMS.Abstractions.Hosting;
using NetEvolve.ForgeCMS.Abstractions.Plugins;
using NetEvolve.ForgeCMS.SecurityHeaders;
using NetEvolve.ForgeCMS.Templates;
using NetEvolve.ForgeCMS.Tests.Unit.Audit;
using NetEvolve.ForgeCMS.Tests.Unit.Theming;

public class PluginScriptSourceTests
{
    private static ForgePluginBuilder Builder(out ForgePluginRegistration registration)
    {
        registration = new ForgePluginRegistration(typeof(ScriptOnePlugin), "script-one");
        return new(registration);
    }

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

    [Test]
    public async Task ScriptSource_ExactHttpsOrigin_IsAcceptedAndNormalized()
    {
        var builder = Builder(out var registration);

        _ = builder.AddContentSecurityPolicySource(
            ForgeContentSecurityPolicyDirective.ScriptSource,
            "https://Giscus.App:443"
        );

        var source = registration.ContentSecurityPolicySources.Single();
        _ = await Assert.That(source.Directive).IsEqualTo(ForgeContentSecurityPolicyDirective.ScriptSource);
        _ = await Assert.That(source.Source).IsEqualTo("https://giscus.app");
    }

    [Test]
    [Arguments("*")]
    [Arguments("'unsafe-inline'")]
    [Arguments("'unsafe-eval'")]
    [Arguments("'self'")]
    [Arguments("https://*.x.example")]
    [Arguments("http://a.example")]
    [Arguments("data:")]
    [Arguments("blob:")]
    [Arguments("https:")]
    [Arguments("https://a.example/path")]
    [Arguments("https://127.0.0.1")]
    [Arguments("https://[::1]")]
    [Arguments("https://b\u00fccher.example")]
    [Arguments("https://a.example; script-src *")]
    [Arguments("https://a.example *")]
    [Arguments("https://a.example https://b.example")]
    public async Task ScriptSource_InvalidSource_IsRejected(string source)
    {
        var builder = Builder(out var registration);

        _ = await Assert
            .That(() =>
                builder.AddContentSecurityPolicySource(ForgeContentSecurityPolicyDirective.ScriptSource, source)
            )
            .Throws<ArgumentException>();
        _ = await Assert.That(registration.ContentSecurityPolicySources).IsEmpty();
    }

    [Test]
    public async Task Applier_PutsThePluginScriptSourceNextToHostEntries_AndLeavesTheForbiddenListsEmpty()
    {
        using var provider = Provider(b =>
            b.AddForgeCmsPlugin<ScriptOnePlugin>()
                .ConfigureServices(s =>
                    s.Configure<SecurityHeaderOptions>(o => o.ScriptSources.Add("https://cdn.example"))
                )
        );

        var options = provider.GetRequiredService<IOptions<SecurityHeaderOptions>>().Value;

        _ = await Assert.That(options.ScriptSources).IsEquivalentTo(["https://cdn.example", "https://giscus.app"]);
        _ = await Assert.That(options.StyleSources).IsEmpty();
        _ = await Assert.That(options.DefaultSources).IsEmpty();
        _ = await Assert.That(options.FormActionSources).IsEmpty();
    }

    [Test]
    public async Task Applier_TwoPluginsWithTheSameOrigin_GiveOneEntry()
    {
        using var provider = Provider(b => b.AddForgeCmsPlugin<ScriptOnePlugin>().AddForgeCmsPlugin<ScriptTwoPlugin>());

        var options = provider.GetRequiredService<IOptions<SecurityHeaderOptions>>().Value;

        _ = await Assert.That(options.ScriptSources).IsEquivalentTo(["https://giscus.app"]);
    }
}
