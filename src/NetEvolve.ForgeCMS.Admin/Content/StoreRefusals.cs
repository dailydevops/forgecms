namespace NetEvolve.ForgeCMS.Admin.Content;

using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Content;

// Why a store refuses every save of a row that is already there. Both cases exist on multilingual sites only.
internal static class StoreRefusals
{
    // A conflict although the stored version is the expected one is no stale write: another file holds the page.
    public static async Task<bool> IsPageClaimedAsync(
        IContentStore store,
        SiteConfiguration site,
        ContentPath path,
        ContentVersion? expected
    ) => site.IsMultilingual && (await store.GetAsync(path, default).ConfigureAwait(false))?.Version == expected;

    // The language folder and the file suffix of the path name different languages.
    public static bool LanguagesDisagree(SiteConfiguration site, ContentPath path) =>
        site.IsMultilingual
        && SiteLanguageDerivation.CollectionOf(site, site.Collections, path.Value) is { } collection
        && SiteLanguageDerivation.Locate(site, collection, path.Value).Ignored;
}
