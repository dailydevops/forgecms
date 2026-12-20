namespace NetEvolve.ForgeCMS.Abstractions.Diagnostics;

/// <summary>The fixed codes of <see cref="ContentDiagnosticEntry.Code"/>.</summary>
public static class ContentDiagnosticCodes
{
    /// <summary>The front matter is invalid or a typed key has the wrong type; the file is skipped.</summary>
    public const string InvalidFrontMatter = "InvalidFrontMatter";

    /// <summary>A file lost against another file, or is not part of the lookup; it is not served.</summary>
    public const string IgnoredFile = "IgnoredFile";

    /// <summary>Several files claim the same address; none of them is served there.</summary>
    public const string DuplicateRoute = "DuplicateRoute";

    /// <summary>A <c>permalink</c> is invalid and ignored.</summary>
    public const string InvalidPermalink = "InvalidPermalink";

    /// <summary>A permalink or the address of a moved file collides with another address; it is not served.</summary>
    public const string PermalinkCollision = "PermalinkCollision";

    /// <summary>An <c>aliases</c> value is invalid, or beyond the limits, and is ignored; the page stays reachable.</summary>
    public const string InvalidAlias = "InvalidAlias";

    /// <summary>An alias equals an existing address or is claimed by several pages; it is not served as an alias.</summary>
    public const string AliasCollision = "AliasCollision";

    /// <summary>The <c>publishAt</c> of a page is not a valid ISO 8601 date or time; the page stays hidden like a draft.</summary>
    public const string InvalidPublishAt = "InvalidPublishAt";

    /// <summary>A page has <c>status: review</c> but <c>draft: false</c>; the page is published and the status is ignored.</summary>
    public const string ReviewStatusContradiction = "ReviewStatusContradiction";

    /// <summary>A page-local file cannot follow the permalink of its page and is not served.</summary>
    public const string AssetNotMoved = "AssetNotMoved";

    /// <summary>A symbolic link below the content root; it is ignored.</summary>
    public const string SymbolicLink = "SymbolicLink";

    /// <summary>A configured collection folder does not exist.</summary>
    public const string MissingFolder = "MissingFolder";

    /// <summary>A file cannot be read.</summary>
    public const string Unreadable = "Unreadable";

    /// <summary>A file name is not a valid content path.</summary>
    public const string InvalidPath = "InvalidPath";

    /// <summary>A content file was saved or deleted, but the route index could not be refreshed afterwards.</summary>
    public const string RouteIndexRefreshFailed = "RouteIndexRefreshFailed";

    /// <summary>The link check stopped early for one document: its body was cut or it has too many links.</summary>
    public const string LinkCheckLimit = "LinkCheckLimit";

    /// <summary>An internal link in Markdown or raw HTML does not resolve to a page.</summary>
    public const string BrokenInternalLink = "BrokenInternalLink";

    /// <summary>An image or a link to a file in Markdown or raw HTML does not resolve to an asset.</summary>
    public const string BrokenAssetReference = "BrokenAssetReference";

    /// <summary>A Markdown directive is not registered and is rendered as text.</summary>
    public const string UnknownDirective = "UnknownDirective";

    /// <summary>The <c>slot</c> of a page is not a known content slot; the default is used.</summary>
    public const string UnknownSlot = "UnknownSlot";

    /// <summary>A page exceeds the directive limits; the rest is rendered as text.</summary>
    public const string DirectiveLimit = "DirectiveLimit";

    /// <summary>A tag or category in the front matter is not usable (empty address form, too long, wrong shape); it is ignored.</summary>
    public const string InvalidTerm = "InvalidTerm";

    /// <summary>Two spellings of a tag or category give the same address; they are merged into one term.</summary>
    public const string TermSpellingCollision = "TermSpellingCollision";

    /// <summary>A page or the site has more tags or categories than allowed; the rest is ignored.</summary>
    public const string TermLimitExceeded = "TermLimitExceeded";

    /// <summary>Real content lies at the address of a term page or a term overview; the term address is not served.</summary>
    public const string TermAddressCollision = "TermAddressCollision";

    /// <summary>An author profile file is not usable (no valid identifier, no name, a duplicate identifier) or one of its optional fields is invalid; the profile or the field is ignored.</summary>
    public const string InvalidAuthorProfile = "InvalidAuthorProfile";

    /// <summary>The <c>authors</c> value of a page is not a text or a list of texts, or an entry is not a valid author identifier; it is ignored.</summary>
    public const string InvalidAuthor = "InvalidAuthor";

    /// <summary>The <c>authors</c> of a page name an identifier that has no author profile; it is ignored.</summary>
    public const string UnknownAuthor = "UnknownAuthor";

    /// <summary>A link of an author profile is not a usable <c>http</c> or <c>https</c> link or exceeds a limit; the link is ignored.</summary>
    public const string InvalidAuthorLink = "InvalidAuthorLink";

    /// <summary>A page names more authors than allowed or the site has more author profiles than allowed; the rest is ignored.</summary>
    public const string AuthorLimitExceeded = "AuthorLimitExceeded";

    /// <summary>Real content lies at the address of an author page or of the author overview; the author address is not served.</summary>
    public const string AuthorAddressCollision = "AuthorAddressCollision";

    /// <summary>The stored <c>owner</c> of a file is not a valid subject identifier; the item reads as having no owner.</summary>
    public const string InvalidOwner = "InvalidOwner";

    /// <summary>The external link check found that an external link of published content answers <c>404</c> or <c>410</c>.</summary>
    public const string BrokenExternalLink = "BrokenExternalLink";

    /// <summary>The external link check could not reach an external link in two consecutive runs (network error, time-out, TLS failure, <c>5xx</c>, too many redirects).</summary>
    public const string UnreachableExternalLink = "UnreachableExternalLink";

    /// <summary>An external link is never requested because the rules do not allow it (for example an IP address as host or a non-public address); the reason is a fixed text.</summary>
    public const string BlockedExternalLink = "BlockedExternalLink";

    /// <summary>Published content (a page, a page-local file, an alias or an overview) lies at the address of a document and hides it; the content is served there.</summary>
    public const string DocumentShadowed = "DocumentShadowed";

    /// <summary>A companion file (<c>.meta.json</c>) of an asset is too large, not valid JSON, or has no <c>contentType</c> string; it is ignored.</summary>
    public const string InvalidCompanion = "InvalidCompanion";

    /// <summary>A companion file names a media type that is not on the allow-list; it is ignored.</summary>
    public const string DisallowedMediaType = "DisallowedMediaType";

    /// <summary>An audit entry could not be written to the audit log; the change itself went through. The entry goes to the application log.</summary>
    public const string AuditWriteFailed = "AuditWriteFailed";

    /// <summary>A monthly metrics file was damaged and set aside; counting continues from empty. One entry per month with a set-aside file, owner <c>metrics.store</c>.</summary>
    public const string MetricsFileDamaged = "MetricsFileDamaged";

    /// <summary>The site has more addresses than one sitemap may hold; <c>/sitemap.xml</c> lists the first ones only.</summary>
    public const string SitemapTruncated = "SitemapTruncated";

    /// <summary>Published content lies at the address of the search page and hides it; the content is served there and the search is off at that address.</summary>
    public const string SearchShadowed = "SearchShadowed";

    /// <summary>A published item exceeds a limit of the search index (too many documents, or a text, title or tag that is cut); it is searchable as far as the limit allows, or not at all for the document limit.</summary>
    public const string SearchLimitExceeded = "SearchLimitExceeded";

    /// <summary>A published item cannot be indexed (it cannot be read or parsed); it is not searchable until it is indexed again.</summary>
    public const string SearchIndexingFailed = "SearchIndexingFailed";

    /// <summary>The <c>showToc</c> of a page or post is not <see langword="true"/> or <see langword="false"/>; the page has no table of contents.</summary>
    public const string InvalidShowToc = "InvalidShowToc";

    /// <summary>The <c>series</c> or <c>seriesOrder</c> of a post is not valid; the post is in no series.</summary>
    public const string InvalidSeries = "InvalidSeries";

    /// <summary>A limit of the reading aids is exceeded: a collection is too large for series and previous/next, or a table of contents is cut.</summary>
    public const string ReadingAidsLimitExceeded = "ReadingAidsLimitExceeded";

    /// <summary>
    /// A file name suffix (<c>about.fr.md</c>) or a language folder above a collection folder (<c>fr/pages/about.md</c>)
    /// looks like a language marker but names no configured language. Only reported when the site has a language list.
    /// The file is served as before (the suffix stays part of the name; a language folder is not a collection folder).
    /// </summary>
    public const string UnknownLanguage = "UnknownLanguage";

    /// <summary>A file carries a language suffix and lies in a language folder of another language; it is ignored.</summary>
    public const string ConflictingLanguage = "ConflictingLanguage";

    /// <summary>
    /// An address of the default language starts with the prefix of another language (a derived address, a permalink
    /// or an alias), which the language owns; the address is not served in the default language.
    /// </summary>
    public const string LanguagePrefixCollision = "LanguagePrefixCollision";

    /// <summary>A user agent or a rule that a plugin contributed to <c>/robots.txt</c> is not valid; it is left out. The entry names the plugin and the reason.</summary>
    public const string RobotsRuleInvalid = "RobotsRuleInvalid";

    /// <summary>Plugins contributed more groups or rules to <c>/robots.txt</c> than a limit allows; the surplus is left out.</summary>
    public const string RobotsRulesTruncated = "RobotsRulesTruncated";

    /// <summary>A <c>robots.txt</c> file in the web root of the host is served before the core and hides the core document; the file is served, the document is not.</summary>
    public const string RobotsFileHidden = "RobotsFileHidden";

    /// <summary>The SEO plugin left an image out of the head: the <c>DefaultImage</c> option or the image of a page is not a usable address (absolute <c>http</c>/<c>https</c> or site-relative). Owner <c>plugin.seo</c>.</summary>
    public const string SeoImageInvalid = "SeoImageInvalid";
}
