namespace NetEvolve.ForgeCMS.FlatFile.Content;

/// <summary>A Markdown file split into front matter and body.</summary>
/// <param name="Id">The <c>id</c> key, or <see langword="null"/>.</param>
/// <param name="Title">The <c>title</c> key, or <see langword="null"/>.</param>
/// <param name="Date">The <c>date</c> key, or <see langword="null"/>.</param>
/// <param name="Order">The <c>order</c> key, or <see langword="null"/>.</param>
/// <param name="Draft">The <c>draft</c> key; <see langword="false"/> when absent.</param>
/// <param name="Values">Every front matter entry, including the keys above.</param>
/// <param name="Metadata">Every front matter entry except <c>id</c>, <c>title</c>, <c>date</c>, <c>order</c> and <c>draft</c>.</param>
/// <param name="Body">The Markdown body.</param>
public sealed record FrontMatterDocument(
    Guid? Id,
    string? Title,
    DateTimeOffset? Date,
    int? Order,
    bool Draft,
    IReadOnlyDictionary<string, object?> Values,
    IReadOnlyDictionary<string, object?> Metadata,
    string Body
);
