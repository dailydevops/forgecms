namespace NetEvolve.ForgeCMS.Abstractions.Routing;

using NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>The fixed addresses of the term pages. The words are not reserved prefixes; real content at an address wins.</summary>
public static class TermAddresses
{
    /// <summary>The paging segment of a term page, <c>/tags/dotnet/page/2/</c>.</summary>
    public const string PagingSegment = "page";

    /// <summary>Gets the first address segment of a kind: <c>tags</c> or <c>categories</c>.</summary>
    /// <param name="kind">The kind.</param>
    /// <returns>The word.</returns>
    public static string Word(TermKind kind) => kind == TermKind.Tag ? "tags" : "categories";

    /// <summary>Gets the address of the overview, <c>/tags/</c> or <c>/categories/</c>.</summary>
    /// <param name="kind">The kind.</param>
    /// <returns>The canonical address.</returns>
    public static string Overview(TermKind kind) => $"/{Word(kind)}/";

    /// <summary>Gets the canonical address of a term page, <c>/tags/&lt;slug&gt;/</c>; the slug is not encoded.</summary>
    /// <param name="kind">The kind.</param>
    /// <param name="slug">The slug.</param>
    /// <returns>The canonical address.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="slug"/> is <see langword="null"/>.</exception>
    public static string Term(TermKind kind, string slug)
    {
        ArgumentNullException.ThrowIfNull(slug);
        return $"/{Word(kind)}/{slug}/";
    }

    /// <summary>Gets the canonical address of a following page, <c>/tags/&lt;slug&gt;/page/2/</c>.</summary>
    /// <param name="kind">The kind.</param>
    /// <param name="slug">The slug.</param>
    /// <param name="page">The page number, 2 or more.</param>
    /// <returns>The canonical address.</returns>
    public static string Page(TermKind kind, string slug, int page) => $"{Term(kind, slug)}{PagingSegment}/{page}/";
}
