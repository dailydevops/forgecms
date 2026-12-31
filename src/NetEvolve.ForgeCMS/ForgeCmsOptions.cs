namespace NetEvolve.ForgeCMS;

using NetEvolve.ForgeCMS.Audit;
using NetEvolve.ForgeCMS.ExternalLinks;
using NetEvolve.ForgeCMS.Import;
using NetEvolve.ForgeCMS.Metrics;
using NetEvolve.ForgeCMS.Robots;
using NetEvolve.ForgeCMS.Search;
using NetEvolve.ForgeCMS.StaticOnDemand;
using NetEvolve.ForgeCMS.Uploads;

/// <summary>Options of the ForgeCMS core.</summary>
public sealed class ForgeCmsOptions
{
    /// <summary>Gets or sets a value indicating whether raw HTML in Markdown is escaped instead of rendered. The default is <see langword="false"/>.</summary>
    public bool DisableHtml { get; set; }

    /// <summary>
    /// Gets or sets how long a rendered page stays in the page cache, or <see langword="null"/> (the default) to keep it
    /// until a change event invalidates it. A value that is not positive disables the page cache.
    /// </summary>
    public TimeSpan? PageCacheDuration { get; set; }

    /// <summary>
    /// Gets or sets the <c>max-age</c> of the <c>Cache-Control</c> header of rendered pages. The default is zero:
    /// <c>public, max-age=0, must-revalidate</c> together with an <c>ETag</c>, so clients revalidate on every request.
    /// A negative value counts as zero.
    /// </summary>
    public TimeSpan ClientCacheMaxAge { get; set; }

    /// <summary>
    /// Gets or sets the <c>max-age</c> of the <c>Cache-Control</c> header of delivered assets. The default is zero:
    /// <c>public, max-age=0, must-revalidate</c> together with an <c>ETag</c>. A negative value counts as zero.
    /// </summary>
    public TimeSpan AssetCacheMaxAge { get; set; }

    /// <summary>
    /// Gets the request path prefixes of the host (for example <c>/api</c>) that ForgeCMS never renders, in addition to the
    /// fixed <c>/media</c>, <c>/_framework</c>, <c>/_content</c> and <c>/_blazor</c>. An entry starts with <c>/</c>, has no
    /// trailing slash and is not the root; an invalid entry is ignored with a warning. Prefixes are compared per segment and
    /// case-insensitively. The admin area needs no entry. At most 64 entries of at most 2048 characters are accepted, no
    /// entry contains <c>//</c>, <c>?</c> or <c>#</c>. The list is read once when the host starts; a later change has no effect.
    /// A permalink at or below such a prefix is ignored like any invalid permalink (see <c>ReservedPrefixSet</c>).
    /// </summary>
    public IList<string> ReservedPrefixes { get; } = [];

    /// <summary>
    /// Gets or sets whether the browser reloads a page when content changes. <see langword="null"/> (the default) means
    /// on in <c>Development</c>. Outside <c>Development</c> the feature does not exist: the value is ignored (forced off,
    /// with a warning when it is <see langword="true"/>), neither the endpoint nor the script is available.
    /// </summary>
    public bool? EnableHotReload { get; set; }

    /// <summary>
    /// Gets or sets the number of items on one page of a tag or category page (<c>/tags/dotnet/</c>). The default is 10. A
    /// value below 1 counts as 1 and a value above 100 as 100.
    /// </summary>
    public int TermPageSize { get; set; } = 10;

    /// <summary>
    /// Gets or sets the number of entries of the site-wide feeds (<c>/feed.xml</c> and <c>/rss.xml</c>): the newest published
    /// items of all collections. The default is 20. A value outside 1 to 100 stops the start.
    /// </summary>
    public int FeedEntryCount { get; set; } = 20;

    /// <summary>
    /// Gets the options of the external link check, an optional background service that reports broken external links as
    /// content diagnostics. It is off by default; see <see cref="ExternalLinkCheckOptions"/>.
    /// </summary>
    public ExternalLinkCheckOptions ExternalLinkCheck { get; } = new();

    /// <summary>
    /// Gets the options of static on demand, which stores rendered public pages as files below a directory and serves them
    /// as a second cache level. It is off by default; see <see cref="StaticOnDemandOptions"/>.
    /// </summary>
    public StaticOnDemandOptions StaticOnDemand { get; } = new();

    /// <summary>
    /// Gets the options of the upload check that every <c>SaveAsset</c> passes before the asset store; see
    /// <see cref="UploadOptions"/>.
    /// </summary>
    public UploadOptions Uploads { get; } = new();

    /// <summary>Gets the options of the import framework; see <see cref="ImportOptions"/>.</summary>
    public ImportOptions Import { get; } = new();

    /// <summary>
    /// Gets the options of the public search page, an address (default <c>/search</c>) that the core renders in the site
    /// layout through the <c>SearchResults</c> slot, and of the search form of every page; see <see cref="SearchOptions"/>.
    /// An invalid address stops the start.
    /// </summary>
    public SearchOptions Search { get; } = new();

    /// <summary>Gets the options of the audit log; see <see cref="AuditOptions"/>.</summary>
    public AuditOptions Audit { get; } = new();

    /// <summary>Gets the options of the page view counters; see <see cref="MetricsOptions"/>.</summary>
    public MetricsOptions Metrics { get; } = new();

    /// <summary>Gets the options of the <c>/robots.txt</c> document; see <see cref="RobotsOptions"/>.</summary>
    public RobotsOptions Robots { get; } = new();
}
