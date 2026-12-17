namespace NetEvolve.ForgeCMS.Tests.Unit.Admin.Content;

using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Content;

public sealed class FakeSiteConfigurationProvider : ISiteConfigurationProvider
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
                    ListingPlaces.Header,
                    null
                ),
            ]
        );
}
