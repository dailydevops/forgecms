namespace NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>One address of the sitemap.</summary>
public sealed record SitemapEntry
{
    private readonly Uri _url = null!;

    /// <summary>Initializes a new instance of the <see cref="SitemapEntry"/> class.</summary>
    /// <param name="url">The absolute <c>http</c> or <c>https</c> address.</param>
    /// <param name="lastModified">The last modification, or <see langword="null"/>.</param>
    /// <exception cref="ArgumentException">The address is not absolute http or https.</exception>
    public SitemapEntry(Uri url, DateTimeOffset? lastModified = null)
    {
        Url = url;
        LastModified = lastModified;
    }

    /// <summary>Gets the absolute address; checked again on <see langword="with"/>.</summary>
    public Uri Url
    {
        get => _url;
        init => _url = ContractGuard.HttpAbsolute(value, nameof(value));
    }

    /// <summary>Gets the last modification, or <see langword="null"/>.</summary>
    public DateTimeOffset? LastModified { get; init; }
}
