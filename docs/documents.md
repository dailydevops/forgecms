# Documents

A **document** is a response without the site layout: an XML sitemap, an Atom or RSS feed, a `robots.txt`. It has a fixed address, one of four content types and a slot that renders it. This page describes the infrastructure. The core ships four of them: `/feed.xml`, `/rss.xml`, `/sitemap.xml` (see [Feeds and sitemap](#feeds-and-sitemap)) and `/robots.txt` (see [robots.txt](#robotstxt)).

The registry of documents is internal to the core. A host changes the look of a document by replacing the slot component, like every other slot (see [Templates](templates.md)); a plugin can register its own documents (see [Documents from plugins](#documents-from-plugins)). A host cannot open a new address.

## Rules

| Rule | Behavior |
| --- | --- |
| Address | Starts with `/`, no trailing slash. Every segment consists of `a-z`, `0-9`, `.`, `_` and `-` and does not start with a dot. The last segment ends with `.xml` or `.txt` after a name (`/sitemap.xml`, `/feeds/all.xml`, `/robots.txt`). |
| Content type | `application/xml`, `application/atom+xml`, `application/rss+xml` or `text/plain`, always with `charset=utf-8`. |
| Slot | The slot type is resolved by the template registry. A theme or host replacement keeps working. A slot without a component answers `404` (and is skipped in the export). |
| Exact match | Only the registered address. `/Sitemap.xml`, `/sitemap.xml/` and every other form answer `404`; a query string is ignored and never part of a cache key. |
| Real content wins | The route index is asked first. Only when it knows nothing at the address, the document is served. Published content at the address is served instead (the order of the rules: real content, moved permalink addresses, aliases, tag and category pages and overviews, paging; documents come after all of them; so a page, a page-local file, an alias, an overview or a term page or overview wins), and one warning in the log names the address and the file. The same situation is a `DocumentShadowed` entry in the [diagnostics](diagnostics.md), evaluated after every index rebuild and removed when the content is gone. |
| Drafts | A draft does not count for the public: it gets the document. A visitor whom the item-aware `IPreviewAuthorizer` permits to preview exactly that draft gets the draft, with the usual preview headers (`Cache-Control: no-store, private`), as at every other address. A signed-in visitor without that right gets the document. The export never writes the draft. |
| Errors at start | An address that breaks the pattern, or lies on a reserved prefix (`/media`, `/_content` and the other fixed and host prefixes), stops the start with an options validation error. Registering the same address twice in the core: the later registration wins. A plugin document never replaces another document, see [Documents from plugins](#documents-from-plugins). |

## Documents from plugins

A plugin registers a document with `IForgePluginBuilder.AddDocument<TSlot, TComponent, TModel>(address, contentType, createModel)`, for example `/llms.txt`:

```csharp
plugin.AddDocument<LlmsSlot, DefaultLlms, LlmsModel>(
    "/llms.txt",
    ForgeDocumentContentType.Text,
    static async (sp, ct) => await LlmsModel.CreateAsync(sp.GetRequiredService<IContentRouteIndex>(), ct)
);
```

| Rule | Behavior |
| --- | --- |
| Address | The rules above, checked when the plugin is added (an invalid address throws `ArgumentException`). Any address they allow, including the root (`/llms.txt`). |
| Content type | `ForgeDocumentContentType`: `Xml`, `Atom`, `Rss` or `Text`, the same closed list as the core. `text/html` is not expressible. |
| Slot | `TSlot` derives from `ForgeTemplate<TModel>` and is a slot of the plugin's assembly or an optional slot. `AddDocument` implies `UseTemplate<TSlot, TComponent>()`; one plugin may register several documents on one slot (the same slot with the same component is not an error). A host replaces the component with `ReplaceTemplate` like any slot. |
| Model | `createModel` runs for every render with the request services. To enumerate pages read `IContentRouteIndex`; it never lists a draft as public content. |
| Collisions | A plugin document that lies on the address of a core document, of a document of the host or of another plugin stops the start with an options validation error that names the plugin(s). The core keeps "later registration wins" for its own and the host's documents; a plugin never silently replaces anything. There is no switch to turn a plugin document off. |
| Real content | As for core documents: published content at the address wins at run time. The warning in the log and the `DocumentShadowed` diagnostic name the owning plugin. |
| Output bound | The rendered output is limited to 16 MiB, the bound of the [static export](static-export.md). A larger document answers `500` (not cached) and logs an error; the export reports it as failed. The bound applies to every document and, in the same way, to every HTML page and list (the rendered page before dynamic slots are filled; the export checks the filled file again). |

Serving, caching, the `ETag`, the export and the shadow rules are the same as for the documents of the core.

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

- Entries, in this fixed order: the home page `/` (only if it answers, that is, a published page or an overview lies there; a site with no address at all still names `/`, because the protocol requires one entry), the overview of every collection, the first page of every section overview (such as `/docs/guide/`; per collection sorted by folder, only what the running site serves as an overview, the same enumeration as the [static export](static-export.md)), every published item with a public address (collection by collection, in the order of the index), the tag and category overviews and the first page of every tag and category. Drafts, aliases, redirects, files, following pages (`/page/2/`) and the documents themselves never appear. An address appears once.
- Several languages: the default language comes completely as above, then every further language in the configured order with the same structure (its start page where it has one of its own, its overviews, its section overviews, its items, its term overviews and term pages, its author overview and author pages), each under its prefix. One plain entry per language version; there are no `xhtml:link` alternates (the relation stays in the page head as `hreflang`). Fallback pages are never listed. The bound below counts all languages together, so a cut drops the later languages first. A site with one language gains the section overview entries only. An author page of a language other than the default is listed only if the author has a published post or a published profile of their own in that language, the author overview only if the language has such an author; the sitemap names exactly what the running site serves.
- `lastmod`: the front matter key `updated` when it is a valid date, else `date`, else none. The file time is never used.
- Bounds: at most 50,000 addresses; enumeration stops when the bound is reached. The rest is left out and `SitemapTruncated` is reported in the [diagnostics](diagnostics.md) and the log (a sitemap index is a follow-up). An address longer than 2,048 characters is left out with one warning in the log.
- `robots.txt` names the sitemap, see [below](#robotstxt).

## robots.txt

The core serves `/robots.txt` as a document through the replaceable slot `RobotsTemplate` (model `RobotsModel`). It is **on by default**; `ForgeCmsOptions.Robots.Enabled = false` removes the document (the address answers 404, plugins' rules are not read, the static export writes no file). The value is read when the host starts.

- **Default content** (no plugin): the single line `Sitemap: <baseUrl>/sitemap.xml`. The address is built from the configured `baseUrl` of the site, never from the request, so a forged `Host` header changes nothing. A `baseUrl` with a base path keeps the path (`https://example.test/blog/sitemap.xml`), but `robots.txt` is valid only at the root of a host (RFC 9309, section 2.3); on such a site the file is not found by crawlers. A sitemap address longer than 2,048 characters or not printable ASCII is left out with a warning in the log. Plugins cannot add further sitemap lines.
- **Plugin rules** are data: a plugin calls `AddRobotsGroup(userAgent, rules)` with `RobotsRule(RobotsRuleKind.Allow | Disallow, path)` (see [Plugins](plugins.md#robotstxt-rules)). The core checks, merges and limits them; plugins cannot write raw lines or comments.
- **Merge:** plugins in the order of their names (ordinal), then registration order. Groups of the same user agent, ignoring case, become one group (the first spelling is kept); a rule that stands twice in a merged group is written once. Groups come in the order of their first appearance, each followed by an empty line; the `Sitemap` line is last.
- **Checks:** a user agent has 1 to 64 characters from `A-Za-z0-9._*-`. A path has 1 to 200 printable ASCII characters (`!` to `~`), starts with `/` or `*` and contains no `#`. Anything else is dropped and reported as `RobotsRuleInvalid` (plugin and reason) in the [diagnostics](diagnostics.md) and the log; the start never stops. A `*` path is accepted as it is (many crawlers read `*` as "everything").
- **Limits:** at most 20 groups, 50 rules per group and 100 rules in total. The surplus, in merge order, is dropped and reported as `RobotsRulesTruncated` with the limit. With these limits and the address bound above the file cannot exceed 32 KiB, which is far below the 500 KiB that RFC 9309 (section 2.5) asks crawlers to read at least.
- **Output:** LF line endings, UTF-8 without a byte order mark, one directive per line (`User-agent:`, `Allow:`, `Disallow:`, `Sitemap:`), nothing else. The values are written as they are, not HTML-encoded (a path may contain `&`). Content type `text/plain; charset=utf-8`; cache, `ETag` and security headers as for the other documents; the core sends no `X-Robots-Tag`.
- **One file per host:** the file is the same for every language of a multilingual site and exists only at `/robots.txt` (a language prefix such as `/de/robots.txt` is not served).
- **Content and drafts:** published content at `/robots.txt` hides the document, with the usual `DocumentShadowed` warning; a draft does not.
- **A static file in the web root hides the document.** A `robots.txt` in the web root of the host (`wwwroot`) is delivered by the web server before the core sees the request, so the core document is dead. The core checks once at start, logs a warning and reports `RobotsFileHidden` (file and address). A file added later is not noticed until the next start. The [static export](static-export.md) skips the document in that case.

## Static export

Documents are written last under their address as the file name, never over a file that is already written; see [Static export](static-export.md#what-is-written).
