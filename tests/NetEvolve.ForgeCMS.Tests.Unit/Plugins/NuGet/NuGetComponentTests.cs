namespace NetEvolve.ForgeCMS.Tests.Unit.Plugins.NuGet;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NetEvolve.ForgeCMS.Abstractions.Diagnostics;
using NetEvolve.ForgeCMS.Plugins.NuGet;
using NetEvolve.ForgeCMS.Tests.Unit.Search;

public class NuGetComponentTests
{
    private static async Task<(string Html, SearchSink Sink)> RenderAsync(
        string id,
        NuGetFigures? figures,
        params string[] listed
    )
    {
        var sink = new SearchSink();
        var snapshot = new NuGetSnapshot();
        if (figures is not null)
        {
            _ = snapshot.Update("Synthetic.Package", figures);
        }

        using var provider = new ServiceCollection()
            .AddLogging()
            .AddSingleton<IContentDiagnosticsSink>(sink)
            .AddSingleton(NuGetPackageIds.Create(listed))
            .AddSingleton(snapshot)
            .AddSingleton<NuGetDiagnostics>()
            .BuildServiceProvider();
        await using var renderer = new HtmlRenderer(provider, provider.GetRequiredService<ILoggerFactory>());
        var html = await renderer.Dispatcher.InvokeAsync(async () =>
            (
                await renderer.RenderComponentAsync<NuGetComponent>(
                    ParameterView.FromDictionary(new Dictionary<string, object?> { ["Model"] = new NuGetModel(id) })
                )
            ).ToHtmlString()
        );
        return (html, sink);
    }

    [Test]
    public async Task Render_WithFigures_MatchesSnapshot()
    {
        var (html, sink) = await RenderAsync(
            "Synthetic.Package",
            new NuGetFigures(1234567, "2.1.0"),
            "Synthetic.Package"
        );

        _ = await Verify(html, "html");
        _ = await Assert.That(sink.Entries).IsEmpty();
    }

    [Test]
    public async Task Render_WithoutFigures_ShowsOnlyTheNameLink()
    {
        var (html, sink) = await RenderAsync("Synthetic.Package", null, "Synthetic.Package");

        _ = await Verify(html, "html");
        _ = await Assert.That(sink.Entries).IsEmpty();
    }

    [Test]
    public async Task Render_NameIgnoringCase_UsesTheListedFigures()
    {
        var (html, _) = await RenderAsync("synthetic.package", new NuGetFigures(5, "1.0.0"), "Synthetic.Package");

        _ = await Assert.That(html).Contains("5 total downloads, latest version 1.0.0");
    }

    [Test]
    public async Task Render_NotListed_ShowsTheNameLinkWithoutFiguresAndReports()
    {
        var (html, sink) = await RenderAsync("Unlisted.Package", new NuGetFigures(5, "1.0.0"), "Synthetic.Package");

        _ = await Verify(html, "html");
        var entry = sink.Entries.Single();
        _ = await Assert.That(entry.Code).IsEqualTo(NuGetDiagnostics.NotListedCode);
        _ = await Assert.That(entry.Message).Contains("Unlisted.Package");
        _ = await Assert.That(entry.SourcePath).IsEmpty();
        _ = await Assert.That(entry.Line).IsNull();
    }

    [Test]
    [Arguments("")]
    [Arguments("<script>alert(1)</script>")]
    [Arguments("a\"onmouseover=\"x")]
    [Arguments("../../evil")]
    public async Task Render_InvalidId_RendersNothingAndReports(string id)
    {
        var (html, sink) = await RenderAsync(id, null, "Synthetic.Package");

        _ = await Assert.That(html).IsEmpty();
        _ = await Assert.That(sink.Entries.Single().Code).IsEqualTo(NuGetDiagnostics.NotListedCode);
    }

    [Test]
    public async Task Render_SameUnlistedNameTwice_IsReportedOnce()
    {
        var sink = new SearchSink();
        var diagnostics = new NuGetDiagnostics(
            new ServiceCollection().AddSingleton<IContentDiagnosticsSink>(sink).BuildServiceProvider()
        );

        diagnostics.NotListed("Unlisted.Package");
        diagnostics.NotListed("Unlisted.Package");
        diagnostics.NotListed("Another.Package");

        _ = await Assert.That(sink.Entries.Count).IsEqualTo(2);
    }

    [Test]
    public async Task NotListed_ManyNames_AreBounded()
    {
        var sink = new SearchSink();
        var diagnostics = new NuGetDiagnostics(
            new ServiceCollection().AddSingleton<IContentDiagnosticsSink>(sink).BuildServiceProvider()
        );

        foreach (var i in Enumerable.Range(0, 500))
        {
            diagnostics.NotListed($"Package.{i}");
        }

        _ = await Assert.That(sink.Entries.Count).IsEqualTo(100);
    }

    [Test]
    public async Task Diagnostics_WithoutASink_DoNotThrow()
    {
        var diagnostics = new NuGetDiagnostics(new ServiceCollection().BuildServiceProvider());

        diagnostics.NotListed("Unlisted.Package");
        diagnostics.FetchFailed(["Synthetic.Package"]);

        _ = await Assert.That(diagnostics).IsNotNull();
    }
}
