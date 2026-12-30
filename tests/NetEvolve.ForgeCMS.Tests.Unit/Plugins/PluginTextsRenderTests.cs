namespace NetEvolve.ForgeCMS.Tests.Unit.Plugins;

using Bunit;
using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Diagnostics;
using NetEvolve.ForgeCMS.Plugins.GitHub;
using NetEvolve.ForgeCMS.Plugins.NuGet;
using NetEvolve.ForgeCMS.Tests.Unit.Search;

public class PluginTextsRenderTests
{
    [Test]
    [Arguments("de", "<span> Sterne: 5</span>", "Sprache: C#")]
    [Arguments("en", "<span> Stars: 5</span>", "Language: C#")]
    [Arguments(null, "<span> Stars: 5</span>", "Language: C#")]
    public async Task GitHub_RendersTheTextsOfThePageLanguage(string? language, string stars, string programming)
    {
        using var context = new BunitContext();
        var snapshot = new GitHubSnapshot();
        _ = context.Services.AddSingleton(new GitHubOptions(["example-org/example-repo"]));
        _ = context.Services.AddSingleton(snapshot);
        _ = context.Services.AddSingleton(new GitHubDiagnostics(new SearchSink()));
        _ = snapshot.Set("example-org/example-repo", new GitHubFigures(5, 6, 7, "C#"));

        var cut = context.Render<DefaultGitHub>(p =>
            p.Add(c => c.Model, new GitHubModel("example-org/example-repo") { Language = language })
        );

        _ = await Assert.That(cut.Markup).Contains(stars).And.Contains(programming);
    }

    [Test]
    [Arguments("de", ": 1234 Downloads insgesamt, neueste Version 2.0.0")]
    [Arguments("en", ": 1234 total downloads, latest version 2.0.0")]
    public async Task NuGet_RendersTheTextsOfThePageLanguage(string language, string expected)
    {
        using var context = new BunitContext();
        var snapshot = new NuGetSnapshot();
        _ = snapshot.Update("Synthetic.Package", new NuGetFigures(1234, "2.0.0"));
        _ = context.Services.AddSingleton<IContentDiagnosticsSink>(new SearchSink());
        _ = context.Services.AddSingleton(NuGetPackageIds.Create(["Synthetic.Package"]));
        _ = context.Services.AddSingleton(snapshot);
        _ = context.Services.AddSingleton<NuGetDiagnostics>();

        var cut = context.Render<NuGetComponent>(p =>
            p.Add(c => c.Model, new NuGetModel("Synthetic.Package") { Language = language })
        );

        _ = await Assert.That(cut.Markup).Contains(expected);
    }
}
