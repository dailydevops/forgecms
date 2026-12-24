namespace NetEvolve.ForgeCMS.Abstractions.Routing;

using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>
/// Resolves a request path to content and the other way round: the address of a content item and the overview
/// address of a collection. The lookup rules (page, section overview, page-local asset, <c>{slug}</c> URLs,
/// cascade, <c>permalink</c>) live in the store that implements this contract; the core does not copy them.
/// </summary>
/// <remarks>
/// <para>
/// Request path: the already percent-decoded path as in <c>HttpRequest.Path</c>. It starts with <c>/</c> and has no
/// query or fragment. The index does not normalize anything: the string is compared ordinally and case-sensitively
/// against the routes it serves. Every string that is not exactly such a route resolves to
/// <see cref="RouteNotFound"/> without an exception. This includes empty strings, a missing leading slash, several
/// trailing slashes, empty segments, <c>.</c> and <c>..</c> segments, backslashes, encoded sequences (they are literal
/// characters), control characters and very long input. The index does not cut the extra slashes; the request
/// pipeline (<c>RouteResolver</c>) does that before it asks again: it answers <c>/about//</c> with a redirect to
/// <c>/about</c> when the cut address exists and with not found otherwise.
/// </para>
/// <para>
/// Canonical form: everything that is a folder ends with exactly one slash: a page from an <c>index.md</c>
/// (<c>/docs/guide/</c>) and every section overview or collection overview (<c>/docs/</c>, <c>/posts/</c>). A page
/// from a single file and a page-local file have no trailing slash (<c>/about</c>, <c>/posts/release-1-0</c>,
/// <c>/docs/guide/pic.png</c>). The root is <c>/</c>. The file decides the form, not the address: a permalink
/// does not change it. The index owns this rule. It resolves the canonical form to the page or overview and the other
/// form (<c>/docs/guide</c>, <c>/about/</c>) to a <see cref="RouteRedirect"/> that names the canonical form, so that
/// following it is always the last step; for an address that itself redirects (a derived address of a moved page),
/// both forms redirect to the same final target. A page-local file has no other form. Whether two files claim the
/// same URL is decided without regard to the form, so a single-file page and a folder page of one URL are ranked as
/// before. Paging addresses (<c>/posts/page/2</c>) are not routes of the index.
/// </para>
/// <para>
/// An implementation never derives a file system or database access from the raw string; it only looks the
/// string up in what it has indexed.
/// </para>
/// <para>
/// Route collisions: when more than one file claims a route (the same slug inside a <c>{slug}</c> collection,
/// or two collections producing the same route), the route resolves to <see cref="RouteNotFound"/> and none of
/// the files is served. The implementation reports the collision as a warning and keeps serving everything else.
/// </para>
/// <para>
/// Terms: besides content, the index serves the site-wide term addresses as <see cref="TermOverviewRoute"/>
/// (<c>/tags/</c>, <c>/categories/</c>, only when at least one term has a page) and <see cref="TermRoute"/>
/// (<c>/tags/&lt;slug&gt;/</c>, <c>/categories/&lt;slug&gt;/</c>); both end with a slash and the form without it is a
/// <see cref="RouteRedirect"/>. Real content at such an address wins: the term address is not served and indexing
/// warns (<c>TermAddressCollision</c>). Following pages (<c>/tags/&lt;slug&gt;/page/2/</c>) are not routes of the index.
/// </para>
/// <para>
/// Authors: besides content and terms, the index serves the author addresses as <see cref="AuthorOverviewRoute"/>
/// (<c>/authors/</c>, only when at least one author page is served) and <see cref="AuthorRoute"/>
/// (<c>/authors/&lt;id&gt;/</c>); both end with a slash and the form without it is a <see cref="RouteRedirect"/>. The
/// profiles are the Markdown files directly in the folder <c>authors</c> of the content root (a collection with that
/// folder is the same folder); they are never served as pages, listed, searched or exported as content. The rules are in
/// <see cref="AuthorMap"/>. Real content at an author address wins: the address is not served and indexing warns
/// (<c>AuthorAddressCollision</c>). Following pages (<c>/authors/&lt;id&gt;/page/2/</c>) are not routes of the index.
/// </para>
/// <para>
/// Global assets below <c>/media</c> are not resolved here.
/// </para>
/// <para>
/// Addresses: every address this contract returns (<see cref="ContentAddress.Address"/>,
/// <see cref="RouteRedirect.Target"/>, <see cref="GetOverviewAddressAsync"/>) is a site-relative request path in
/// its canonical form (see above): it starts with <c>/</c>, ends with a slash exactly when it names a folder, and has
/// no query, no fragment, no host.
/// </para>
/// <para>
/// Permalinks: the front matter key <c>permalink</c> of a page (its own value; a value inherited through
/// <c>cascade</c> does not count) moves the page to that address. A valid permalink is a string of at most 2048
/// characters that starts with exactly one <c>/</c>, has at most one trailing slash (<c>/start/</c> means the same
/// as <c>/start</c>; the form of the page follows from its file, not from the permalink; <c>//</c> or
/// <c>/start//</c> is invalid), no empty segment, no
/// <c>.</c> or <c>..</c> segment, no <c>?</c>, <c>#</c> or backslash, no control, format or white-space character,
/// no percent-encoded sequence (<c>%</c> followed by two hex digits, any case; write the character itself) and does
/// not start with a reserved prefix (<see cref="ReservedPrefixSet"/>: the fixed ones and the host's own, compared
/// per segment and case-insensitively; an index resolves the set from the service provider and falls back to
/// <see cref="ReservedPrefixSet.Default"/>). Because of these rules a permalink cannot name a host or a path outside the
/// site. An invalid permalink is ignored with a warning naming file and value; the page stays at its derived
/// address. For a page with a valid permalink, the permalink resolves to its <see cref="PageRoute"/> in the
/// canonical form of the page (a page from an <c>index.md</c> is at <c>&lt;permalink&gt;/</c>) and the address derived
/// from the file path resolves to <see cref="RouteRedirect"/> in both forms.
/// </para>
/// <para>
/// Page-local files follow the permalink: for a page with a valid permalink that is not voided by a collision, each
/// page-local file is served as <see cref="PageAssetRoute"/> at <c>&lt;permalink&gt;/&lt;file&gt;</c> (a permalink of
/// <c>/</c> places it at <c>/&lt;file&gt;</c>; this is where a browser resolves a relative reference on the page) with the draft flag of the page, and its derived address resolves to
/// <see cref="RouteRedirect"/> to that address with the same draft flag. The moved address is built only from the
/// validated permalink and the file name and must itself pass all permalink rules (no space, <c>?</c>, <c>#</c>,
/// control or percent-encoded sequence, no reserved prefix, at most 2048 characters). A file whose moved address
/// would violate a rule is not moved and not served at its derived address either; a warning names the file. A page
/// whose permalink is ignored or collided moves nothing.
/// </para>
/// <para>
/// Permalink collisions: when a permalink is also the permalink of another page, or equals the address of another
/// page, a section overview or a page-local asset, that address resolves to <see cref="RouteNotFound"/> and none of
/// the files claiming it is served there (the same rule as for duplicate routes). One warning names every file. The
/// pages whose permalink collided are not moved: they stay at their derived addresses and the derived addresses do
/// not redirect. A draft keeps its flag and its permalink takes part in collision detection, so that publishing it
/// later cannot silently change another page. The address of a moved page-local file takes part in the same way: when
/// it equals the address of another page, overview, file or permalink, that address resolves to
/// <see cref="RouteNotFound"/>, one warning names every file, and a file that lost is not served at its derived
/// address either; a page that claims the contested address with its permalink is not moved. The collision check compares against the derived addresses, not
/// against the addresses other pages reach through their own permalinks.
/// </para>
/// <para>
/// Aliases: the front matter key <c>aliases</c> of a page (its own value; a value inherited through <c>cascade</c>
/// does not count) lists old addresses. The value is a list of strings; a single string counts as a list of one. An
/// alias has the form of a permalink (see above; <c>/old</c> and <c>/old/</c> are the same alias and one is enough,
/// the form of the page does not change). A value that is not a string or a list of strings, and every invalid alias,
/// is ignored with a warning naming file and value (<c>InvalidAlias</c>); the page stays reachable. At most 32 aliases
/// of a page and 10,000 in total are used; the rest is ignored with a warning (<c>InvalidAlias</c>). Order of
/// evaluation: real content (a page, an overview, a page-local file) first, then the derived addresses of pages moved
/// by a permalink, then aliases, then paging. An alias that equals any existing address (served or contested) is dropped
/// with a warning naming file and value (<c>AliasCollision</c>); the existing address keeps working. When several
/// pages claim the same alias, the alias address resolves to <see cref="RouteNotFound"/> and one warning names all
/// files. An alias resolves to a <see cref="RouteRedirect"/> to the canonical address the declaring page is served
/// at (never to another redirect), with the draft flag of the page: an alias of a draft behaves like the draft itself.
/// The target is always the declaring page: an author cannot name a target. A page that is not served (a lost
/// collision) has no alias. Aliases of a draft take part in collision detection. The alias addresses are listed by
/// <see cref="GetAliasesAsync"/>.
/// </para>
/// <para>
/// Languages: a site with a language list (<see cref="SiteConfiguration.Languages"/>, at least two entries) has one
/// route table per language, all in this index; a site without a list or with one entry is a single-language site and
/// nothing below applies to it. The language of a file comes from its path: a file name suffix equal to a configured
/// tag (<c>about.de.md</c>, <c>index.de.md</c>, <c>_index.de.md</c>; the suffix is the last dotted part of the name,
/// compared ignoring case) or a language folder, the first segment of the path equal to a configured tag, directly
/// above the collection folder (<c>de/pages/about.md</c>). A marker counts only when it equals a configured language;
/// a file without a marker belongs to the default language. Both forms give the same address, the one a store author
/// sees is the language-neutral path (<c>pages/about.md</c>) plus the language. The default language has no address
/// prefix; every other language has <see cref="SiteLanguage.Prefix"/> as first segment (<c>/de/about</c>,
/// <c>/de/</c> for the root, <c>/de</c> redirects to <c>/de/</c>). Permalinks and aliases are language-relative: the
/// index adds the prefix, and writing it into a permalink is not necessary. The prefix of a language is not available
/// to the default language: an address of the default language (derived, permalink, alias) whose first segment equals
/// the prefix of another language is not served and reported (<c>LanguagePrefixCollision</c>). Collision and
/// ranking rules (duplicate routes, permalink and alias collisions, <c>index.md</c> over a single file) apply inside
/// one language only; files of different languages never collide. Section files (<c>_index.md</c>, cascade) apply to
/// their own language only. Every lookup below is exact per language: the index never falls back to another language;
/// serving the default page at a prefixed address is the core's decision
/// (<see cref="SiteConfiguration.MissingTranslation"/>), made with <see cref="GetLanguageVersionsAsync"/>. The members
/// without language (<see cref="GetOverviewAddressAsync"/>, <see cref="GetListedItemsAsync"/>) mean the
/// default language; <see cref="GetLocalizedOverviewAddressAsync"/> and <see cref="GetLocalizedListedItemsAsync"/> name one. <see cref="GetTermItemsAsync"/> and <see cref="GetTermsAsync"/> are the term members of the default language;
/// <see cref="GetLocalizedTermItemsAsync"/> and <see cref="GetLocalizedTermsAsync"/> name one. Terms are per language:
/// <c>/de/tags/&lt;slug&gt;/</c> lists German items only and a tag exists in a language when a published item of that
/// language carries it. Page-local files of a folder page are served in every language that has a page in that folder
/// (the suffix layout shares the folder: <c>/docs/guide/pic.png</c> and <c>/de/docs/guide/pic.png</c>); a file in a
/// language folder (<c>de/pages/docs/guide/pic.png</c>) is served for its own language only and wins over a shared file
/// of the same name. <see cref="ValidatePermalinkAsync"/> reports a permalink of the default language that starts with
/// the prefix of another language as invalid with the code <c>LanguagePrefixCollision</c>. A file whose suffix or folder looks like a language but names none is reported
/// (<c>UnknownLanguage</c>), a file with two different markers is ignored (<c>ConflictingLanguage</c>).
/// </para>
/// </remarks>
public interface IContentRouteIndex
{
    /// <summary>Resolves a request path.</summary>
    /// <param name="requestPath">The request path, see the remarks of <see cref="IContentRouteIndex"/>.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>What serves the path, or <see cref="RouteNotFound"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="requestPath"/> is <see langword="null"/>.</exception>
    ValueTask<RouteResolution> ResolveAsync(string requestPath, CancellationToken ct);

    /// <summary>Gets the public address of a content item.</summary>
    /// <param name="path">The content path of the item.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>
    /// The address (the validated permalink when the page has one) and the draft flag, or <see langword="null"/>
    /// when the item has no route: an unknown path, a file that is not a page or is ignored, or a route that is
    /// not served because of a collision.
    /// </returns>
    ValueTask<ContentAddress?> GetAddressAsync(ContentPath path, CancellationToken ct);

    /// <summary>Gets the overview address of a collection, the address of its root.</summary>
    /// <param name="collection">The name of the collection, compared ordinally and case-sensitively.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>
    /// The address of the collection root in its canonical form, for example <c>/posts/</c> (<c>/</c> for the site
    /// root), or <see langword="null"/> when no collection has that name. The address is that of the collection whether or not content is currently
    /// served there; for a <c>{path}</c> collection with a root <c>index.md</c> it is the address of that page.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="collection"/> is <see langword="null"/>.</exception>
    ValueTask<string?> GetOverviewAddressAsync(string collection, CancellationToken ct);

    /// <summary>
    /// Gets one page of the publicly listed items of an overview: the paths of the items in the requested order and
    /// the number of listed items over all pages. The index owns the visibility rules, so a caller that pages through
    /// this result never counts an item that a visitor cannot reach.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Publicly listed: the item is a page with a public address (<see cref="GetAddressAsync"/> does not return
    /// <see langword="null"/>; a route claimed by more than one file is not served and does not count), it is not a
    /// draft (its own <c>draft</c> flag or the <c>cascade</c> of a section above, exactly as <see cref="ContentAddress.IsDraft"/>
    /// tells: a page that sets <c>draft: false</c> itself is listed although a cascade says otherwise) and it belongs to
    /// <paramref name="collection"/>. A section file (<c>_index.md</c>) is never an item. An item with a permalink is
    /// listed; the path returned is that of its file, not its address.
    /// </para>
    /// <para>
    /// Folder: the same rule as <see cref="ContentQuery.Folder"/> of <see cref="IContentStore.QueryAsync"/>.
    /// <see langword="null"/> lists the whole collection (every depth); otherwise the items of the section overview of
    /// that folder (see <see cref="ContentQuery"/> for <c>{path}</c> and <c>{slug}</c> collections). A folder outside the
    /// collection lists nothing.
    /// </para>
    /// <para>
    /// Order: the sort rules of <see cref="IContentStore"/>, so that an overview without hidden items is ordered as
    /// the store orders it: ties by path (ordinal, ascending in both directions), items without a value for
    /// <c>Order</c> or <c>Date</c> last (ordered by path), titles compared ignoring case.
    /// </para>
    /// <para>
    /// A page beyond the last one has no paths but the real <see cref="ListedItems.TotalCount"/>; an unknown collection
    /// has no paths and a total of 0. The answer is relative to the index as it is now.
    /// </para>
    /// </remarks>
    /// <param name="collection">The name of the collection, compared ordinally and case-sensitively.</param>
    /// <param name="folder">The folder whose overview is listed, or <see langword="null"/> for the whole collection.</param>
    /// <param name="sort">The sort order, or <see langword="null"/> for <c>Order</c> ascending as in <see cref="ContentQuery"/>.</param>
    /// <param name="page">The 1-based page number.</param>
    /// <param name="pageSize">The page size, from 1 to 100 (<see cref="CollectionDefinition.MaxPageSize"/>).</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The paths of the requested page and the total number of listed items.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="collection"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="page"/> is less than 1, or <paramref name="pageSize"/> is outside 1 to 100.
    /// </exception>
    ValueTask<ListedItems> GetListedItemsAsync(
        string collection,
        ContentPath? folder,
        ContentSort? sort,
        int page,
        int pageSize,
        CancellationToken ct
    );

    /// <summary>
    /// Checks a permalink for a content item before it is saved, with the rules indexing applies: the form rules (see
    /// the remarks of <see cref="IContentRouteIndex"/>) and the collision with the address of another item. Nothing
    /// is changed and nothing is reported.
    /// </summary>
    /// <param name="path">The content path of the item that gets the permalink. An unknown path is a new item.</param>
    /// <param name="permalink">The permalink as written in the front matter.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>
    /// Valid, or the reason: <c>InvalidPermalink</c> for a form violation, <c>PermalinkCollision</c> when another
    /// item has that address as derived address, permalink, overview, page-local file or moved page-local file (the
    /// address <c>&lt;permalink&gt;/&lt;file&gt;</c> of a file of a page with a valid permalink). The current permalink or
    /// derived address of the item itself and its own moved files are not a collision. A trailing slash is ignored as in indexing. The addresses the page-local files of the item itself would get under the new permalink are compared by
    /// <see cref="GetProspectiveCollisionsAsync"/>. The answer
    /// is relative to the index as it is now: an item that is created at the same moment is not known.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="permalink"/> is <see langword="null"/>.</exception>
    ValueTask<PermalinkValidation> ValidatePermalinkAsync(ContentPath path, string permalink, CancellationToken ct);

    /// <summary>
    /// Computes the address an item would have after it is saved with the given permalink, with the rules of
    /// indexing (collection pattern, date prefix of a <c>{slug}</c> collection, <c>index.md</c> folder page with a
    /// trailing slash against a single-file page, the permalink when it is valid: the form follows the file). A pure
    /// computation: nothing is stored or indexed and the file system is not read, so it works for a path that does not
    /// exist yet. Path and permalink come from an editor form and are untrusted.
    /// </summary>
    /// <param name="path">The content path of the item, existing or new.</param>
    /// <param name="permalink">
    /// The permalink as it would be written in the front matter, or <see langword="null"/> for none. An invalid value
    /// (see the remarks of <see cref="IContentRouteIndex"/>) is ignored, as in indexing: the derived address is
    /// returned. A trailing slash is accepted. No exception is thrown for a malformed value.
    /// </param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>
    /// The address in its canonical form, or <see langword="null"/> when the path would not be served as a page: it
    /// lies outside every collection (the first collection whose folder contains it counts), is not a Markdown file,
    /// is ignored (a name or folder starting with <c>.</c>, a name starting with <c>_</c>) or is a section file
    /// (<c>_index.md</c>). The address says where the item would be, not that it would be served: another item may
    /// claim it too; <see cref="ValidatePermalinkAsync"/> tells. The index must compute the address for a path it
    /// already knows from the given permalink too, not from the stored one.
    /// </returns>
    ValueTask<string?> GetProspectiveAddressAsync(ContentPath path, string? permalink, CancellationToken ct);

    /// <summary>
    /// Finds the addresses an item would claim after it is saved with the given permalink that another item already
    /// serves or contests, with the rules of indexing: what <see cref="ValidatePermalinkAsync"/> does not cover.
    /// A pure computation: nothing is stored or indexed and the file system is not read. Path and permalink come from
    /// an editor form and are untrusted.
    /// </summary>
    /// <remarks>
    /// <para>
    /// First, the address the page has by its name alone (the derived address, as in
    /// <see cref="GetProspectiveAddressAsync"/> without a permalink), also when it is not a valid permalink form (a
    /// file name with a space); code <c>DuplicateRoute</c>. It is not reported when the valid permalink is the same
    /// address, because <see cref="ValidatePermalinkAsync"/> reports that.
    /// </para>
    /// <para>
    /// Second, when the item is a page from an <c>index.md</c> that has page-local files, the draft permalink is valid
    /// and neither it nor the derived address collides (otherwise the page moves nothing): the address
    /// <c>&lt;permalink&gt;/&lt;file&gt;</c> of each page-local file, code <c>PermalinkCollision</c>. A file whose moved
    /// address would violate the permalink rules is not moved and claims nothing (indexing warns about it, see the
    /// remarks of <see cref="IContentRouteIndex"/>); it is not reported here. The item's own addresses and files, as
    /// indexed now, are no collision. At most the first 256 page-local files in ordinal order of their names are
    /// compared; the rest are not.
    /// </para>
    /// <para>
    /// The answer is relative to the index as it is now: an item that is created at the same moment is not known.
    /// </para>
    /// </remarks>
    /// <param name="path">The content path of the item, existing or new.</param>
    /// <param name="permalink">
    /// The permalink as it would be written in the front matter, or <see langword="null"/> for none. An invalid value
    /// is ignored as in indexing. No exception is thrown for a malformed value.
    /// </param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>
    /// The collisions; empty when there are none, also when the path would not be served as a page (see
    /// <see cref="GetProspectiveAddressAsync"/>).
    /// </returns>
    ValueTask<IReadOnlyList<AddressCollision>> GetProspectiveCollisionsAsync(
        ContentPath path,
        string? permalink,
        CancellationToken ct
    );

    /// <summary>
    /// Finds the page-local files of an item that would not follow its permalink after it is saved, with the rules and
    /// the code path of indexing: the files for which indexing reports <c>AssetNotMoved</c> (a moved address that
    /// would violate the permalink rules, see the remarks of <see cref="IContentRouteIndex"/>). Such a file is not
    /// served at all. A pure computation: nothing is stored or indexed and the file system is not read. Path and
    /// permalink come from an editor form and are untrusted.
    /// </summary>
    /// <remarks>
    /// The item must be a page from an <c>index.md</c> with page-local files, the draft permalink must be valid and
    /// differ from the derived address, and neither may be contested by another item (otherwise the page moves nothing
    /// and nothing is reported), exactly the conditions under which
    /// <see cref="GetProspectiveCollisionsAsync"/> compares moved files. The answer does not depend on the stored
    /// permalink of the item: a draft that keeps it gets the same answer as indexing gives for the stored state. At
    /// most the first 256 page-local files in ordinal order of their names are looked at; the rest are not. The
    /// answer is relative to the index as it is now.
    /// </remarks>
    /// <param name="path">The content path of the item, existing or new.</param>
    /// <param name="permalink">
    /// The permalink as it would be written in the front matter, or <see langword="null"/> for none. An invalid value
    /// is ignored as in indexing. No exception is thrown for a malformed value.
    /// </param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The files that would not move, in ordinal order of their names; empty when there are none.</returns>
    ValueTask<IReadOnlyList<UnmovedFile>> GetProspectiveUnmovedFilesAsync(
        ContentPath path,
        string? permalink,
        CancellationToken ct
    );

    /// <summary>
    /// Gets one page of the published items of a tag or category and the number of items over all pages. The index owns
    /// the rules: the term address form and bounds, the merge of spellings and the visibility (see <see cref="TermMap"/>).
    /// </summary>
    /// <remarks>
    /// Listed are exactly the items that <see cref="GetListedItemsAsync"/> lists for some collection (a page with a public
    /// address that is not a draft), taken from the same set and never from a second rule: newest first, items without a
    /// date last, then by title. A term that only drafts or hidden items carry has no page. A term whose address is taken by real content (see
    /// <see cref="ResolveAsync"/>) is not served and has no listing. The answer is relative to the index as it is now.
    /// </remarks>
    /// <param name="kind">The kind of the term.</param>
    /// <param name="slug">The slug as it appears in the address, compared ordinally.</param>
    /// <param name="page">The 1-based page number.</param>
    /// <param name="pageSize">The page size, from 1 to 100.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>
    /// The display name and the requested page; a page beyond the last has no paths but the real total. <see langword="null"/>
    /// when the term has no published item or the slug is unknown.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="slug"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="page"/> is less than 1, or <paramref name="pageSize"/> is outside 1 to 100.
    /// </exception>
    ValueTask<TermListing?> GetTermItemsAsync(TermKind kind, string slug, int page, int pageSize, CancellationToken ct);

    /// <summary>
    /// Gets the terms of a kind that have a page: slug, display name and number of published items, by name ignoring case.
    /// A term that only drafts carry, and a term whose address real content owns, is missing.
    /// </summary>
    /// <param name="kind">The kind of the terms.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The terms; empty when there are none.</returns>
    ValueTask<IReadOnlyList<TermSummary>> GetTermsAsync(TermKind kind, CancellationToken ct);

    /// <summary>
    /// Lists every alias that is served, ordered by alias address (ordinal), for a static export that cannot send a
    /// redirect. Drafts are included with their flag; the caller decides.
    /// </summary>
    /// <remarks>
    /// This member is mandatory and has no default implementation: a store that does not implement it fails to compile
    /// instead of silently exporting no alias pages. The answer is relative to the index as it is now.
    /// </remarks>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The aliases that resolve to a <see cref="RouteRedirect"/>; empty when there are none.</returns>
    ValueTask<IReadOnlyList<AliasRoute>> GetAliasesAsync(CancellationToken ct);

    /// <summary>Gets the overview address of a collection in one language.</summary>
    /// <remarks>
    /// The address of the collection root with the prefix of the language: <c>/posts/</c> for the default language,
    /// <c>/de/posts/</c> for <c>de</c> (<c>/de/</c> for a collection at the site root). Like the member without a
    /// language it names the address whether or not content is currently served there.
    /// </remarks>
    /// <param name="collection">The name of the collection, compared ordinally and case-sensitively.</param>
    /// <param name="language">A <see cref="SiteLanguage.Tag"/>, compared ordinally.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The address, or <see langword="null"/> when no collection has that name or the site has no such language.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="collection"/> or <paramref name="language"/> is <see langword="null"/>.</exception>
    ValueTask<string?> GetLocalizedOverviewAddressAsync(string collection, string language, CancellationToken ct);

    /// <summary>
    /// Gets one page of the publicly listed items of an overview in one language: the rules of
    /// <see cref="GetListedItemsAsync"/> applied to the
    /// files of that language only. There is no mixed list.
    /// </summary>
    /// <param name="collection">The name of the collection, compared ordinally and case-sensitively.</param>
    /// <param name="language">A <see cref="SiteLanguage.Tag"/>, compared ordinally.</param>
    /// <param name="folder">The language-neutral folder whose overview is listed, or <see langword="null"/> for the whole collection.</param>
    /// <param name="sort">The sort order, or <see langword="null"/> for <c>Order</c> ascending.</param>
    /// <param name="page">The 1-based page number.</param>
    /// <param name="pageSize">The page size, from 1 to 100.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The paths of the requested page and the total; no paths and a total of 0 for an unknown collection or language.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="collection"/> or <paramref name="language"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="page"/> is less than 1, or <paramref name="pageSize"/> is outside 1 to 100.</exception>
    ValueTask<ListedItems> GetLocalizedListedItemsAsync(
        string collection,
        string language,
        ContentPath? folder,
        ContentSort? sort,
        int page,
        int pageSize,
        CancellationToken ct
    );

    /// <summary>
    /// Gets the language versions of the page served at an address: the page itself and its translations.
    /// </summary>
    /// <remarks>
    /// The versions of a page are the files with the same language-neutral path (<c>pages/about.md</c>,
    /// <c>pages/about.de.md</c> and <c>de/pages/about.md</c> belong together), each with the address it has in its own
    /// language (a permalink may differ per language). Every version that is served is listed, drafts with their
    /// flag; a file that is not served (lost collision, ignored) is not listed. Ordered as <see cref="SiteConfiguration.Languages"/>.
    /// The caller filters: the language switcher and <c>hreflang</c> take only versions that are not drafts, a draft
    /// translation counts as missing for visitors. A single-language site yields the one version.
    /// </remarks>
    /// <param name="address">The canonical address of a page in any language, including a language prefix.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The versions; empty when the address is not the address of a served page (an alias, a redirect, an overview, a term and an unknown address are not).</returns>
    /// <exception cref="ArgumentNullException"><paramref name="address"/> is <see langword="null"/>.</exception>
    ValueTask<IReadOnlyList<LanguageVersion>> GetLanguageVersionsAsync(string address, CancellationToken ct);

    /// <summary>
    /// Gets one page of the published items of a tag or category in one language: the rules of
    /// <see cref="GetTermItemsAsync"/> applied to the files of that language only.
    /// </summary>
    /// <param name="kind">The kind of the term.</param>
    /// <param name="language">A <see cref="SiteLanguage.Tag"/>, compared ordinally.</param>
    /// <param name="slug">The slug as it appears in the address, compared ordinally.</param>
    /// <param name="page">The 1-based page number.</param>
    /// <param name="pageSize">The page size, from 1 to 100.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The term and the requested page; <see langword="null"/> when the term has no published item in that language, the slug or the language is unknown.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="language"/> or <paramref name="slug"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="page"/> is less than 1, or <paramref name="pageSize"/> is outside 1 to 100.</exception>
    ValueTask<TermListing?> GetLocalizedTermItemsAsync(
        TermKind kind,
        string language,
        string slug,
        int page,
        int pageSize,
        CancellationToken ct
    );

    /// <summary>Gets the terms of a kind that have a page in one language, see <see cref="GetTermsAsync"/>.</summary>
    /// <param name="kind">The kind of the terms.</param>
    /// <param name="language">A <see cref="SiteLanguage.Tag"/>, compared ordinally.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The terms; empty when there are none or the language is unknown.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="language"/> is <see langword="null"/>.</exception>
    ValueTask<IReadOnlyList<TermSummary>> GetLocalizedTermsAsync(TermKind kind, string language, CancellationToken ct);

    /// <summary>
    /// Gets one page of the published items that name an author, and the author. The index owns the rules (see
    /// <see cref="AuthorMap"/>).
    /// </summary>
    /// <remarks>
    /// Listed are exactly the items that <see cref="GetListedItemsAsync"/> lists for some collection (a page with a public
    /// address that is not a draft), taken from the same set: newest first, items without a date last, then by title. A
    /// profile that is a draft, a scheduled one not yet due, invalid or whose address real content owns gives no listing,
    /// exactly like a profile that does not exist. An author without items has a listing with no items.
    /// </remarks>
    /// <param name="id">The identifier as it appears in the address, compared ordinally.</param>
    /// <param name="page">The 1-based page number.</param>
    /// <param name="pageSize">The page size, from 1 to 100.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The author and the requested page; <see langword="null"/> when the identifier is unknown.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="id"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="page"/> is less than 1, or <paramref name="pageSize"/> is outside 1 to 100.
    /// </exception>
    ValueTask<AuthorListing?> GetAuthorItemsAsync(string id, int page, int pageSize, CancellationToken ct);

    /// <summary>Gets the authors that have a page, by name ignoring case, then by identifier.</summary>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The authors with their published profile data and item count; empty when there are none.</returns>
    ValueTask<IReadOnlyList<AuthorSummary>> GetAuthorsAsync(CancellationToken ct);

    /// <summary>
    /// Gets one page of the items of an author in one language: the rules of <see cref="GetAuthorItemsAsync"/> applied
    /// to the files of that language. The profile is the one of that language, or the one of the default language when the
    /// language has none. In a language other than the default the author exists only with a published item or a published
    /// profile file of that language; otherwise the identifier is unknown.
    /// </summary>
    /// <param name="language">A <see cref="SiteLanguage.Tag"/>, compared ordinally.</param>
    /// <param name="id">The identifier as it appears in the address, compared ordinally.</param>
    /// <param name="page">The 1-based page number.</param>
    /// <param name="pageSize">The page size, from 1 to 100.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The author and the requested page; <see langword="null"/> when the identifier or the language is unknown.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="language"/> or <paramref name="id"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="page"/> is less than 1, or <paramref name="pageSize"/> is outside 1 to 100.</exception>
    ValueTask<AuthorListing?> GetLocalizedAuthorItemsAsync(
        string language,
        string id,
        int page,
        int pageSize,
        CancellationToken ct
    );

    /// <summary>
    /// Gets the authors that have a page in one language, see <see cref="GetAuthorsAsync"/>; in a language other than the
    /// default only authors with a published item or a published profile file of that language.
    /// </summary>
    /// <param name="language">A <see cref="SiteLanguage.Tag"/>, compared ordinally.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The authors; empty when there are none or the language is unknown.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="language"/> is <see langword="null"/>.</exception>
    ValueTask<IReadOnlyList<AuthorSummary>> GetLocalizedAuthorsAsync(string language, CancellationToken ct);

    /// <summary>
    /// Evaluates the <c>publishAt</c> of every page against the given instant and returns what changed. The index
    /// reads no clock: the caller names the instant. Until the first call a page with a valid <c>publishAt</c> is
    /// hidden like a draft; after a call a page is visible when its instant is at or before <paramref name="at"/>.
    /// </summary>
    /// <remarks>
    /// <c>publishAt</c> takes effect only with <c>draft: false</c> and is read from the front matter of the page itself,
    /// never from a <c>cascade</c>; a <c>draft: true</c> from a cascade still wins. Before its instant a page is flagged
    /// as a draft in every result (routes, addresses, aliases, listings, terms, language versions, page-local files).
    /// A value that is not valid (<see cref="PublishAtRules.TryParse"/>) hides the page like a draft and is reported
    /// (<c>InvalidPublishAt</c>). <see cref="ReEvaluation.Changed"/> names the pages whose visibility differs from
    /// what the previous call returned, in both directions; the first call compares with the state at construction.
    /// </remarks>
    /// <param name="at">The instant to evaluate against.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The changed pages and the next instant at which a page becomes visible.</returns>
    ValueTask<ReEvaluation> ReEvaluateAsync(DateTimeOffset at, CancellationToken cancellationToken);

    /// <summary>
    /// Brings the index up to date with the content store now, instead of waiting for the next file watcher pass. The
    /// save and delete commands call it before they publish <c>ContentChanged</c>, so that a handler of the event sees
    /// the change in every answer of this contract. It keeps the instant of the last <see cref="ReEvaluateAsync"/>.
    /// </summary>
    /// <remarks>
    /// A failed refresh throws and leaves the old state in place; the caller decides how to go on. An index that
    /// always reads the store at the time of the call completes without work. When a refresh fails, the core reports
    /// <c>RouteIndexRefreshFailed</c> to the diagnostics sink under the owner <c>core.refresh</c>; an implementation that
    /// keeps an index clears those entries after every successful build with <c>ReplaceAll("core.refresh", [])</c>.
    /// </remarks>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that completes when the index reflects the store.</returns>
    ValueTask RefreshAsync(CancellationToken cancellationToken);
}
