namespace NetEvolve.ForgeCMS.Tests.Unit.FlatFile.Configuration;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.FlatFile.Configuration;

public class SiteConfigurationLoaderTests
{
    private const string Valid = """
        site:
          title: Example Site
          baseUrl: https://example.org
        collections:
          - name: pages
            folder: pages
            urlPattern: /{path}
            sort: order
            defaultSlot: PageLayout
          - name: posts
            folder: posts
            urlPattern: /posts/{slug}
            sort: date desc
            defaultSlot: PostLayout
            listed: [header, sidebar]
            pageSize: 10
        analytics:
          enabled: true
          ids: [a, b]
        """;

    private sealed class ErrorCounter : ILogger<SiteConfigurationLoader>
    {
        public int Errors;

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter
        )
        {
            if (logLevel == LogLevel.Error)
            {
                Errors++;
            }
        }
    }

    private static string Root(string? yaml)
    {
        var dir = Directory.CreateTempSubdirectory("forgecms-test").FullName;
        if (yaml is not null)
        {
            File.WriteAllText(Path.Combine(dir, "forgecms.yaml"), yaml);
        }

        return dir;
    }

    private static SiteConfigurationLoader Loader(string? yaml, ILogger<SiteConfigurationLoader>? logger = null) =>
        new(Root(yaml), logger ?? NullLogger<SiteConfigurationLoader>.Instance);

    [Test]
    public async Task Load_ConceptExample_MatchesSnapshot()
    {
        var loader = Loader(Valid);
        loader.Load();

        _ = await Verify(loader.Current);
    }

    [Test]
    public async Task Load_MinimalFile_HasNoCollections()
    {
        var loader = Loader("site:\n  title: T\n  baseUrl: https://example.org\n");
        loader.Load();

        _ = await Assert.That(loader.Current.Collections).IsEmpty();
    }

    [Test]
    [Arguments("order", ContentSortField.Order, SortDirection.Ascending)]
    [Arguments("TITLE", ContentSortField.Title, SortDirection.Ascending)]
    [Arguments("Date DESC", ContentSortField.Date, SortDirection.Descending)]
    [Arguments("date asc", ContentSortField.Date, SortDirection.Ascending)]
    public async Task Load_Sort_IsParsed(string sort, ContentSortField field, SortDirection direction)
    {
        var loader = Loader(Collection($"sort: {sort}"));
        loader.Load();

        _ = await Assert.That(loader.Current.Collections[0].Sort).IsEqualTo(new ContentSort(field, direction));
    }

    [Test]
    public async Task Load_NoLanguage_DefaultsToEn()
    {
        var loader = Loader(Site);
        loader.Load();

        _ = await Assert.That(loader.Current.Language).IsEqualTo("en");
    }

    [Test]
    [Arguments("listed: none", ListingPlaces.None)]
    [Arguments("listed: NONE", ListingPlaces.None)]
    [Arguments("listed: [none]", ListingPlaces.None)]
    [Arguments("pageSize: 5", ListingPlaces.None)]
    [Arguments("listed: header", ListingPlaces.Header)]
    [Arguments("listed: Footer", ListingPlaces.Footer)]
    [Arguments("listed: SIDEBAR", ListingPlaces.Sidebar)]
    [Arguments("listed: [header, footer]", ListingPlaces.Header | ListingPlaces.Footer)]
    [Arguments(
        "listed: [Sidebar, header, FOOTER]",
        ListingPlaces.Header | ListingPlaces.Footer | ListingPlaces.Sidebar
    )]
    [Arguments("listed: [header, HEADER, header]", ListingPlaces.Header)]
    [Arguments("listed:\n  - footer\n  - sidebar", ListingPlaces.Footer | ListingPlaces.Sidebar)]
    public async Task Load_Listed_IsParsed(string yaml, ListingPlaces expected)
    {
        ArgumentNullException.ThrowIfNull(yaml);
        var loader = Loader(Collection(yaml));
        loader.Load();

        _ = await Assert.That(loader.Current.Collections[0].Listed).IsEqualTo(expected);
    }

    [Test]
    [Arguments("true")]
    [Arguments("false")]
    [Arguments("yes")]
    [Arguments("no")]
    public async Task Load_ListedFormerBoolean_ErrorPointsToNewValues(string value)
    {
        var loader = Loader(Collection("listed: " + value));

        var ex = await Assert.That(loader.Load).Throws<SiteConfigurationException>();

        _ = await Assert.That(ex!.Message).Contains("header").And.Contains("sidebar");
    }

    [Test]
    [Arguments("", 20)]
    [Arguments("pageSize: 1", 1)]
    [Arguments("pageSize: 100", 100)]
    public async Task Load_PageSize_IsParsedOrDefaulted(string yaml, int expected)
    {
        ArgumentNullException.ThrowIfNull(yaml);
        var loader = Loader(Collection(yaml));
        loader.Load();

        _ = await Assert.That(loader.Current.Collections[0].PageSize).IsEqualTo(expected);
    }

    [Test]
    [Arguments("0")]
    [Arguments("101")]
    [Arguments("-1")]
    [Arguments("many")]
    public async Task Load_PageSizeInvalid_ErrorNamesRange(string value)
    {
        var loader = Loader(Collection("pageSize: " + value));

        var ex = await Assert.That(loader.Load).Throws<SiteConfigurationException>();

        _ = await Assert.That(ex!.Message).Contains("1 to 100");
    }

    [Test]
    public async Task Load_Language_IsRead()
    {
        var loader = Loader(Site + "  language: de-AT\n");
        loader.Load();

        _ = await Assert.That(loader.Current.Language).IsEqualTo("de-AT");
    }

    [Test]
    public async Task Load_PagingOmitted_UsesDefaults()
    {
        var loader = Loader(Collection("listed: header"));
        loader.Load();

        _ = await Assert.That(loader.Current.Collections[0].PagingStyle).IsEqualTo(PagingStyle.Path);
        _ = await Assert.That(loader.Current.Collections[0].PagingSegment).IsEqualTo("page");
    }

    [Test]
    [Arguments("path", PagingStyle.Path)]
    [Arguments("QUERY", PagingStyle.Query)]
    [Arguments("Query", PagingStyle.Query)]
    public async Task Load_Paging_IsParsed(string value, PagingStyle style)
    {
        var loader = Loader(Collection($"paging: {value}"));
        loader.Load();

        _ = await Assert.That(loader.Current.Collections[0].PagingStyle).IsEqualTo(style);
    }

    [Test]
    public async Task Load_PagingSegment_IsParsed()
    {
        var loader = Loader(Collection("paging: Path\npagingSegment: seite"));
        loader.Load();

        _ = await Assert.That(loader.Current.Collections[0].PagingSegment).IsEqualTo("seite");
    }

    [Test]
    public async Task Load_PagingSegmentWithoutPaging_IsParsed()
    {
        var loader = Loader(Collection("pagingSegment: seite"));
        loader.Load();

        _ = await Assert.That(loader.Current.Collections[0].PagingSegment).IsEqualTo("seite");
    }

    [Test]
    public async Task Load_UnknownSection_IsPreserved()
    {
        var loader = Loader(Valid);
        loader.Load();

        var sections = loader.Current.Sections;
        _ = await Assert.That(sections.ContainsKey("analytics")).IsTrue();
        _ = await Assert.That(sections.ContainsKey("site")).IsFalse();
    }

    private const string Site = "site:\n  title: T\n  baseUrl: https://example.org\n";

    private static string Collection(string extra) =>
        Site
        + "collections:\n  - name: c\n    folder: f\n    urlPattern: /{slug}\n    defaultSlot: S\n"
        + string.Join('\n', extra.Split('\n').Select(l => "    " + l))
        + "\n";

    public static IEnumerable<Func<(string Yaml, int Line)>> Invalid()
    {
        yield return () => ("title: x\n", 1); // site missing
        yield return () => ("- a\n- b\n", 1); // root not a mapping
        yield return () => ("site: [a]\n", 1);
        yield return () => ("site:\n  baseUrl: https://example.org\n", 2); // title missing
        yield return () => ("site:\n  title: T\n", 2); // baseUrl missing
        yield return () => ("site:\n  title: T\n  baseUrl: not a url\n", 3);
        yield return () => ("site:\n  title: T\n  baseUrl: https://example.org\n  extra: 1\n", 4); // unknown key
        yield return () => (Site + "  language: en_US\n", 4);
        yield return () => (Site + "  language: ''\n", 4);
        yield return () => (Site + "  language: '\"><script>'\n", 4);
        yield return () => (Site + "  language: [de]\n", 4);
        yield return () => ("site:\n  title: T\n  title: U\n  baseUrl: https://example.org\n", 3); // duplicate key
        yield return () => ("site:\n  title: [a]\n  baseUrl: https://example.org\n", 2); // not scalar
        yield return () => ("site:\n  title: ' '\n  baseUrl: https://example.org\n", 2); // blank title
        yield return () => (Site + "collections: x\n", 4);
        yield return () => (Site + "collections:\n  - x\n", 5);
        yield return () => (Collection("extra: 1"), 9); // unknown collection key
        yield return () => (Collection("sort: date sideways"), 9);
        yield return () => (Collection("sort: color"), 9);
        yield return () => (Collection("sort: date desc now"), 9);
        yield return () => (Collection("sort: ''"), 9);
        yield return () => (Collection("sort: 7"), 9);
        yield return () => (Collection("listed: maybe"), 9);
        yield return () => (Collection("listed: true"), 9);
        yield return () => (Collection("listed: false"), 9);
        yield return () => (Collection("listed: yes"), 9);
        yield return () => (Collection("listed: no"), 9);
        yield return () => (Collection("listed: [header, true]"), 9);
        yield return () => (Collection("listed: ''"), 9);
        yield return () => (Collection("listed: []"), 9);
        yield return () => (Collection("listed: [none, footer]"), 9);
        yield return () => (Collection("listed: [header, none]"), 9);
        yield return () => (Collection("listed: [[header]]"), 9);
        yield return () => (Collection("listed: [header, {a: b}]"), 9);
        yield return () => (Collection("listed: {a: b}"), 9);
        yield return () => (Collection("listed: [~]"), 9);
        yield return () => (Collection("paging: sideways"), 9);
        yield return () => (Collection("paging: '1'"), 9);
        yield return () => (Collection("paging: ''"), 9);
        yield return () => (Collection("paging: [a]"), 9);
        yield return () => (Collection("pagingSegment: a/b"), 5);
        yield return () => (Collection("pagingSegment: ''"), 5);
        yield return () => (Collection("pagingSegment: 'a b'"), 5);
        yield return () => (Collection("pagingSegment: .."), 5);
        yield return () => (Collection("pagingSegment: [a]"), 9);
        yield return () => (Collection("paging: query\npagingSegment: seite"), 10); // no effect
        yield return () => (Collection("pageSize: many"), 9);
        yield return () => (Collection("pageSize: 0"), 9);
        yield return () => (Collection("pageSize: 101"), 9);
        yield return () => (Collection("pageSize: -1"), 9);
        yield return () => (Collection("pageSize: 1.5"), 9);
        yield return () => (Site + "collections:\n  - name: c\n    folder: f\n    defaultSlot: S\n", 5); // pattern missing
        yield return () =>
            (Site + "collections:\n  - name: c\n    folder: f\n    urlPattern: /a\n    defaultSlot: S\n", 7);
        yield return () =>
            (Site + "collections:\n  - name: c\n    folder: ../f\n    urlPattern: /{slug}\n    defaultSlot: S\n", 5);
        yield return () =>
            (
                Site
                    + "collections:\n  - name: c\n    folder: a\n    urlPattern: /{slug}\n    defaultSlot: S\n"
                    + "  - name: c\n    folder: b\n    urlPattern: /{slug}\n    defaultSlot: S\n",
                9
            ); // duplicate name
        yield return () =>
            (
                Site
                    + "collections:\n  - name: a\n    folder: f\n    urlPattern: /{slug}\n    defaultSlot: S\n"
                    + "  - name: b\n    folder: f\n    urlPattern: /{slug}\n    defaultSlot: S\n",
                9
            ); // duplicate folder
        yield return () => ("site: [\n", 2); // yaml syntax
    }

    [Test]
    [MethodDataSource(nameof(Invalid))]
    public async Task Load_Invalid_ThrowsWithFileAndLine(string yaml, int line)
    {
        var loader = Loader(yaml);

        var ex = await Assert.That(loader.Load).Throws<SiteConfigurationException>();

        _ = await Assert.That(ex!.FilePath).EndsWith("forgecms.yaml");
        _ = await Assert.That(ex.Line).IsEqualTo(line);
        _ = await Assert.That(ex.Message).Contains($"forgecms.yaml({ex.Line},{ex.Column})");
    }

    [Test]
    public async Task Load_EmptyFile_Throws() =>
        _ = await Assert.That(Loader("").Load).Throws<SiteConfigurationException>();

    [Test]
    public async Task Load_MissingFile_Throws() =>
        _ = await Assert.That(Loader(null).Load).Throws<SiteConfigurationException>();

    [Test]
    public async Task Current_BeforeLoad_Throws() =>
        _ = await Assert.That(() => Loader(Valid).Current).Throws<InvalidOperationException>();

    [Test]
    public async Task Reload_Invalid_KeepsLastValidAndLogsError(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var logger = new ErrorCounter();
        var root = Root(Valid);
        var loader = new SiteConfigurationLoader(root, logger);
        loader.Load();
        var before = loader.Current;

        await File.WriteAllTextAsync(Path.Combine(root, "forgecms.yaml"), "site: [\n", cancellationToken);
        var applied = loader.Reload();

        _ = await Assert.That(applied).IsFalse();
        _ = await Assert.That(loader.Current).IsSameReferenceAs(before);
        _ = await Assert.That(logger.Errors).IsEqualTo(1);
    }

    [Test]
    public async Task Reload_Valid_ReplacesCurrent(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var root = Root(Valid);
        var loader = new SiteConfigurationLoader(root, NullLogger<SiteConfigurationLoader>.Instance);
        loader.Load();

        await File.WriteAllTextAsync(
            Path.Combine(root, "forgecms.yaml"),
            Site.Replace("title: T", "title: Changed", StringComparison.Ordinal),
            cancellationToken
        );

        _ = await Assert.That(loader.Reload()).IsTrue();
        _ = await Assert.That(loader.Current.Title).IsEqualTo("Changed");
    }

    [Test]
    public async Task Constructor_InvalidArguments_Throws()
    {
        _ = await Assert
            .That(() => new SiteConfigurationLoader(" ", NullLogger<SiteConfigurationLoader>.Instance))
            .Throws<ArgumentException>();
        _ = await Assert.That(() => new SiteConfigurationLoader("x", null!)).Throws<ArgumentNullException>();
    }

    [Test]
    public async Task Exception_StandardConstructors_Work()
    {
        var inner = new InvalidOperationException();
        _ = await Assert.That(new SiteConfigurationException().Message).IsNotEmpty();
        _ = await Assert.That(new SiteConfigurationException("m").Message).Contains("m");
        _ = await Assert.That(new SiteConfigurationException("m", inner).InnerException).IsSameReferenceAs(inner);
    }
}
