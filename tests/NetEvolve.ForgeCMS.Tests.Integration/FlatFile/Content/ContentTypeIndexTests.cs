namespace NetEvolve.ForgeCMS.Tests.Integration.FlatFile.Content;

using System.ComponentModel.DataAnnotations;
using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.ContentTypes;
using NetEvolve.ForgeCMS.Abstractions.Routing;

public class ContentTypeIndexTests
{
    private sealed class Doc
    {
        [Required]
        public string? Summary { get; set; }
    }

    private static FlatFileFixture Fixture() => new() { Configure = b => b.AddContentType<Doc>("docs") };

    [Test]
    public async Task Scan_ItemInvalidForItsContentType_IsLeftOutWithWarning(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var fixture = Fixture();
        fixture.Write("docs/ok.md", "---\ntitle: Ok\nsummary: Fine\n---\n");
        fixture.Write("docs/bad.md", "---\ntitle: Bad\n---\n");
        fixture.Write("blog/free.md", "---\ntitle: Free\n---\n");

        var docs = await fixture.Store.QueryAsync(new ContentQuery("docs", 10), cancellationToken);
        var blog = await fixture.Store.QueryAsync(new ContentQuery("blog", 10), cancellationToken);

        _ = await Assert.That(docs.Items.Select(i => i.Path.Value).ToArray()).IsEquivalentTo(["docs/ok.md"]);
        _ = await Assert.That(blog.Items.Count).IsEqualTo(1);
        _ = await Assert
            .That(
                fixture.Warnings.Any(w =>
                    w.Contains("InvalidFrontMatter", StringComparison.Ordinal)
                    && w.Contains("'docs/bad.md'", StringComparison.Ordinal)
                    && w.Contains("Summary", StringComparison.Ordinal)
                )
            )
            .IsTrue();
    }

    [Test]
    public async Task Scan_WithoutContentTypes_KeepsEveryItem(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var fixture = new FlatFileFixture();
        fixture.Write("docs/bad.md", "---\ntitle: Bad\n---\n");

        var docs = await fixture.Store.QueryAsync(new ContentQuery("docs", 10), cancellationToken);

        _ = await Assert.That(docs.Items.Count).IsEqualTo(1);
    }

    [Test]
    public async Task Rebuild_FileBecomesValid_IsIndexed(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var fixture = Fixture();
        fixture.Write("docs/a.md", "---\ntitle: A\n---\n");
        _ = await Assert
            .That((await fixture.Store.QueryAsync(new ContentQuery("docs", 10), cancellationToken)).Items)
            .IsEmpty();

        fixture.Write("docs/a.md", "---\ntitle: A\nsummary: Now fine\n---\n");
        _ = fixture.Store.Rebuild();

        _ = await Assert
            .That((await fixture.Store.QueryAsync(new ContentQuery("docs", 10), cancellationToken)).Items.Count)
            .IsEqualTo(1);
    }

    [Test]
    public async Task RouteIndex_ItemInvalidForItsContentType_IsNotRouted(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var fixture = Fixture();
        fixture.Write("docs/ok.md", "---\ntitle: Ok\nsummary: Fine\n---\n");
        fixture.Write("docs/bad.md", "---\ntitle: Bad\n---\n");
        var routes = fixture.Services.GetRequiredService<IContentRouteIndex>();

        _ = await Assert.That(await routes.ResolveAsync("/docs/ok", cancellationToken)).IsNotTypeOf<RouteNotFound>();
        _ = await Assert.That(await routes.ResolveAsync("/docs/bad", cancellationToken)).IsTypeOf<RouteNotFound>();
    }
}
