namespace NetEvolve.ForgeCMS.Search;

using System.Globalization;
using Microsoft.AspNetCore.Http;
using NetEvolve.ForgeCMS.Abstractions.Search;
using NetEvolve.ForgeCMS.Rendering;

/// <summary>Turns the query parameters of a search request into a <see cref="SearchTarget"/>.</summary>
internal static class SearchRequestParser
{
    /// <summary>The fixed number of hits on one page.</summary>
    internal const int PageSize = 10;

    internal const string QueryParameter = "q";
    internal const string PageParameter = "page";

    /// <summary>
    /// Gets the target, or <see langword="null"/> when the request is unknown (a repeated <c>q</c> or <c>page</c>, or a
    /// <c>page</c> that is not a number).
    /// </summary>
    internal static SearchTarget? Parse(IQueryCollection query)
    {
        ArgumentNullException.ThrowIfNull(query);

        var text = query[QueryParameter];
        var pages = query[PageParameter];
        if (text.Count > 1 || pages.Count > 1)
        {
            return null;
        }

        var page = 1;
        if (pages.Count == 1 && !TryNumber(pages[0], out page))
        {
            return null;
        }

        if (string.IsNullOrEmpty(text.ToString()))
        {
            return new SearchTarget(null, null, string.Empty);
        }

        if (SearchQuery.TryCreate(text[0], page, PageSize, out var created, out var error))
        {
            return new SearchTarget(created, null, created.Text);
        }

        // Only a valid text is shown again, and only in its normalized form.
        var shown =
            error == SearchQueryError.InvalidPaging
            && SearchQuery.TryCreate(text[0], 1, PageSize, out var firstPage, out _)
                ? firstPage.Text
                : string.Empty;
        return new SearchTarget(null, error, shown);
    }

    // An integer with an optional sign. A number too large for an int is a number, outside the allowed range.
    private static bool TryNumber(string? value, out int number)
    {
        number = 0;
        if (string.IsNullOrEmpty(value))
        {
            return false;
        }

        var digits = value[0] is '+' or '-' ? value.AsSpan(1) : value.AsSpan();
        if (digits.IsEmpty || digits.ContainsAnyExceptInRange('0', '9'))
        {
            return false;
        }

        if (!int.TryParse(value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out number))
        {
            number = value[0] == '-' ? int.MinValue : int.MaxValue;
        }

        return true;
    }
}
