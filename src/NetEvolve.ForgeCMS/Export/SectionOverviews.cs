namespace NetEvolve.ForgeCMS.Export;

using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Routing;
using NetEvolve.ForgeCMS.Localization;
using NetEvolve.ForgeCMS.Routing;

/// <summary>
/// Which section overviews (for example <c>/docs/guide/</c>) a site serves, shared by the static export and the sitemap:
/// the candidate folders come from the published items, and the route index confirms each one.
/// </summary>
internal static class SectionOverviews
{
    /// <summary>
    /// Adds the section folders of a published item (every folder between the collection folder and the item, language
    /// folder stripped) to <paramref name="folders"/>, keyed by language tag ("" on a single-language site).
    /// </summary>
    internal static void Collect(
        SiteConfiguration site,
        CollectionDefinition collection,
        ContentItem item,
        Dictionary<string, SortedSet<string>> folders
    )
    {
        if (!item.Draft)
        {
            Collect(site, collection, item.Path.Value, item.Language, folders);
        }
    }

    /// <summary>The same for a published item that is known only by its path and its language tag.</summary>
    internal static void Collect(
        SiteConfiguration site,
        CollectionDefinition collection,
        string path,
        string? itemLanguage,
        Dictionary<string, SortedSet<string>> folders
    )
    {
        var value = path;
        var prefix = collection.Folder + "/";
        var tag = site.IsMultilingual ? LanguageAddresses.TagOf(site, itemLanguage) : null;
        // A page in the folder of its language (de/docs/a.md) belongs to the language-neutral folder (docs/a.md).
        if (
            tag is not null
            && site.FindLanguage(tag) is { } language
            && !LanguageAddresses.IsDefault(site, language)
            && value.StartsWith(language.Prefix + "/", StringComparison.Ordinal)
        )
        {
            value = value[(language.Prefix.Length + 1)..];
        }

        if (!value.StartsWith(prefix, StringComparison.Ordinal))
        {
            return;
        }

        if (!folders.TryGetValue(tag ?? string.Empty, out var set))
        {
            set = new SortedSet<string>(StringComparer.Ordinal);
            folders[tag ?? string.Empty] = set;
        }

        var at = value.IndexOf('/', prefix.Length, StringComparison.Ordinal);
        while (at > 0)
        {
            _ = set.Add(value[prefix.Length..at]);
            at = value.IndexOf('/', at + 1, StringComparison.Ordinal);
        }
    }

    /// <summary>The address of a section overview below the overview address <paramref name="root"/>.</summary>
    internal static string AddressOf(string root, string folder) => root.TrimEnd('/') + "/" + folder + "/";

    /// <summary>
    /// The overview route the site serves at <paramref name="address"/> when it is the overview of exactly this folder of
    /// this collection; otherwise <see langword="null"/>.
    /// </summary>
    internal static async ValueTask<SectionOverviewRoute?> ConfirmAsync(
        IContentRouteIndex index,
        CollectionDefinition collection,
        string folder,
        string address,
        CancellationToken ct
    ) =>
        await index.ResolveAsync(address, ct).ConfigureAwait(false) is SectionOverviewRoute route
        && route.Collection == collection.Name
        && route.Folder.Value == collection.Folder + "/" + folder
            ? route
            : null;

    /// <summary>
    /// The confirmed section overview addresses of one collection and one language (<see langword="null"/>: the default
    /// language), sorted ordinally by folder. Only the first page of each overview. The candidates come from the items
    /// the route index lists for that language, so the store is not queried again.
    /// </summary>
    internal static async ValueTask<List<string>> ListAsync(
        SiteConfiguration site,
        IContentRouteIndex index,
        CollectionDefinition collection,
        SiteLanguage? language,
        string? root,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        List<string> result = [];
        if (root is null)
        {
            return result;
        }

        Dictionary<string, SortedSet<string>> folders = new(StringComparer.Ordinal);
        for (var page = 1; ; page++)
        {
            ct.ThrowIfCancellationRequested();
            var listed = language is null
                ? await index
                    .GetListedItemsAsync(collection.Name, null, null, page, CollectionDefinition.MaxPageSize, ct)
                    .ConfigureAwait(false)
                : await index
                    .GetLocalizedListedItemsAsync(
                        collection.Name,
                        language.Tag,
                        null,
                        null,
                        page,
                        CollectionDefinition.MaxPageSize,
                        ct
                    )
                    .ConfigureAwait(false);
            foreach (var path in listed.Paths)
            {
                Collect(site, collection, path.Value, language?.Tag, folders);
            }

            if ((long)page * CollectionDefinition.MaxPageSize >= listed.TotalCount || listed.Paths.Count == 0)
            {
                break;
            }
        }

        var tag = site.IsMultilingual ? LanguageAddresses.TagOf(site, language?.Tag) : null;
        if (folders.TryGetValue(tag ?? string.Empty, out var set))
        {
            foreach (var folder in set)
            {
                var address = AddressOf(root, folder);
                if (await ConfirmAsync(index, collection, folder, address, ct).ConfigureAwait(false) is not null)
                {
                    result.Add(address);
                }
            }
        }

        return result;
    }
}
