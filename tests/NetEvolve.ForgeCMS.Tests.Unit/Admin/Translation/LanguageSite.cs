namespace NetEvolve.ForgeCMS.Tests.Unit.Admin.Translation;

using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Content;

internal sealed class LanguageSite : ISiteConfigurationProvider
{
    public SiteConfiguration Current { get; } =
        new(
            "Synthetic site",
            new Uri("https://example.test/"),
            [
                new CollectionDefinition(
                    "blog",
                    "blog",
                    new UrlPattern("/blog/{slug}"),
                    new ContentSort(ContentSortField.Title, SortDirection.Ascending),
                    "PageLayout",
                    ListingPlaces.Header
                ),
            ],
            null,
            "en",
            [new SiteLanguage("en", "English"), new SiteLanguage("de", "Deutsch"), new SiteLanguage("fr", "Français")],
            MissingTranslationMode.Fallback
        );
}
