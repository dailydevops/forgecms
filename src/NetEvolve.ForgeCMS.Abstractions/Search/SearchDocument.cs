namespace NetEvolve.ForgeCMS.Abstractions.Search;

using NetEvolve.ForgeCMS.Abstractions.Content;

/// <summary>
/// What the core hands to <see cref="ISearchIndex"/> for one publicly routable, published item. The core has already
/// decided visibility and extracted the plain text; an index never sees a draft, front matter or Markdown source.
/// </summary>
public sealed record SearchDocument
{
    /// <summary>Gets the content path; it identifies the document.</summary>
    public required ContentPath Path { get; init; }

    /// <summary>Gets the title. Characters beyond <see cref="SearchLimits.MaxTitleLength"/> are not indexed.</summary>
    public required string Title { get; init; }

    /// <summary>Gets the plain text of the body: no Markdown, no HTML. Characters beyond <see cref="SearchLimits.MaxBodyLength"/> are not indexed.</summary>
    public string Body { get; init; } = string.Empty;

    /// <summary>Gets the tags, only the first <see cref="SearchLimits.MaxTags"/> are indexed, each cut at <see cref="SearchLimits.MaxTagLength"/> characters; each is searched word by word.</summary>
    public IReadOnlyList<string> Tags { get; init; } = [];

    /// <summary>Gets the publication date, or <see langword="null"/>.</summary>
    public DateTimeOffset? Date { get; init; }
}
