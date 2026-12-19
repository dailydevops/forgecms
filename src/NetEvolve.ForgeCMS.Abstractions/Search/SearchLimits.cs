namespace NetEvolve.ForgeCMS.Abstractions.Search;

/// <summary>The bounds every <see cref="ISearchIndex"/> implementation and every caller shares.</summary>
public static class SearchLimits
{
    /// <summary>The most characters of a raw query text.</summary>
    public const int MaxQueryLength = 200;

    /// <summary>The most distinct terms of a query.</summary>
    public const int MaxTerms = 8;

    /// <summary>The most characters of one term; a longer term rejects the query.</summary>
    public const int MaxTermLength = 64;

    /// <summary>The largest page size.</summary>
    public const int MaxPageSize = 50;

    /// <summary>The highest page number; deeper results are not reachable.</summary>
    public const int MaxPage = 100;

    /// <summary>The most characters of <see cref="SearchDocument.Body"/> that are indexed; the rest is cut off.</summary>
    public const int MaxBodyLength = 262_144;

    /// <summary>The most characters of <see cref="SearchDocument.Title"/> that are indexed; the rest is cut off.</summary>
    public const int MaxTitleLength = 512;

    /// <summary>The most characters of one tag that are indexed; the rest of that tag is cut off.</summary>
    public const int MaxTagLength = 64;

    /// <summary>The most tags of a document that are indexed.</summary>
    public const int MaxTags = 50;

    /// <summary>The most documents an index holds; a document with a further path is ignored (the core warns).</summary>
    public const int MaxDocuments = 50_000;

    /// <summary>The most matching documents one query scores; see <see cref="ISearchIndex.SearchAsync"/>.</summary>
    public const int MaxCandidates = 10_000;

    /// <summary>The most characters of the text of a snippet.</summary>
    public const int MaxSnippetLength = 240;
}
