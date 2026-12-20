namespace NetEvolve.ForgeCMS.Tests.Integration.Head;

/// <summary>Builds the expected dump of a head; every member not named is expected to be empty.</summary>
internal static class HeadExpected
{
    internal const string Base = "https://example.test";

    internal const string Home = "Synthetic Site|https://example.test/";

    internal const string Feeds =
        "Atom|https://example.test/feed.xml|Synthetic Site;Rss|https://example.test/rss.xml|Synthetic Site";

    internal static string Of(
        string title,
        string kind,
        string site = "Synthetic Site",
        string lang = "en-US",
        string url = "",
        string canonical = "",
        string image = "",
        string desc = "",
        string published = "",
        string modified = "",
        bool draft = false,
        string authors = "",
        string crumbs = "",
        string feeds = "",
        string alternates = ""
    ) =>
        string.Join(
            '\n',
            $"Title={title}",
            $"Site={site}",
            $"Lang={lang}",
            $"Kind={kind}",
            $"Url={url}",
            $"Canonical={canonical}",
            $"Image={image}",
            $"Desc={desc}",
            $"Published={published}",
            $"Modified={modified}",
            $"Draft={draft}",
            $"Authors={authors}",
            $"Crumbs={crumbs}",
            $"Feeds={feeds}",
            $"Alternates={alternates}"
        );
}
