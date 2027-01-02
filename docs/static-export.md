# Static export

`ExportForgeCmsAsync` writes the published site as static files that any static web host can serve. The export reads the same stores and renders the same pages as the running site.

```csharp
var result = await app.ExportForgeCmsAsync("/var/www/site-export", overwrite: false);
Console.WriteLine($"{result.Exported.Count} exported, {result.Skipped.Count} skipped, {result.Failed.Count} failed");
```

`app` is the built `WebApplication` (after `Build()`, with the pipeline mapped; the export needs the endpoints of `MapStaticAssets()` for the theme files). The method returns an `ExportResult` with three lists of addresses: `Exported`, `Skipped` (left out on purpose) and `Failed`. The sample host does not call it; you add the call to your own host, for example behind a command-line switch.

## What is written

- Every published page and every overview, as `<address>/index.html` below the output directory (`/about` becomes `about/index.html`, the root `index.html`). Only publicly listed items count for the overview pages, as on the running site, so the export writes exactly the overview pages the site serves. Follow-up pages of an overview are written for `paging: path` (`blog/page/2/index.html`). A collection that pages with a query string (`paging: query`) exports its first page only; the follow-up pages are skipped with a warning.
- The overviews of tags and categories (`tags/index.html`, `categories/index.html`), every term page and its following pages (`tags/dotnet/page/2/index.html`), exactly the addresses the site serves: a term that only drafts carry is not written, and an address that real content owns holds that content. A following page that real content owns is skipped (listed in `Skipped`). Terms use `ForgeCmsOptions.TermPageSize`.
- The overview of authors (`authors/index.html`), every author page and its following pages (`authors/jane-doe/page/2/index.html`); a draft profile and an address that real content owns are not written. The page size is `TermPageSize`.
- One small page per [alias](content.md#aliases) of a published page, at `<alias>/index.html` (`/old` becomes `old/index.html`), written last: an alias page never overwrites a page or file that is already written (such an alias is skipped and listed in `Skipped`). A static site cannot send `301`, so the page uses `<meta http-equiv="refresh" content="0; url=...">`, a `<link rel="canonical">` and a visible link to the target. The target is always an address of the same site; the refresh and the visible link use it site-relative, the canonical link is absolute: the `baseUrl` of the site (including a base path such as `https://example.org/base/`, with or without a trailing slash) followed by the target. Everything is percent-encoded per segment like page addresses and then HTML-encoded, and the page has no script and no style. Aliases of drafts are neither written nor named in the result.
- The [documents](documents.md) of the core (for example a sitemap) and of plugins (for example `/llms.txt`), after everything else, under their address as the file name: `/sitemap.xml` becomes `sitemap.xml`, `/feeds/all.xml` becomes `feeds/all.xml`. A document never overwrites a file that is already written and never takes the place of content: published content at its address wins (the document is skipped, listed in `Skipped`, with a warning that names the address and the content), a draft does not count. A document that fails to render is listed in `Failed`; a document whose slot has no component is skipped. `/robots.txt` is written like any other document (the same bytes the server answers; no file when `Robots.Enabled` is `false`), except that it is skipped, with a warning, when the web root of the host holds a `robots.txt` file, which would hide it on the running site as well.
- A site with several languages: besides the default language every further language is written under its prefix (`de/about/index.html`): its pages, overviews with their following pages, section overviews, and term overviews and term pages with their following pages, and the author overview and author pages with their following pages (`de/authors/jane-doe/index.html`). Where a language has no published translation of a published page of the default language and `site.missingTranslation` is `fallback`, the page of the default language is written at the prefixed address (`de/contact/index.html`), by the same rules and with the same bytes as the running site (see [Serving languages](content.md#serving-languages)); a draft translation counts as missing and is never written or named. With `notFound` no fallback page is written. The page-local files of a published default page are written under the prefix too, unless the language has a file of its own at that address (the language wins); the files beside a draft are not written. Overviews, term pages and author pages have no fallback. An author page of a language other than the default is written only if the author has a published post or a published profile of their own in that language, and the author overview of the language only if it has such an author; this is exactly what the running site serves. Feeds, the sitemap and `robots.txt` stay without a prefix. The output of a site with one language is unchanged.
- The files below `/media` and the page-local files of published pages, at the addresses the site serves them at, read only through the asset store.
- The files of the theme below `/_content`, at their plain and their fingerprinted addresses, taken from the endpoints of `MapStaticAssets()`. A host without them gets one warning.

## What is not written

- Drafts, redirects and the error page.
- Assets that the site would not show inline, and files that a static host would run or read as configuration. That includes names ending in `.html .htm .xhtml .xht .shtml .mht .mhtml .svg .svgz .xml .xsl .xslt .js .mjs .css .wasm .swf .hta`, dot files, `_headers`, `_redirects` and `web.config`, whatever media type the store holds for them. Such a file is skipped and listed in `Skipped`. (The default theme's own stylesheet and scripts are the exception and are written; they are handled separately from your content.) The one exception is a core document: its address was checked at registration (only `.xml` and `.txt`), so it is written as `sitemap.xml`; `_headers`, `_redirects` and `web.config` can never be a document.
- Nothing larger than 16 MB (16 × 1024 × 1024 bytes) per file: a page or file above the limit is listed in `Failed`.
- A page that fails to render is listed in `Failed` and the export goes on.

The alias pages are plain HTML and need no header. A `Content-Security-Policy` with `default-src 'self'` (the default of the running site) does not restrict a meta refresh or a link, because a navigation is not governed by the fetch directives; `form-action`, `base-uri` and the others do not apply, since the page has no form, no `<base>`, no script and no style. This was read from the policy the core builds, not tried in a browser. Headers are the host's on a static site; a policy that blocks navigation is the host's choice. A host that supports real redirects can generate them from the aliases itself.

The export is plain files only: it does not write a `_headers`, `_redirects` or server configuration. The security headers, redirects (`/docs` to `/docs/`) and the not-found page of the running site are for your static host to provide.

## Where it may write

The output directory is chosen by the operator and is checked before anything is written. It is refused (`ArgumentException`) when it:

- is, contains or lies inside the content root, the application directory (`AppContext.BaseDirectory`) or the content root path of the host (`IHostEnvironment.ContentRootPath`), or a directory announced through `IProtectedDirectoryProvider`;
- directly contains a `forgecms.yaml` (it looks like a content root);
- is a symbolic link or junction, or has one anywhere on its path (a link that points nowhere counts too). The export refuses such a directory instead of resolving it; the error names the linked path part. Parts of the path that do not exist yet are fine. Nothing written below the directory may be a symbolic link either. Relative paths are resolved against the current directory of the process as text, then checked the same way.

When the directory exists and has entries, the export refuses with an `InvalidOperationException` unless you pass `overwrite: true`. **Nothing is ever deleted**, also not with `overwrite`: old files that no longer belong to the site stay.

The export fails closed: if no `IProtectedDirectoryProvider` is registered (the flat-file store and the PostgreSQL content store register one) or one throws, it refuses to write.

## Run the export from the sample

The sample host (`samples/ForgeCMS.Sample`) shows how a host offers the export. It is a pattern a host may copy, not a library feature.

```bash
dotnet run --project samples/ForgeCMS.Sample -- --export <directory> [--overwrite]
```

A built but not started host has loaded nothing yet, so the export refreshes the route index first (the PostgreSQL store loads its site configuration then). Without an asset store no media and page-local files are copied.

With `--export` the host is built but not started: no port is opened and no hosted service (file watcher, hot reload, link checks) runs. It exports, prints `Export finished: <n> exported, <n> skipped, <n> failed.` followed by one `skipped:` or `failed:` line per entry (addresses, not machine paths), and ends. Warnings are logged on their own lines. `--overwrite` is the `overwrite` parameter. The environment is the one the process runs in; drafts are never exported, also in `Development`. The target rules above are the only ones that apply; the sample adds none.

| Exit code | Meaning |
| --- | --- |
| 0 | The export finished without failures |
| 2 | Invalid arguments (missing, empty or flag-like directory, a second `--export`, `--overwrite` without `--export`); nothing was written |
| 3 | The export refused the target; the message is on stderr and nothing was written |
| 4 | The export ran, but at least one page failed |

An unexpected error is not turned into a code: the process ends with the runtime's non-zero crash code.

## Verification

The rules above were read from the code. The example, the refusal of a non-empty directory, the refusal of a directory below the content root, and the exported file set (including the skipped `.svg` and `.js` files of `media/` and the written theme assets) were checked by running a host with the compiled templates and directive registration from [Templates](templates.md) and [Directives](directives.md).
