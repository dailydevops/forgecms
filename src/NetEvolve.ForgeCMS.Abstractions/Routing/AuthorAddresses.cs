namespace NetEvolve.ForgeCMS.Abstractions.Routing;

/// <summary>The addresses of the author pages; the form is fixed, the identifier is the slug form of a profile file name.</summary>
public static class AuthorAddresses
{
    /// <summary>The overview of all authors.</summary>
    public const string Overview = "/authors/";

    /// <summary>Gets the address of the page of one author, with the trailing slash.</summary>
    /// <param name="id">The author identifier.</param>
    /// <returns>The address, for example <c>/authors/jane-doe/</c>.</returns>
    public static string Author(string id)
    {
        ArgumentNullException.ThrowIfNull(id);
        return $"{Overview}{id}/";
    }

    /// <summary>Gets the address of a following page of an author page, with the trailing slash.</summary>
    /// <param name="id">The author identifier.</param>
    /// <param name="page">The page number, 2 or more.</param>
    /// <returns>The address, for example <c>/authors/jane-doe/page/2/</c>.</returns>
    public static string Page(string id, int page) => $"{Author(id)}{TermAddresses.PagingSegment}/{page}/";
}
