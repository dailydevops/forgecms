namespace NetEvolve.ForgeCMS.Search;

/// <summary>Options of the public search page; see <see cref="ForgeCmsOptions.Search"/>.</summary>
public sealed class SearchOptions
{
    /// <summary>
    /// Gets or sets a value indicating whether the search page and the search form exist. The default is
    /// <see langword="true"/>. A site without a registered <c>SearchResults</c> component has no search page either way.
    /// </summary>
    public bool Enabled { get; set; } = true;

    /// <summary>
    /// Gets or sets the address of the search page. The default is <c>/search</c>. It starts with <c>/</c>, has no trailing
    /// slash, consists of segments of <c>a-z</c>, <c>0-9</c>, <c>.</c>, <c>_</c> and <c>-</c> (none starting with a dot), is at
    /// most 200 characters long and lies on no reserved prefix; anything else stops the start. On a site with several
    /// languages the address is that of the default language: the same address with a language prefix is unknown.
    /// </summary>
    public string Address { get; set; } = "/search";
}
