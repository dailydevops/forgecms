namespace NetEvolve.ForgeCMS.Tests.Integration.FlatFile.Content;

using NetEvolve.ForgeCMS.Abstractions.Content;

public class FlatFileContentStoreLanguageTests
{
    internal const string Config = """
        site:
          title: Test Site
          baseUrl: https://example.org
          language: en
          languages: [en, de, pt-BR]
        collections:
          - name: pages
            folder: pages
            urlPattern: /{path}
            defaultSlot: PageLayout
        """;

    private static string Doc(string title) => $"---\ntitle: {title}\n---\ntext\n";

    private static FlatFileFixture Site()
    {
        var fixture = new FlatFileFixture(Config);
        fixture.Write("pages/about.md", Doc("About"));
        fixture.Write("pages/about.de.md", Doc("Ueber"));
        fixture.Write("de/pages/contact.md", Doc("Kontakt"));
        fixture.Write("PT-br/pages/contact.md", Doc("Contato"));
        return fixture;
    }

    [Test]
    [Arguments("pages/about.md", "en")]
    [Arguments("pages/about.de.md", "de")]
    [Arguments("de/pages/contact.md", "de")]
    [Arguments("PT-br/pages/contact.md", "pt-BR")]
    public async Task Get_DerivesTheLanguageOfTheFile(string path, string language, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var fixture = Site();

        var item = await fixture.Store.GetAsync(new ContentPath(path), ct);

        _ = await Assert.That(item!.Language).IsEqualTo(language);
    }

    [Test]
    public async Task Query_WithoutLanguage_ReturnsEveryLanguage(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var fixture = Site();

        var result = await fixture.Store.QueryAsync(new ContentQuery("pages", 50), ct);

        _ = await Assert.That(result.TotalCount).IsEqualTo(4);
    }

    [Test]
    public async Task Query_WithLanguage_ReturnsThatLanguageOnly(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var fixture = Site();

        var german = await fixture.Store.QueryAsync(new ContentQuery("pages", 50, Language: "de"), ct);
        var english = await fixture.Store.QueryAsync(new ContentQuery("pages", 50, Language: "en"), ct);
        var french = await fixture.Store.QueryAsync(new ContentQuery("pages", 50, Language: "fr"), ct);

        _ = await Assert.That(german.Items.Select(i => i.Title)).IsEquivalentTo(["Ueber", "Kontakt"]);
        _ = await Assert.That(english.Items.Select(i => i.Title)).IsEquivalentTo(["About"]);
        _ = await Assert.That(french.TotalCount).IsEqualTo(0);
    }

    [Test]
    public async Task Save_IgnoresTheGivenLanguage_AndDerivesItFromThePath(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var fixture = Site();
        var item = new ContentItem
        {
            Id = ContentId.New(),
            Collection = "pages",
            Path = new ContentPath("de/pages/new.md"),
            Title = "Neu",
            Language = "pt-BR",
        };

        var saved = await fixture.Store.SaveAsync(item, null, ct);

        _ = await Assert.That(saved.Language).IsEqualTo("de");
        _ = await Assert.That((await fixture.Store.GetAsync(item.Path, ct))!.Language).IsEqualTo("de");
    }

    [Test]
    public async Task Save_RejectsALanguageFolderThatDisagreesWithTheSuffix(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var fixture = Site();
        var item = new ContentItem
        {
            Id = ContentId.New(),
            Collection = "pages",
            Path = new ContentPath("de/pages/new.en.md"),
            Title = "Neu",
        };

        _ = await Assert.That(async () => await fixture.Store.SaveAsync(item, null, ct)).Throws<ArgumentException>();

        _ = await Assert.That(File.Exists(Path.Combine(fixture.Root, item.Path.Value))).IsFalse();
        var saved = await fixture.Store.QueryAsync(new ContentQuery("pages", 50), ct);
        _ = await Assert.That(fixture.Store.Rebuild()).IsTrue();
        var rescanned = await fixture.Store.QueryAsync(new ContentQuery("pages", 50), ct);
        _ = await Assert.That(saved.Items.Select(i => i.Path)).IsEquivalentTo(rescanned.Items.Select(i => i.Path));
    }

    // The scan counts files by name, so a broken one and an upper-case marker claim their page too.
    [Test]
    [Arguments("pages/new.de.md", "---\ntitle: [\n---\n")]
    [Arguments("pages/new.DE.md", "text\n")]
    [Arguments("DE/pages/new.md", "text\n")]
    public async Task Save_RejectsAPageAnotherFileAlreadyClaims(string existing, string content, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var fixture = Site();
        fixture.Write(existing, content);
        _ = await Assert.That(fixture.Store.Rebuild()).IsTrue();
        var item = new ContentItem
        {
            Id = ContentId.New(),
            Collection = "pages",
            Path = new ContentPath("de/pages/new.md"),
            Title = "Neu",
        };

        _ = await Assert
            .That(async () => await fixture.Store.SaveAsync(item, null, ct))
            .Throws<ContentConflictException>();

        _ = await Assert.That(File.Exists(Path.Combine(fixture.Root, item.Path.Value))).IsFalse();
    }

    [Test]
    public async Task SingleLanguageSite_HasNoLanguageOnItems(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var fixture = new FlatFileFixture();
        fixture.Write("docs/a.de.md", Doc("A"));

        var item = await fixture.Store.GetAsync(new ContentPath("docs/a.de.md"), ct);

        _ = await Assert.That(item!.Language).IsNull();
    }
}
