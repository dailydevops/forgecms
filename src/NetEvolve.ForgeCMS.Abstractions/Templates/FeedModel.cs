namespace NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>Model of <see cref="FeedTemplate"/>. Text is cleaned of characters that are invalid in XML on creation and on <see langword="with"/>.</summary>
public sealed record FeedModel : ForgeModel
{
    private readonly string _title = null!;
    private readonly string _language = null!;
    private readonly Uri _siteUrl = null!;
    private readonly Uri _feedUrl = null!;

    /// <summary>Initializes a new instance of the <see cref="FeedModel"/> class.</summary>
    /// <param name="format">The feed format.</param>
    /// <param name="title">The feed title.</param>
    /// <param name="siteUrl">The absolute <c>http</c> or <c>https</c> address of the site.</param>
    /// <param name="feedUrl">The absolute <c>http</c> or <c>https</c> address of the feed.</param>
    /// <param name="language">The language as a BCP 47 tag.</param>
    /// <param name="updated">The time of the last change.</param>
    /// <param name="entries">The entries, newest first.</param>
    /// <exception cref="ArgumentException">An address is not absolute http or https.</exception>
    public FeedModel(
        FeedFormat format,
        string title,
        Uri siteUrl,
        Uri feedUrl,
        string language,
        DateTimeOffset updated,
        IReadOnlyList<FeedEntry> entries
    )
    {
        ArgumentNullException.ThrowIfNull(entries);
        Format = format;
        Title = title;
        SiteUrl = siteUrl;
        FeedUrl = feedUrl;
        Language = language;
        Updated = updated;
        Entries = entries;
    }

    /// <summary>Gets the feed format.</summary>
    public FeedFormat Format { get; init; }

    /// <summary>Gets the feed title without XML-invalid characters.</summary>
    public string Title
    {
        get => _title;
        init => _title = XmlText.Clean(value);
    }

    /// <summary>Gets the absolute address of the site; checked again on <see langword="with"/>.</summary>
    public Uri SiteUrl
    {
        get => _siteUrl;
        init => _siteUrl = ContractGuard.HttpAbsolute(value, nameof(value));
    }

    /// <summary>Gets the absolute address of the feed; checked again on <see langword="with"/>.</summary>
    public Uri FeedUrl
    {
        get => _feedUrl;
        init => _feedUrl = ContractGuard.HttpAbsolute(value, nameof(value));
    }

    /// <summary>Gets the language without XML-invalid characters.</summary>
    public string Language
    {
        get => _language;
        init => _language = XmlText.Clean(value);
    }

    /// <summary>Gets the time of the last change.</summary>
    public DateTimeOffset Updated { get; init; }

    /// <summary>Gets the entries, newest first.</summary>
    public IReadOnlyList<FeedEntry> Entries { get; init; }
}
