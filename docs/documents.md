# Documents

A **document** is a response without the site layout: an XML sitemap, an Atom or RSS feed, a `robots.txt`. It has a fixed address, one of four content types and a slot that renders it. This page describes the infrastructure. The core ships three of them: `/feed.xml`, `/rss.xml` and `/sitemap.xml` (see [Feeds and sitemap](#feeds-and-sitemap)).

Documents are internal to the core. A host or plugin cannot open a new address; it changes the look of a document by replacing the slot component, like every other slot (see [Templates](templates.md)).

## Rules

| Rule | Behavior |
| --- | --- |
| Address | Starts with `/`, no trailing slash. Every segment consists of `a-z`, `0-9`, `.`, `_` and `-` and does not start with a dot. The last segment ends with `.xml` or `.txt` after a name (`/sitemap.xml`, `/feeds/all.xml`, `/robots.txt`). |
| Content type | `application/xml`, `application/atom+xml`, `application/rss+xml` or `text/plain`, always with `charset=utf-8`. |
| Slot | The slot type is resolved by the template registry. A theme or host replacement keeps working. A slot without a component answers `404` (and is skipped in the export). |
| Exact match | Only the registered address. `/Sitemap.xml`, `/sitemap.xml/` and every other form answer `404`; a query string is ignored and never part of a cache key. |
| Real content wins | The route index is asked first. Only when it knows nothing at the address, the document is served. Published content at the address is served instead (the order of the rules: real content, moved permalink addresses, aliases, tag and category pages and overviews, paging; documents come after all of them; so a page, a page-local file, an alias, an overview or a term page or overview wins), and one warning in the log names the address and the file. The same situation is a `DocumentShadowed` entry in the [diagnostics](diagnostics.md), evaluated after every index rebuild and removed when the content is gone. |
| Drafts | A draft does not count for the public: it gets the document. A visitor whom the item-aware `IPreviewAuthorizer` permits to preview exactly that draft gets the draft, with the usual preview headers (`Cache-Control: no-store, private`), as at every other address. A signed-in visitor without that right gets the document. The export never writes the draft. |
| Errors at start | An address that breaks the pattern, or lies on a reserved prefix (`/media`, `/_content` and the other fixed and host prefixes), stops the start with an options validation error. Registering the same address twice: the later registration wins. |

## What the response looks like

The same as a page: `GET` and `HEAD`, `405` with `Allow: GET, HEAD` for other methods, `Cache-Control: public, max-age=..., must-revalidate` (`ClientCacheMaxAge`), a strong `ETag` and `304` for `If-None-Match`, the [security headers](security.md). With a compression-enabled host the XML types and `text/plain` are compressed like pages (`Vary: Accept-Encoding`, weak `ETag`). A render error answers `500` with `no-store` and is never cached.

## Cache

One entry per registered address and environment; the key never contains the request path, query, host or a header, so a request can neither create an entry nor fill the cache with arbitrary addresses. Every content change (`ContentChanged`, also of a draft), every configuration change and every asset change removes the documents. `PageCacheDuration` applies as for pages.

## Writing a slot component

A document is rendered by `HtmlRenderer`, so a slot component is an ordinary Razor component.

- **XML.** Elements, attributes and text produce well-formed XML. Text is entity-encoded (`&amp;`, `&lt;`, `&quot;`, and non-ASCII characters as `&#xE4;`), which XML parsers read back as the original text. An element without content is written with an end tag (`<entry></entry>`); an element HTML calls void, such as Atom's `link`, is written self-closing (`<link href="..." />`). Both are well-formed. This was checked with an Atom-like test component. The XML declaration is not an element: emit it with `builder.AddMarkupContent(0, "<?xml version=\"1.0\" encoding=\"utf-8\"?>")` before the root element. The output has no byte order mark.
- **Text.** `HtmlRenderer` encodes text content, so a line feed in `AddContent` becomes `&#xA;`. A `text/plain` component must write its text with `AddMarkupContent` and clean every value it inserts itself (no line breaks inside a value, no control characters).
- **Absolute addresses.** Use the site's `BaseUrl` through the internal helper `AbsoluteUrls.Resolve(site, address)`; never build an address from the request.
- A document has no layout and no hot reload script; nothing is added around the slot output.

## Feeds and sitemap

| Address | Content type | Slot | Content |
| --- | --- | --- | --- |
| `/feed.xml` | Atom 1.0 | `FeedTemplate` (`Format` is `Atom`) | The newest items of the site. |
| `/rss.xml` | RSS 2.0 | `FeedTemplate` (`Format` is `Rss`) | The same items. |
| `/sitemap.xml` | sitemap protocol 0.9 | `SitemapTemplate` | The public addresses of the site. |

The core default components are plain C# render-tree components in the lowest template layer; replace them with `ReplaceTemplate` like any other slot. Every value (title, summary, address, date) is written as encoded text or attribute value, so hostile text stays text and the document stays well-formed; the only markup string is the fixed XML declaration. Which items appear is decided by the route index alone (the same rule as for overviews): drafts, items hidden by a cascade or a duplicate address, aliases, redirects, files and following pages never appear. Every address is built from the configured base address (`SiteConfiguration.BaseUrl`), never from the request. Content that lies at one of the three addresses wins, see above. A content change builds the documents anew (cache) and the static export writes them.

**Feeds.**

- Entries: the newest published items of all collections that have a public address and a `date`; an item without a date is not in a feed. The number is `ForgeCmsOptions.FeedEntryCount` (default 20, 1 to 100; another value stops the start). Order: `date` descending, then the address (ordinal).
- Feed-level values: the title is the site title, the language the site language, the author the site title; `updated` is the newest `date` among the entries (no clock), the Unix epoch for an empty feed. The id of the feed is its address, the id of an entry is its absolute address.
- Summary: only the front matter key `summary` (see [Content](content.md)), as plain text, at most 500 characters, cut at a text-element boundary; without it the entry has no summary. Nothing is derived from the body and no HTML is written.
- No author names, no e-mail addresses, no owner of an item. Only the default language. No feeds per collection or term yet; the feed links in the page head come with the SEO work.

**Sitemap.**

- Entries, in this fixed order: the home page `/`, the overview of every collection, the first page of every section overview (such as `/docs/guide/`; per collection sorted by folder, only what the running site serves as an overview, the same enumeration as the [static export](static-export.md)), every published item with a public address (collection by collection, in the order of the index), the tag and category overviews and the first page of every tag and category. Drafts, aliases, redirects, files, following pages (`/page/2/`) and the documents themselves never appear. An address appears once.
- Several languages: the default language comes completely as above, then every further language in the configured order with the same structure (its start page where it has one of its own, its overviews, its section overviews, its items, its term overviews and term pages, its author overview and author pages), each under its prefix. One plain entry per language version; there are no `xhtml:link` alternates (the relation stays in the page head as `hreflang`). Fallback pages are never listed. The bound below counts all languages together, so a cut drops the later languages first. A site with one language gains the section overview entries only. An author page of a language other than the default is listed only if the author has a published post or a published profile of their own in that language, the author overview only if the language has such an author; the sitemap names exactly what the running site serves.
- `lastmod`: the front matter key `updated` when it is a valid date, else `date`, else none. The file time is never used.
- Bounds: at most 50,000 addresses; enumeration stops when the bound is reached. The rest is left out and `SitemapTruncated` is reported in the [diagnostics](diagnostics.md) and the log (a sitemap index is a follow-up). An address longer than 2,048 characters is left out with one warning in the log.
- The `sitemap.xml` reference in `robots.txt` comes with the SEO work.

## Static export

Documents are written last under their address as the file name, never over a file that is already written; see [Static export](static-export.md#what-is-written).
