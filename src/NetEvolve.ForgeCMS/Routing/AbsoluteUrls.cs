namespace NetEvolve.ForgeCMS.Routing;

using NetEvolve.ForgeCMS.Abstractions.Configuration;

/// <summary>Joins a site-relative address to the base address of the site (for example a canonical link).</summary>
internal static class AbsoluteUrls
{
    /// <summary>
    /// Builds the absolute address of a site-relative address: the base address of the site (host and an optional base
    /// path, with or without a trailing slash) followed by the address, percent-encoded like every page address
    /// (<see cref="AddressEncoder.Path"/>). The result has no <c>//</c> where the two parts meet.
    /// </summary>
    /// <param name="site">The site; its base address is validated when the configuration is created.</param>
    /// <param name="address">The site-relative address; it must pass <see cref="RequestPaths.IsAcceptable"/>.</param>
    /// <returns>The absolute address.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="site"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="address"/> is not an acceptable site address.</exception>
    internal static string Resolve(SiteConfiguration site, string address)
    {
        ArgumentNullException.ThrowIfNull(site);
        if (!RequestPaths.IsAcceptable(address))
        {
            throw new ArgumentException("The address is not an acceptable site address.", nameof(address));
        }

        var baseUrl = site.BaseUrl;
        return baseUrl.GetLeftPart(UriPartial.Authority)
            + baseUrl.AbsolutePath.TrimEnd('/')
            + AddressEncoder.Path(address);
    }
}
