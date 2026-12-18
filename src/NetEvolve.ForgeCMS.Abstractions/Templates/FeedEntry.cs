namespace NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>One entry of a feed. Entries carry a summary only. Text is cleaned of characters that are invalid in XML on creation and on <see langword="with"/>.</summary>
public sealed record FeedEntry
{
    private readonly Uri _url = null!;
    private readonly string _title = null!;
    private readonly string _summary = null!;
    private readonly IReadOnlyList<string> _authors = [];
    private readonly IReadOnlyList<string> _categories = [];

    /// <summary>Initializes a new instance of the <see cref="FeedEntry"/> class.</summary>
    /// <param name="url">The absolute <c>http</c> or <c>https</c> address of the post.</param>
    /// <param name="title">The title.</param>
    /// <param name="published">The publication date; posts without a date are not part of a feed.</param>
    /// <param name="summary">The summary as plain text.</param>
    /// <exception cref="ArgumentException">The address is not absolute http or https.</exception>
    public FeedEntry(Uri url, string title, DateTimeOffset published, string summary)
    {
        Url = url;
        Title = title;
        Published = published;
        Summary = summary;
    }

    /// <summary>Gets the absolute address; checked again on <see langword="with"/>.</summary>
    public Uri Url
    {
        get => _url;
        init => _url = ContractGuard.HttpAbsolute(value, nameof(value));
    }

    /// <summary>Gets the title without XML-invalid characters.</summary>
    public string Title
    {
        get => _title;
        init => _title = XmlText.Clean(value);
    }

    /// <summary>Gets the publication date.</summary>
    public DateTimeOffset Published { get; init; }

    /// <summary>Gets the summary without XML-invalid characters.</summary>
    public string Summary
    {
        get => _summary;
        init => _summary = XmlText.Clean(value);
    }

    /// <summary>Gets the author names without XML-invalid characters.</summary>
    public IReadOnlyList<string> Authors
    {
        get => _authors;
        init => _authors = XmlText.CleanAll(value);
    }

    /// <summary>Gets the category names without XML-invalid characters.</summary>
    public IReadOnlyList<string> Categories
    {
        get => _categories;
        init => _categories = XmlText.CleanAll(value);
    }
}
