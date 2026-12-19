namespace NetEvolve.ForgeCMS.Abstractions.Search;

/// <summary>Why <see cref="SearchQuery.TryCreate"/> rejected a query text.</summary>
public enum SearchQueryError
{
    /// <summary>No query text, or no term remains after normalization.</summary>
    Empty,

    /// <summary>The text is longer than <see cref="SearchLimits.MaxQueryLength"/>.</summary>
    TooLong,

    /// <summary>The text has more than <see cref="SearchLimits.MaxTerms"/> distinct terms.</summary>
    TooManyTerms,

    /// <summary>A term is longer than <see cref="SearchLimits.MaxTermLength"/>.</summary>
    TermTooLong,

    /// <summary>The text contains a control or unassigned character.</summary>
    InvalidCharacters,

    /// <summary>The page or page size is out of range.</summary>
    InvalidPaging,
}
