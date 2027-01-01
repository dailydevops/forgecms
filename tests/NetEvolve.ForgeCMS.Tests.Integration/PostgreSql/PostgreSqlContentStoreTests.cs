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
                        c,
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
}
