namespace NetEvolve.ForgeCMS.Tests.Integration.Admin.Content;

using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Content;

// Instantiated through the service provider.
public sealed class FixedSiteConfigurationProvider : ISiteConfigurationProvider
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
                    null,
                    "PageLayout",
                    ListingPlaces.Header,
                    null
                ),
            ]
        );
}
