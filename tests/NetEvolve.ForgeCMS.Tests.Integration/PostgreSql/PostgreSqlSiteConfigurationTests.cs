namespace NetEvolve.ForgeCMS.Tests.Integration.PostgreSql;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using NetEvolve.ForgeCMS;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Routing;
using NetEvolve.ForgeCMS.FlatFile.Configuration;
using NetEvolve.ForgeCMS.PostgreSql.Configuration;
using NetEvolve.ForgeCMS.PostgreSql.Content;
using NetEvolve.ForgeCMS.Tests.Integration.Audit;
using NetEvolve.ForgeCMS.Theme.Standard;
using NetEvolve.ForgeCMS.Theming;
using Npgsql;

/// <summary>The PostgreSQL site configuration provider and the item languages derived from it.</summary>
[NotInParallel("postgres")]
[Timeout(300_000)]
[ClassDataSource<PostgreSqlFixture>(Shared = SharedType.PerTestSession)]
public sealed class PostgreSqlSiteConfigurationTests(PostgreSqlFixture postgres)
{
    [Test]
    public async Task AddPostgreSqlSiteConfiguration_LoadsTheRowWhenTheHostStarts(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await Provider().SaveAsync(Full("Loaded at start"), cancellationToken);
        var builder = Host.CreateApplicationBuilder();
        _ = builder.Services.AddSingleton(postgres.Content);
        _ = builder
            .Services.AddForgeCms()
            .UseTempAuditDirectory()
            .AddPostgreSqlContentStore()
            .AddPostgreSqlSiteConfiguration()
            .AddForgeCmsTheme<DefaultTheme>();
        using var host = builder.Build();

        await host.StartAsync(cancellationToken);

        _ = await Assert
            .That(host.Services.GetRequiredService<ISiteConfigurationProvider>().Current.Title)
            .IsEqualTo("Loaded at start");
        await host.StopAsync(cancellationToken);
    }

    [Test]
    public async Task RoundTrip_OfAFullConfiguration_KeepsEveryValue(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var expected = Full("Round trip");
        var writer = Provider();
        await writer.SaveAsync(expected, cancellationToken);

        var reader = Provider();
        await reader.LoadAsync(cancellationToken);
        var actual = reader.Current;

        _ = await Assert.That(actual.Title).IsEqualTo(expected.Title);
        _ = await Assert.That(actual.BaseUrl).IsEqualTo(expected.BaseUrl);
        _ = await Assert.That(actual.Language).IsEqualTo("de");
        _ = await Assert.That(actual.MissingTranslation).IsEqualTo(MissingTranslationMode.NotFound);
        _ = await Assert.That(actual.ReviewRequired).IsTrue();
        _ = await Assert.That(actual.Languages).IsEquivalentTo(expected.Languages);
        _ = await Assert.That(actual.Collections.Count).IsEqualTo(2);
        for (var i = 0; i < 2; i++)
        {
            var a = actual.Collections[i];
            var e = expected.Collections[i];
            _ = await Assert.That(a.Name).IsEqualTo(e.Name);
            _ = await Assert.That(a.Folder).IsEqualTo(e.Folder);
            _ = await Assert.That(a.UrlPattern).IsEqualTo(e.UrlPattern);
            _ = await Assert.That(a.Sort).IsEqualTo(e.Sort);
            _ = await Assert.That(a.DefaultSlot).IsEqualTo(e.DefaultSlot);
            _ = await Assert.That(a.Listed).IsEqualTo(e.Listed);
            _ = await Assert.That(a.PageSize).IsEqualTo(e.PageSize);
            _ = await Assert.That(a.PagingStyle).IsEqualTo(e.PagingStyle);
            _ = await Assert.That(a.PagingSegment).IsEqualTo(e.PagingSegment);
        }

        var banner = actual.ConsentBanner!;
        _ = await Assert.That(banner.Title).IsEqualTo("Cookies");
        _ = await Assert.That(banner.ValidityMonths).IsEqualTo(3);
        _ = await Assert.That(banner.TextVersion).IsEqualTo("7");
        _ = await Assert.That(banner.Translations["en"].Title).IsEqualTo("Cookies (en)");
        _ = await Assert.That(actual.Sections["theme"]).IsEqualTo("dark");
        _ = await Assert.That(((List<object?>)actual.Sections["menu"]!)[1]).IsEqualTo("about");
        _ = await Assert.That(((Dictionary<string, object?>)actual.Sections["social"]!)["handle"]).IsEqualTo("forge");
    }

    [Test]
    public async Task Reload_AfterTheRowChanged_PicksUpTheNewConfiguration(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var provider = Provider();
        await provider.SaveAsync(Simple("Before"), cancellationToken);
        await provider.LoadAsync(cancellationToken);

        // Another process writes the row; the snapshot stays until the explicit reload.
        await Provider().SaveAsync(Simple("After"), cancellationToken);
        _ = await Assert.That(provider.Current.Title).IsEqualTo("Before");

        _ = await Assert.That(await provider.ReloadAsync(cancellationToken)).IsTrue();
        _ = await Assert.That(provider.Current.Title).IsEqualTo("After");
    }

    [Test]
    public async Task Current_BeforeLoad_Throws(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var provider = Provider();

        _ = await Assert.That(() => provider.Current).Throws<InvalidOperationException>();
    }

    [Test]
    public async Task Load_WithoutARow_Throws(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await DeleteRowAsync(cancellationToken);

        _ = await Assert
            .That(async () => await Provider().LoadAsync(cancellationToken))
            .Throws<PostgreSqlSiteConfigurationException>();
    }

    [Test]
    [MethodDataSource(nameof(InvalidCases))]
    public async Task InvalidRow_FailsLikeInvalidYaml(string json, string yaml, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        // The YAML loader rejects the same configuration ...
        var root = Directory.CreateTempSubdirectory().FullName;
        try
        {
            await File.WriteAllTextAsync(Path.Combine(root, "forgecms.yaml"), yaml, cancellationToken);
            var loader = new SiteConfigurationLoader(root, NullLogger<SiteConfigurationLoader>.Instance);
            _ = await Assert.That(() => loader.Load()).Throws<SiteConfigurationException>();
        }
        finally
        {
            Directory.Delete(root, true);
        }

        // ... and so does the provider: startup throws, a reload keeps the last valid configuration.
        var provider = Provider();
        await provider.SaveAsync(Simple("Last valid"), cancellationToken);
        await provider.LoadAsync(cancellationToken);
        await WriteRawAsync(json, cancellationToken);

        _ = await Assert
            .That(async () => await Provider().LoadAsync(cancellationToken))
            .Throws<PostgreSqlSiteConfigurationException>();
        _ = await Assert.That(await provider.ReloadAsync(cancellationToken)).IsFalse();
        _ = await Assert.That(provider.Current.Title).IsEqualTo("Last valid");
    }

    [Test]
    [Arguments("\"collections\":[null]")]
    [Arguments("\"languages\":[null]")]
    [Arguments(
        "\"consent\":{\"title\":\"C\",\"text\":\"C\",\"acceptLabel\":\"Y\",\"declineLabel\":\"N\",\"settingsLabel\":\"S\",\"translations\":{\"de\":null}}"
    )]
    public async Task InvalidRow_WithANullEntry_KeepsTheLastValidConfiguration(
        string property,
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        var provider = Provider();
        await provider.SaveAsync(Simple("Last valid"), cancellationToken);
        await provider.LoadAsync(cancellationToken);
        await WriteRawAsync(
            "{\"title\":\"T\",\"baseUrl\":\"https://example.org/\"," + property + "}",
            cancellationToken
        );

        _ = await Assert
            .That(async () => await Provider().LoadAsync(cancellationToken))
            .Throws<PostgreSqlSiteConfigurationException>();
        _ = await Assert.That(await provider.ReloadAsync(cancellationToken)).IsFalse();
        _ = await Assert.That(provider.Current.Title).IsEqualTo("Last valid");
    }

    [Test]
    [Arguments("\"baseUrl\":\"zzvalue\"", "zzvalue", "'baseUrl'")]
    [Arguments("\"language\":\"zz_value\"", "zz_value", "'language'")]
    [Arguments("\"languages\":[{\"code\":\"en\"},{\"code\":\"qzx\"}]", "qzx", "'languages[1]'")]
    [Arguments(
        "\"collections\":[{\"name\":\"a\",\"folder\":\"a\",\"urlPattern\":\"zzvalue\"}]",
        "zzvalue",
        "'urlPattern'"
    )]
    [Arguments(
        "\"collections\":[{\"name\":\"a\",\"folder\":\"zzvalue\",\"urlPattern\":\"/a/{path}\",\"defaultSlot\":\"i\"},{\"name\":\"b\",\"folder\":\"zzvalue\",\"urlPattern\":\"/b/{path}\",\"defaultSlot\":\"i\"}]",
        "zzvalue",
        "'collections[1].folder'"
    )]
    [Arguments(
        "\"collections\":[{\"name\":\"zzvalue\",\"folder\":\"a\",\"urlPattern\":\"/a/{path}\",\"defaultSlot\":\"i\"},{\"name\":\"zzvalue\",\"folder\":\"b\",\"urlPattern\":\"/b/{path}\",\"defaultSlot\":\"i\"}]",
        "zzvalue",
        "'collections'"
    )]
    [Arguments(
        "\"collections\":[{\"name\":\"a\",\"folder\":\"a\",\"urlPattern\":\"/a/{path}\",\"defaultSlot\":\"i\",\"pageSize\":987654}]",
        "987654",
        "'pageSize'"
    )]
    [Arguments("\"collections\":[{\"paging\":\"zzvalue\"}]", "zzvalue", "'$.collections[0].paging'")]
    [Arguments("\"zzvalue\":1", "zzvalue", "not valid JSON")]
    [Arguments("\"sections\":[\"zzvalue\"]", "zzvalue", "'$.sections'")]
    public async Task InvalidRow_NeverPutsTheStoredValueInTheLog(
        string property,
        string value,
        string field,
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(property);
        var logger = new ListLogger();
        var reserved = new ReservedPrefixSet(["/qzx"]);
        var provider = new PostgreSqlSiteConfigurationProvider(postgres.Content, logger, reserved);
        await provider.SaveAsync(Simple("Last valid"), cancellationToken);
        await provider.LoadAsync(cancellationToken);
        var baseUrl = property.StartsWith("\"baseUrl\"", StringComparison.Ordinal)
            ? string.Empty
            : "\"baseUrl\":\"https://example.org/\",";
        await WriteRawAsync("{\"title\":\"T\"," + baseUrl + property + "}", cancellationToken);

        _ = await Assert.That(await provider.ReloadAsync(cancellationToken)).IsFalse();
        var entry = logger.Entries.Single();
        _ = await Assert.That(entry).Contains(field);
        _ = await Assert.That(entry).DoesNotContain(value);

        // The startup path: the host logs the whole exception.
        var thrown = await Assert
            .That(async () =>
                await new PostgreSqlSiteConfigurationProvider(postgres.Content, null, reserved).LoadAsync(
                    cancellationToken
                )
            )
            .Throws<PostgreSqlSiteConfigurationException>();
        _ = await Assert.That(thrown!.ToString()).DoesNotContain(value);
    }

    [Test]
    public async Task InvalidRow_NotJson_Throws(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await WriteRawAsync("[1, 2]", cancellationToken);

        _ = await Assert
            .That(async () => await Provider().LoadAsync(cancellationToken))
            .Throws<PostgreSqlSiteConfigurationException>();
    }

    public static IEnumerable<Func<(string Json, string Yaml)>> InvalidCases()
    {
        const string site = "\"title\":\"T\",\"baseUrl\":\"https://example.org/\"";
        const string yamlSite = "site:\n  title: T\n  baseUrl: https://example.org/\n";
        yield return () => ("{\"title\":\"T\",\"baseUrl\":\"/relative\"}", "site:\n  title: T\n  baseUrl: /relative\n");
        yield return () =>
            (
                "{\"title\":\" \",\"baseUrl\":\"https://example.org/\"}",
                "site:\n  title: ' '\n  baseUrl: https://example.org/\n"
            );
        yield return () =>
            (
                "{" + site + ",\"collections\":[" + Collection("a", "x") + "," + Collection("a", "y") + "]}",
                yamlSite + "collections:\n" + YamlCollection("a", "x") + YamlCollection("a", "y")
            );
        yield return () =>
            (
                "{" + site + ",\"collections\":[" + Collection("a", "x") + "," + Collection("b", "x") + "]}",
                yamlSite + "collections:\n" + YamlCollection("a", "x") + YamlCollection("b", "x")
            );
        yield return () =>
            (
                "{" + site + ",\"language\":\"de\",\"languages\":[{\"code\":\"en\"}]}",
                yamlSite.Replace("  baseUrl", "  language: de\n  languages: [en]\n  baseUrl", StringComparison.Ordinal)
            );
        yield return () =>
            (
                "{"
                    + site
                    + ",\"language\":\"de\",\"languages\":[{\"code\":\"de\"}],\"missingTranslation\":\"NotFound\"}",
                yamlSite.Replace(
                    "  baseUrl",
                    "  language: de\n  languages: [de]\n  missingTranslation: notFound\n  baseUrl",
                    StringComparison.Ordinal
                )
            );
        yield return () =>
            (
                "{"
                    + site
                    + ",\"language\":\"de\",\"languages\":[{\"code\":\"de\"},{\"code\":\"en\"}],\"collections\":["
                    + Collection("a", "en/x")
                    + "]}",
                yamlSite.Replace(
                    "  baseUrl",
                    "  language: de\n  languages: [de, en]\n  baseUrl",
                    StringComparison.Ordinal
                )
                    + "collections:\n"
                    + YamlCollection("a", "en/x")
            );
        yield return () =>
            (
                "{"
                    + site
                    + ",\"collections\":[{\"name\":\"a\",\"folder\":\"x\",\"urlPattern\":\"/a/{path}\",\"defaultSlot\":\"index\",\"paging\":\"query\",\"pagingSegment\":\"seite\"}]}",
                yamlSite + "collections:\n" + YamlCollection("a", "x") + "    paging: query\n    pagingSegment: seite\n"
            );
    }

    [Test]
    public async Task Language_IsDerivedFromTheFolderAndTheSuffix(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var configuration = new SiteConfiguration(
            "T",
            new Uri("https://example.org/"),
            [new CollectionDefinition("docs", "docs", new UrlPattern("/docs/{path}"), null, "index")],
            null,
            "de",
            [new SiteLanguage("de"), new SiteLanguage("en")],
            MissingTranslationMode.Fallback
        );
        var provider = Provider();
        await provider.SaveAsync(configuration, cancellationToken);
        await provider.LoadAsync(cancellationToken);
        await Truncate("content_item", cancellationToken);
        var store = new PostgreSqlContentStore(postgres.Content, null, provider);
        var expected = new Dictionary<string, string?>
        {
            ["docs/a.md"] = "de",
            ["docs/a.en.md"] = "en",
            ["en/docs/b.md"] = "en",
            ["de/docs/c.md"] = "de",
            ["docs/d.fr.md"] = "de",
        };

        foreach (var (path, language) in expected)
        {
            var saved = await store.SaveAsync(Item(path), null, cancellationToken);
            var read = await store.GetAsync(new ContentPath(path), cancellationToken);

            _ = await Assert.That(saved.Language).IsEqualTo(language);
            _ = await Assert.That(read!.Language).IsEqualTo(language);
        }

        var query = await store.QueryAsync(new ContentQuery("docs", 50), cancellationToken);
        _ = await Assert.That(query.Items.Count(i => i.Language == "en")).IsEqualTo(2);
    }

    [Test]
    public async Task Language_WithASingleLanguageSiteOrNoProvider_IsNull(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var provider = Provider();
        await provider.SaveAsync(Simple("Single"), cancellationToken);
        await provider.LoadAsync(cancellationToken);
        await Truncate("content_item", cancellationToken);

        var single = await new PostgreSqlContentStore(postgres.Content, null, provider).SaveAsync(
            Item("docs/a.en.md"),
            null,
            cancellationToken
        );
        var none = await new PostgreSqlContentStore(postgres.Content).GetAsync(
            new ContentPath("docs/a.en.md"),
            cancellationToken
        );

        _ = await Assert.That(single.Language).IsNull();
        _ = await Assert.That(none!.Language).IsNull();
    }

    // Message and exception, as a log sink renders them.
    private sealed class ListLogger : ILogger<PostgreSqlSiteConfigurationProvider>
    {
        public List<string> Entries { get; } = [];

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter
        ) => Entries.Add(formatter(state, exception) + Environment.NewLine + exception);
    }

    private PostgreSqlSiteConfigurationProvider Provider() => new(postgres.Content);

    private static ContentItem Item(string path) =>
        new()
        {
            Id = new ContentId(Guid.NewGuid()),
            Collection = "docs",
            Path = new ContentPath(path),
            Title = path,
            Body = string.Empty,
        };

    private static SiteConfiguration Simple(string title) => new(title, new Uri("https://example.org/"), []);

    private static SiteConfiguration Full(string title)
    {
        var banner = new ConsentBannerConfiguration("Cookies", "We use cookies.", "Yes", "No", "Settings", "7", 3)
        {
            Translations = new Dictionary<string, ConsentBannerConfiguration>
            {
                ["en"] = new("Cookies (en)", "We use cookies (en).", "Yes", "No", "Settings", "7", 3),
            },
        };
        var sections = new Dictionary<string, object?>
        {
            ["theme"] = "dark",
            ["menu"] = new List<object?> { "home", "about" },
            ["social"] = new Dictionary<string, object?> { ["handle"] = "forge" },
        };
        return new SiteConfiguration(
            title,
            new Uri("https://example.org/base/"),
            [
                new CollectionDefinition(
                    "blog",
                    "blog",
                    new UrlPattern("/blog/{slug}"),
                    new ContentSort(ContentSortField.Date, SortDirection.Descending),
                    "index",
                    ListingPlaces.Header | ListingPlaces.Footer,
                    10,
                    PagingStyle.Query
                ),
                new CollectionDefinition(
                    "docs",
                    "docs/guides",
                    new UrlPattern("/docs/{path}"),
                    null,
                    "readme",
                    ListingPlaces.None,
                    50,
                    PagingStyle.Path,
                    "seite"
                ),
            ],
            sections,
            "de",
            [new SiteLanguage("de", "Deutsch"), new SiteLanguage("en-US", "English")],
            MissingTranslationMode.NotFound,
            true,
            banner
        );
    }

    private static string Collection(string name, string folder) =>
        $"{{\"name\":\"{name}\",\"folder\":\"{folder}\",\"urlPattern\":\"/{name}/{{path}}\",\"defaultSlot\":\"index\"}}";

    private static string YamlCollection(string name, string folder) =>
        $"  - name: {name}\n    folder: {folder}\n    urlPattern: /{name}/{{path}}\n    defaultSlot: index\n";

    private async Task WriteRawAsync(string json, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await using var command = postgres.Content.CreateCommand(
            "INSERT INTO site_settings (id, settings) VALUES (1, @json) ON CONFLICT (id) DO UPDATE SET settings = @json"
        );
        _ = command.Parameters.Add(new NpgsqlParameter("json", NpgsqlTypes.NpgsqlDbType.Jsonb) { Value = json });
        _ = await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private Task DeleteRowAsync(CancellationToken cancellationToken) => Truncate("site_settings", cancellationToken);

    private async Task Truncate(string table, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await using var command = postgres.Content.CreateCommand($"TRUNCATE {table}");
        _ = await command.ExecuteNonQueryAsync(cancellationToken);
    }
}
