namespace NetEvolve.ForgeCMS.Tests.Integration.PostgreSql;

using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Diagnostics;
using NetEvolve.ForgeCMS.Abstractions.Routing;
using NetEvolve.ForgeCMS.PostgreSql.Content;
using NetEvolve.ForgeCMS.Tests.Contracts.Assets;
using NetEvolve.ForgeCMS.Tests.Contracts.Routing;
using Npgsql;

/// <summary>Seeds a PostgreSQL database of its own with the files of a contract test and builds the route index over it.</summary>
internal sealed class PostgreSqlRouteSeed : IAsyncDisposable
{
    private readonly List<IAsyncDisposable> _owned = [];

    internal Dictionary<IContentRouteIndex, IServiceProvider> Hosts { get; } = [];

    internal async ValueTask<IContentRouteIndex> CreateAsync(
        PostgreSqlFixture postgres,
        IReadOnlyList<RouteSeedSource> collections,
        IReadOnlyList<RouteSeedFile> files,
        ReservedPrefixSet reserved,
        IReadOnlyList<SiteLanguage> languages,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        var database = await PostgreSqlTestDatabase.CreateAsync(postgres, ct);
        _owned.Add(database);
        var store = new PostgreSqlContentStore(database.DataSource);
        var assets = new InMemoryAssetStore();
        foreach (var file in files)
        {
            if (file.Path.EndsWith(".md", StringComparison.Ordinal))
            {
                _ = await store.SaveAsync(ToItem(file), null, ct);
                if (file.FrontMatter.GetValueOrDefault("draft") is false)
                {
                    await WriteDraftFalseAsync(database, file.Path, ct);
                }
            }
            else
            {
                using var content = new MemoryStream([1]);
                _ = await assets.SaveAsync(new AssetPath(file.Path), content, "image/png", null, ct);
            }
        }

        var configuration = new SiteConfiguration(
            "Contract",
            new Uri("https://example.org"),
            [
                .. collections.Select(c => new CollectionDefinition(
                    c.Name,
                    c.Folder,
                    new UrlPattern(c.Pattern),
                    null,
                    "PageLayout"
                )),
            ],
            null,
            languages.Count == 0 ? "en" : languages[0].Tag,
            languages,
            MissingTranslationMode.Fallback
        );
        var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton(database.DataSource)
            .AddSingleton<IAssetStore>(assets)
            .AddSingleton<ISiteConfigurationProvider>(new Provider(configuration));
        _ = services.AddForgeCms().AddPostgreSqlContentStore();
        _ = services.AddSingleton(reserved);
        var provider = services.BuildServiceProvider();
        _owned.Insert(0, provider);
        var index = provider.GetRequiredService<IContentRouteIndex>();
        await index.RefreshAsync(ct);
        Hosts[index] = provider;
        return index;
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var owned in _owned)
        {
            await owned.DisposeAsync();
        }
    }

    // The store drops the typed keys from the metadata, so an explicit "draft: false" (which overrides a cascaded
    // draft and which the column cannot express) is written directly.
    private static async Task WriteDraftFalseAsync(PostgreSqlTestDatabase database, string path, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var command = database.DataSource.CreateCommand(
            "UPDATE content_item SET metadata = jsonb_set(metadata, '{draft}', 'false') WHERE path = $1"
        );
        _ = command.Parameters.Add(new NpgsqlParameter { Value = path });
        _ = await command.ExecuteNonQueryAsync(ct);
    }

    // The columns hold what front matter holds under these keys, everything else is metadata.
    private static ContentItem ToItem(RouteSeedFile file)
    {
        var values = file.FrontMatter;
        var metadata = values
            .Where(p => p.Key is not ("id" or "title" or "date" or "order") && !(p.Key == "draft" && p.Value is true))
            .ToDictionary(p => p.Key, p => Storable(p.Value), StringComparer.Ordinal);
        return new ContentItem
        {
            Id = values.GetValueOrDefault("id") is string id ? new ContentId(Guid.Parse(id)) : ContentId.New(),
            Collection = file.Path.Split('/')[0],
            Path = new ContentPath(file.Path),
            Title = values.GetValueOrDefault("title") as string ?? string.Empty,
            Date = values.GetValueOrDefault("date") is { } date
                ? DateTimeOffset.Parse(
                    Convert.ToString(date, CultureInfo.InvariantCulture)!,
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.AssumeUniversal
                )
                : null,
            Order = values.GetValueOrDefault("order") is { } order
                ? Convert.ToInt32(order, CultureInfo.InvariantCulture)
                : null,
            Draft = values.GetValueOrDefault("draft") is true,
            Metadata = metadata,
            Body = file.Body,
        };
    }

    // PostgreSQL cannot store U+0000 in jsonb, so such a value cannot exist in this store. Another control character
    // keeps the check of the hostile value.
    private static object? Storable(object? value) => value is string text ? text.Replace('\0', '\u0001') : value;

    private sealed record Provider(SiteConfiguration Current) : ISiteConfigurationProvider;
}
