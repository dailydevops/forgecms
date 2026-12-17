# Static export

`ExportForgeCmsAsync` writes the published site as static files that any static web host can serve. The export reads the same stores and renders the same pages as the running site.

```csharp
var result = await app.ExportForgeCmsAsync("/var/www/site-export", overwrite: false);
Console.WriteLine($"{result.Exported.Count} exported, {result.Skipped.Count} skipped, {result.Failed.Count} failed");
```

`app` is the built `WebApplication` (after `Build()`, with the pipeline mapped; the export needs the endpoints of `MapStaticAssets()` for the theme files). The method returns an `ExportResult` with three lists of addresses: `Exported`, `Skipped` (left out on purpose) and `Failed`. The sample host does not call it; you add the call to your own host, for example behind a command-line switch.

## What is written

- Every published page and every overview, as `<address>/index.html` below the output directory (`/about` becomes `about/index.html`, the root `index.html`). Only publicly listed items count for the overview pages, as on the running site, so the export writes exactly the overview pages the site serves. Follow-up pages of an overview are written for `paging: path` (`blog/page/2/index.html`). A collection that pages with a query string (`paging: query`) exports its first page only; the follow-up pages are skipped with a warning.
- The files below `/media` and the page-local files of published pages, at the addresses the site serves them at, read only through the asset store.
- The files of the theme below `/_content`, at their plain and their fingerprinted addresses, taken from the endpoints of `MapStaticAssets()`. A host without them gets one warning.

## What is not written

- Drafts, redirects and the error page.
- Assets that the site would not show inline, and files that a static host would run or read as configuration. That includes names ending in `.html .htm .xhtml .xht .shtml .mht .mhtml .svg .svgz .xml .xsl .xslt .js .mjs .css .wasm .swf .hta`, dot files, `_headers`, `_redirects` and `web.config`, whatever media type the store holds for them. Such a file is skipped and listed in `Skipped`. (The default theme's own stylesheet and scripts are the exception and are written; they are handled separately from your content.)
- Nothing larger than 16 MB (16 × 1024 × 1024 bytes) per file: a page or file above the limit is listed in `Failed`.
- A page that fails to render is listed in `Failed` and the export goes on.

The export is plain files only: it does not write a `_headers`, `_redirects` or server configuration. The security headers, redirects (`/docs` to `/docs/`) and the not-found page of the running site are for your static host to provide.

## Where it may write

The output directory is chosen by the operator and is checked before anything is written. It is refused (`ArgumentException`) when it:

- is, contains or lies inside the content root, the application directory (`AppContext.BaseDirectory`) or the content root path of the host (`IHostEnvironment.ContentRootPath`), or a directory announced through `IProtectedDirectoryProvider`;
- directly contains a `forgecms.yaml` (it looks like a content root);
- is a symbolic link. Neither the directory nor anything written below it may be a symbolic link; links on the way to the directory are resolved before it is compared with the protected directories.

When the directory exists and has entries, the export refuses with an `InvalidOperationException` unless you pass `overwrite: true`. **Nothing is ever deleted**, also not with `overwrite`: old files that no longer belong to the site stay.

The export fails closed: if no `IProtectedDirectoryProvider` is registered (the flat-file store registers one) or one throws, it refuses to write.

## Verification

The rules above were read from the code. The example, the refusal of a non-empty directory, the refusal of a directory below the content root, and the exported file set (including the skipped `.svg` and `.js` files of `media/` and the written theme assets) were checked by running a host with the compiled templates and directive registration from [Templates](templates.md) and [Directives](directives.md).
