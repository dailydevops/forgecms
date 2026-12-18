namespace NetEvolve.ForgeCMS.Abstractions.Search;

using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;

/// <summary>
/// A validated, normalized query. The only way to create one is <see cref="TryCreate"/>, so every implementation sees
/// the same bounded input. Semantics: every term must match (AND) in the title, the tags or the body; a term matches a
/// word that starts with it (prefix match). There are no operators, no phrases and no wildcards: punctuation only
/// separates terms.
/// </summary>
public sealed record SearchQuery
{
    private SearchQuery(IReadOnlyList<string> terms, int page, int pageSize)
    {
        Terms = terms;
        Page = page;
        PageSize = pageSize;
    }

    /// <summary>Gets the distinct terms: Unicode form KC, upper-cased with the invariant culture (the case-folding form the analyzers prefer; only equality matters), in order of appearance.</summary>
    public IReadOnlyList<string> Terms { get; }

    /// <summary>Gets the normalized text: the terms joined by one space. It is bounded and safe as a cache key.</summary>
    public string Text => string.Join(' ', Terms);

    /// <summary>Gets the 1-based page number, at most <see cref="SearchLimits.MaxPage"/>.</summary>
    public int Page { get; }

    /// <summary>Gets the page size, from 1 to <see cref="SearchLimits.MaxPageSize"/>.</summary>
    public int PageSize { get; }

    /// <summary>Validates and normalizes a raw query text.</summary>
    /// <param name="text">The raw text as the visitor typed it.</param>
    /// <param name="page">The 1-based page number.</param>
    /// <param name="pageSize">The page size.</param>
    /// <param name="query">The query when the method returns <see langword="true"/>.</param>
    /// <param name="error">The reason when the method returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when the text is a valid query.</returns>
    public static bool TryCreate(
        string? text,
        int page,
        int pageSize,
        [NotNullWhen(true)] out SearchQuery? query,
        out SearchQueryError error
    )
    {
        query = null;
        if (page is < 1 or > SearchLimits.MaxPage || pageSize is < 1 or > SearchLimits.MaxPageSize)
        {
            error = SearchQueryError.InvalidPaging;
            return false;
        }

        if (string.IsNullOrWhiteSpace(text))
        {
            error = SearchQueryError.Empty;
            return false;
        }

        if (text.Length > SearchLimits.MaxQueryLength)
        {
            error = SearchQueryError.TooLong;
            return false;
        }

        string normalized;
        try
        {
            normalized = text.Normalize(NormalizationForm.FormKC).ToUpperInvariant();
        }
        catch (ArgumentException)
        {
            error = SearchQueryError.InvalidCharacters;
            return false;
        }

        var terms = new List<string>();
        var current = new StringBuilder();
        foreach (var rune in normalized.EnumerateRunes())
        {
            var category = Rune.GetUnicodeCategory(rune);
            if (category is UnicodeCategory.Control or UnicodeCategory.OtherNotAssigned or UnicodeCategory.Surrogate)
            {
                error = SearchQueryError.InvalidCharacters;
                return false;
            }

            if (Rune.IsLetterOrDigit(rune))
            {
                _ = current.Append(rune);
                if (current.Length > SearchLimits.MaxTermLength)
                {
                    error = SearchQueryError.TermTooLong;
                    return false;
                }
            }
            else if (current.Length > 0)
            {
                terms.Add(current.ToString());
                _ = current.Clear();
            }
        }

        if (current.Length > 0)
        {
            terms.Add(current.ToString());
        }

        var distinct = terms.Distinct(StringComparer.Ordinal).ToList();
        if (distinct.Count == 0)
        {
            error = SearchQueryError.Empty;
            return false;
        }

        if (distinct.Count > SearchLimits.MaxTerms)
        {
            error = SearchQueryError.TooManyTerms;
            return false;
        }

        query = new SearchQuery(distinct.AsReadOnly(), page, pageSize);
        error = default;
        return true;
    }
}
