namespace NetEvolve.ForgeCMS.Feeds;

/// <summary>The bound of one sitemap. Internal and registered as a service only so a test can lower it.</summary>
/// <param name="MaxAddresses">The number of addresses one sitemap may hold; the protocol allows 50,000.</param>
internal sealed record SitemapLimits(int MaxAddresses)
{
    /// <summary>The bound of the sitemap protocol.</summary>
    internal const int ProtocolMaxAddresses = 50_000;

    /// <summary>The longest address the protocol allows, in characters.</summary>
    internal const int MaxAddressLength = 2048;
}
