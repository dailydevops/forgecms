namespace NetEvolve.ForgeCMS.Tests.Integration.PostgreSql;

using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.PostgreSql.Content;
using NetEvolve.ForgeCMS.Tests.Contracts.Content;
using NetEvolve.ForgeCMS.Tests.Integration.Routing;
using Npgsql;

/// <summary>Runs the <see cref="IContentStore"/> contract against <see cref="PostgreSqlContentStore"/> on a PostgreSQL container.</summary>
[InheritsTests]
[NotInParallel("postgres")]
[Timeout(300_000)]
[ClassDataSource<PostgreSqlFixture>(Shared = SharedType.PerTestSession)]
public sealed class PostgreSqlContentStoreTests(PostgreSqlFixture postgres) : ContentStoreContractTests
{
    private FixedConfiguration? _configuration;

    /// <inheritdoc/>
    protected override async ValueTask PrepareCollectionsAsync(IReadOnlyList<string> collections)
    {
        await using var command = postgres.Content.CreateCommand("TRUNCATE content_item");
        _ = await command.ExecuteNonQueryAsync().ConfigureAwait(false);
        _configuration = new FixedConfiguration(
            new SiteConfiguration(
                "Contract",
                new Uri("https://example.org"),
                [
                    .. collections.Select(c => new CollectionDefinition(
                        c,
                        c == "manual" ? ManualFolder : c,
                        new UrlPattern("/{path}"),
                        null,
                        "PageLayout"
                    )),
                ],
                null,
                "en",
                [new SiteLanguage("en"), new SiteLanguage("de")],
                MissingTranslationMode.Fallback
            )
        );
    }

    /// <inheritdoc/>
    protected override IContentStore CreateStore() =>
        new PostgreSqlContentStore(
            postgres.Content,
            new PostgreSqlContentOptions { SlugCollections = ["blog"] },
            _configuration
        );

    /// <summary>A file whose language folder and suffix disagree is ignored, so no folder lists it.</summary>
    [Test]
    public async Task Query_Folder_SkipsFilesWithContradictingLanguages(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        // The store rejects such a path; rows written before that (no language list, direct SQL) still exist.
        var store = CreateStore();
        _ = await new PostgreSqlContentStore(postgres.Content).SaveAsync(
            new()
            {
                Id = ContentId.New(),
                Collection = "docs",
                Path = new ContentPath("de/docs/a.en.md"),
                Title = "A",
                Body = string.Empty,
            },
            null,
            cancellationToken
        );

        var listed = await store.QueryAsync(
            new ContentQuery("docs", 10, Folder: new ContentPath("docs")),
            cancellationToken
        );

        _ = await Assert.That(listed.TotalCount).IsEqualTo(0);
    }

    /// <summary>A slug collection with a nested folder lists its pages under that folder, and under no other one.</summary>
    [Test]
    public async Task Query_FolderOfNestedSlugCollection_ListsItsPages(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        await PrepareCollectionsAsync([]);
        var configuration = new FixedConfiguration(
            new SiteConfiguration(
                "Contract",
                new Uri("https://example.org"),
                [new CollectionDefinition("posts", "content/blog", new UrlPattern("/blog/{slug}"), null, "PageLayout")],
                null,
                "en",
                [new SiteLanguage("en"), new SiteLanguage("de")],
                MissingTranslationMode.Fallback
            )
        );
        var store = new PostgreSqlContentStore(
            postgres.Content,
            new PostgreSqlContentOptions { SlugCollections = ["posts"] },
            configuration
        );
        foreach (var path in new[] { "content/blog/a.md", "content/blog/2027/b.md", "de/content/blog/c.md" })
        {
            _ = await store.SaveAsync(
                new()
                {
                    Id = ContentId.New(),
                    Collection = "posts",
                    Path = new ContentPath(path),
                    Title = path,
                    Body = string.Empty,
                },
                null,
                cancellationToken
            );
        }

        var root = await store.QueryAsync(
            new ContentQuery("posts", 10, Folder: new ContentPath("content/blog")),
            cancellationToken
        );
        var parent = await store.QueryAsync(
            new ContentQuery("posts", 10, Folder: new ContentPath("content")),
            cancellationToken
        );
        var sub = await store.QueryAsync(
            new ContentQuery("posts", 10, Folder: new ContentPath("content/blog/2027")),
            cancellationToken
        );

        _ = await Assert.That(root.TotalCount).IsEqualTo(3);
        _ = await Assert.That(parent.TotalCount).IsEqualTo(0);
        _ = await Assert.That(sub.TotalCount).IsEqualTo(0);
    }

    /// <summary>Without a known collection folder, the first path segment is the folder of a slug collection.</summary>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Query_FolderOfUnknownSlugCollection_UsesFirstSegment(
        bool configured,
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        var store = new PostgreSqlContentStore(
            postgres.Content,
            new PostgreSqlContentOptions { SlugCollections = ["posts"] },
            configured ? _configuration : null
        );
        _ = await store.SaveAsync(
            new()
            {
                Id = ContentId.New(),
                Collection = "posts",
                Path = new ContentPath("content/blog/a.md"),
                Title = "A",
                Body = string.Empty,
            },
            null,
            cancellationToken
        );

        var first = await store.QueryAsync(
            new ContentQuery("posts", 10, Folder: new ContentPath("content")),
            cancellationToken
        );
        var nested = await store.QueryAsync(
            new ContentQuery("posts", 10, Folder: new ContentPath("content/blog")),
            cancellationToken
        );

        _ = await Assert.That(first.TotalCount).IsEqualTo(1);
        _ = await Assert.That(nested.TotalCount).IsEqualTo(0);
    }

    /// <summary>Two concurrent creates of files that claim one page: exactly one is written.</summary>
    [Test]
    public async Task Save_ConcurrentFilesOfOnePage_KeepsOne(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var store = CreateStore();
        for (var i = 0; i < 20; i++)
        {
            var results = await Task.WhenAll(
                new[] { $"docs/p{i}.de.md", $"de/docs/p{i}.md" }.Select(async path =>
                {
                    try
                    {
                        _ = await store.SaveAsync(
                            new()
                            {
                                Id = ContentId.New(),
                                Collection = "docs",
                                Path = new ContentPath(path),
                                Title = path,
                                Body = string.Empty,
                            },
                            null,
                            cancellationToken
                        );
                        return 1;
                    }
                    catch (ContentConflictException)
                    {
                        return 0;
                    }
                })
            );

            _ = await Assert.That(results.Sum()).IsEqualTo(1);
        }
    }
}
