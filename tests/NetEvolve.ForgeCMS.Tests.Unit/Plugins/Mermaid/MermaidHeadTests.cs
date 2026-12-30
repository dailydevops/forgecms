namespace NetEvolve.ForgeCMS.Tests.Unit.Plugins.Mermaid;

using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Plugins;
using NetEvolve.ForgeCMS.Abstractions.Templates;
using NetEvolve.ForgeCMS.Plugins.Diagrams.Mermaid;
using NetEvolve.ForgeCMS.Tests.Unit.Audit;

public class MermaidHeadTests
{
    [Test]
    public async Task Head_RendersOnlyTheLoaderScript_MatchesSnapshot(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var services = new ServiceCollection().AddLogging();
        _ = services.AddForgeCms().UseTempAuditDirectory().AddMermaid();
        await using var provider = services.BuildServiceProvider();

        var html = await provider
            .GetRequiredService<IHeadContributionRenderer>()
            .RenderAsync(new HeadModel { Title = "Example" }, ct);

        _ = await Verify(html, "html");
    }

    [Test]
    public async Task Registration_NamesThePlugin_AndAddsNoContentSecurityPolicySource()
    {
        var registration = new ForgePluginRegistration(typeof(MermaidPlugin), "mermaid");
        new MermaidPlugin().Configure(new ForgePluginBuilder(registration));

        _ = await Assert.That(new MermaidPlugin().Name).IsEqualTo("mermaid");
        _ = await Assert.That(registration.ContentSecurityPolicySources).IsEmpty();
        _ = await Assert.That(registration.HeadContributions.Count).IsEqualTo(1);
    }
}
