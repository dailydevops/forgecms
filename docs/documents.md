# Documents

A **document** is a response without the site layout: an XML sitemap, an Atom or RSS feed, a `robots.txt`. It has a fixed address, one of four content types and a slot that renders it. This page describes the infrastructure. No document ships yet; the sitemap and the feeds arrive with their own work packages.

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

## Static export

Documents are written last under their address as the file name, never over a file that is already written; see [Static export](static-export.md#what-is-written).
