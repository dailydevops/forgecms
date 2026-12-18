namespace NetEvolve.ForgeCMS.Abstractions.Search;

using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;

/// <summary>
/// A validated, normalized query; the only way to create one is <see cref="TryCreate"/>, so every implementation sees
/// the same bounded input.
/// <list type="bullet">
/// <item><description>Matching: every term must match (AND) in the title, the tags or the body; a term matches a word that starts with it (word prefix). There are no operators, no phrases and no wildcards: <c>AND</c>, <c>-</c>, quotes and <c>*</c> are ordinary punctuation.</description></item>
/// <item><description>Normalization: the text is converted to Unicode form KC and upper-cased with the invariant culture (a case-insensitive comparison form; only equality matters). Whitespace and every other character that is not a letter or a digit only separate terms; a combining mark belongs to the word it follows. Duplicate terms are dropped, the first occurrence stays.</description></item>
/// <item><description>Limits: see <see cref="SearchLimits"/>. A control character (other than whitespace), an unassigned code point or a broken surrogate rejects the query. Lengths are counted in UTF-16 code units; the term length after normalization.</description></item>
/// </list>
/// </summary>
public sealed class SearchQuery : IEquatable<SearchQuery>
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

        if (text is null)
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
        void Flush()
        {
            if (current.Length > 0)
            {
                terms.Add(current.ToString());
                _ = current.Clear();
            }
        }

        foreach (var rune in normalized.EnumerateRunes())
        {
            if (Rune.IsWhiteSpace(rune))
            {
                Flush();
                continue;
            }

            var category = Rune.GetUnicodeCategory(rune);
            if (category is UnicodeCategory.Control or UnicodeCategory.OtherNotAssigned or UnicodeCategory.Surrogate)
            {
                error = SearchQueryError.InvalidCharacters;
                return false;
            }

            if (
                Rune.IsLetterOrDigit(rune)
                || (
                    current.Length > 0
                    && category
                        is UnicodeCategory.NonSpacingMark
                            or UnicodeCategory.SpacingCombiningMark
                            or UnicodeCategory.EnclosingMark
                )
            )
            {
                _ = current.Append(rune);
                if (current.Length > SearchLimits.MaxTermLength)
                {
                    error = SearchQueryError.TermTooLong;
                    return false;
                }
            }
            else
            {
                Flush();
            }
        }

        Flush();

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

    /// <inheritdoc/>
    public bool Equals(SearchQuery? other) =>
        other is not null && Page == other.Page && PageSize == other.PageSize && Terms.SequenceEqual(other.Terms);

    /// <inheritdoc/>
    public override bool Equals(object? obj) => Equals(obj as SearchQuery);

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(Text, Page, PageSize);
}
