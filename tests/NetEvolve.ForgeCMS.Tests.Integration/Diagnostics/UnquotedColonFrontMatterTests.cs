namespace NetEvolve.ForgeCMS.Tests.Integration.Diagnostics;

using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Diagnostics;
using NetEvolve.ForgeCMS.FlatFile.Content;
using NetEvolve.ForgeCMS.FlatFile.Routing;
using NetEvolve.ForgeCMS.Tests.Integration.FlatFile.Content;

public class UnquotedColonFrontMatterTests
{
    private const string Collection = """
        site:
          title: T
          baseUrl: https://example.org
        collections:
          - name: docs
            folder: docs
            urlPattern: /docs/{path}
            defaultSlot: PageLayout
        """;

    [Test]
    public async Task UnquotedColonInValue_SkipsTheFile_AndWarnsWithFileAndPosition()
    {
        using var fixture = new FlatFileFixture(Collection);
        fixture.Write("docs/ok.md", "---\ntitle: T\n---\nbody\n");
        fixture.Write("docs/colon.md", "---\ntitle: T\ndescription: About the site: a sample\n---\nbody\n");

        _ = fixture.Services.GetRequiredService<FlatFileContentRouteIndex>();
        _ = fixture.Services.GetRequiredService<IAssetStore>();
        _ = fixture.Store;
        var entries = fixture.Services.GetRequiredService<IContentDiagnostics>().GetEntries("docs/colon.md");

        _ = await Assert.That(entries.Count).IsEqualTo(1);
        _ = await Assert.That(entries[0].Code).IsEqualTo(ContentDiagnosticCodes.InvalidFrontMatter);
        _ = await Assert.That(entries[0].Line).IsEqualTo(3);
        var items = await fixture.Store.QueryAsync(new ContentQuery("docs", 10), default);
        _ = await Assert.That(items.Items.Select(i => i.Path.Value)).IsEquivalentTo(["docs/ok.md"]);
    }

    [Test]
    public async Task QuotedColonInValue_IsRead()
    {
        var doc = FrontMatterReader.Read("---\ndescription: \"About the site: a sample\"\n---\n");

        _ = await Assert.That(doc.Values["description"]).IsEqualTo("About the site: a sample");
    }
}
