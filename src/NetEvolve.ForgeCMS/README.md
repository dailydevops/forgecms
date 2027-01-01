# NetEvolve.ForgeCMS

The ForgeCMS core: the Markdown pipeline with directives, page rendering through replaceable Razor Component slots, routing and redirects, page and fragment caching, draft preview, security headers, response compression, asset delivery, the content diagnostics and the link check (Markdown links and the references of rendered raw HTML), hot reload in Development, scheduled publishing (`publishAt`), the in-memory full-text search index (filled in the background) and the public search page at `/search` (`ForgeCmsOptions.Search`, see `docs/search.md`), static export and optional static on demand (rendered pages as files, off by default).

The core does not read content itself. It needs a store (for example `NetEvolve.ForgeCMS.FlatFile`) and a theme (for example `NetEvolve.ForgeCMS.Theme.Default`).

## Minimal usage

```csharp
var builder = WebApplication.CreateBuilder(args);

// The audit log is mandatory and needs a directory outside the project directory, the content root and wwwroot.
// The temporary directory lets the example start; use a persistent directory for a real site.
builder
    .Services.AddForgeCms(o => o.Audit.DataDirectory = Path.Combine(Path.GetTempPath(), "mysite-audit"))
    .AddFlatFileStore()
    .AddForgeCmsTheme<DefaultTheme>();

var app = builder.Build();

app.UseForgeCmsSecurityHeaders();
app.UseRouting();
app.UseForgeCmsCompression();
app.MapStaticAssets();
app.MapForgeCms();
app.Run();
```

- `AddForgeCms()` registers the core. Options (`ForgeCmsOptions`) are set in code: `DisableHtml`, `PageCacheDuration`, `ClientCacheMaxAge`, `AssetCacheMaxAge`, `TermPageSize`, `FeedEntryCount`, `ReservedPrefixes`, `EnableHotReload`, `ExternalLinkCheck`, `Uploads` (`MaxBytes`, `ScannerTimeout`), `Import` (`MaxUploadBytes`, default 20 MiB, at most 100 MiB); `IUploadLimits` exposes `MaxBytes` read-only.
- Reading aids (table of contents with `showToc: true`, reading time, related posts, series with `series` / `seriesOrder`, previous/next) are computed into the page models; a theme draws them through five optional slots; see `docs/content.md`.
- Author profiles (`authors/<id>.md`) get pages at `/authors/` and `/authors/<id>/` (paging, sitemap and static export included); a core default component renders the overview unless the theme or the host registers an `AuthorOverview`; see `docs/content.md`.
- Tags and categories get pages at `/tags/`, `/tags/<slug>/` and `/categories/...` (own page size `TermPageSize`, static export included). A core default component renders the overview unless the theme or the host registers a `TermOverview`.
- Every successful change of content, assets or `forgecms.yaml` becomes an audit entry in the registered `IAuditStore`; without one the core writes them to monthly JSON Lines files in `ForgeCmsOptions.Audit.DataDirectory`, which is mandatory (the host does not start without it). See [Audit log](../../docs/audit.md) and [Host API](../../docs/host-api.md#audit-log-iauditstore).
- Views of published pages are counted per address and UTC day (status 200 and 304, no IP address, query string or visitor identifier). With `ForgeCmsOptions.Metrics.DataDirectory` the counters are kept in monthly JSON files, otherwise in memory. See [Page view counters](../../docs/metrics.md).
- The core publishes `System.Diagnostics.Metrics` on the meter `NetEvolve.ForgeCMS` (render, page cache, static on demand, Markdown, search index; the FlatFile project adds `NetEvolve.ForgeCMS.FlatFile` for the route index). Subscribe with `AddMeter("NetEvolve.ForgeCMS*")`. Experimental until 1.0; see [Host API](../../docs/host-api.md#metrics-systemdiagnosticsmetrics-of-the-core).
- The same measuring points are published as spans on the `ActivitySource` `NetEvolve.ForgeCMS` (page render, page cache, static on demand, Markdown, search index build; the FlatFile project adds `NetEvolve.ForgeCMS.FlatFile` for the route index). Name both sources in `AddSource(...)`. Experimental until 1.0; see [Host API](../../docs/host-api.md#traces-systemdiagnosticsactivitysource-of-the-core).
- `MapForgeCms()` maps the page endpoint as the fallback route. It answers `GET` and `HEAD`.
- `UseForgeCmsSecurityHeaders()` sends a strict Content Security Policy and further headers on every response. A host that maps the admin should always call it.
- A directive registered with `AddDirective` needs a component for its slot (`ReplaceTemplate`); without one the host does not start.
- The core sets no cookie and makes no outgoing HTTP request, unless you turn on the optional external link check (`ForgeCmsOptions.ExternalLinkCheck.Enabled`, off by default). It requests only public addresses, see [Security](../../docs/security.md#the-external-link-check).

Replace a template or add a Markdown directive:

```csharp
builder
    .Services.AddForgeCms()
    .AddFlatFileStore()
    .AddForgeCmsTheme<DefaultTheme>()
    .ReplaceTemplate<PostCard, MyPostCard>();
```

Write the published site as static files:

```csharp
var result = await app.ExportForgeCmsAsync("/var/www/site-export", overwrite: false);
Console.WriteLine($"{result.Exported.Count} exported, {result.Skipped.Count} skipped, {result.Failed.Count} failed");
```

The writing commands (`SaveContent`, `DeleteContent`, `SaveAsset`, `DeleteAsset`) check permissions in their handlers and are refused without a registered `ICmsAuthorizer` and `ICurrentActorService`; the admin package registers a built-in pair, a host that sends commands itself registers its own (see Host API). Every `SaveAsset` also passes the upload check: path below `media/`, extension and leading bytes must match one of PNG, JPEG, GIF, WebP, AVIF or PDF (SVG is always refused), size within `Uploads.MaxBytes`, and every registered `IUploadScanner` must report the content clean; a refusal throws `UploadRejectedException`.

Aliases of published pages are written as small pages with a meta refresh (a static site cannot send `301`); aliases of drafts are not written. The core serves `/feed.xml` (Atom), `/rss.xml` and `/sitemap.xml` through the replaceable slots `FeedTemplate` and `SitemapTemplate` (see [Documents](../../docs/documents.md#feeds-and-sitemap)) and `/robots.txt` through `RobotsTemplate` (on by default, `ForgeCmsOptions.Robots.Enabled`; the sitemap line and the rules plugins contribute with `AddRobotsGroup`, see [Documents](../../docs/documents.md#robotstxt)). A `robots.txt` in the web root hides the core document and is reported as `RobotsFileHidden`. Documents without layout (sitemap, feeds, `robots.txt`) are written last under their file name, see [Documents](../../docs/documents.md).

These examples were compiled against the current code.

## Documentation

- [Host API and options](https://github.com/dailydevops/forgecms/blob/main/docs/host-api.md)
- [Content: page lookup, front matter, permalinks](https://github.com/dailydevops/forgecms/blob/main/docs/content.md)
- [Directives](https://github.com/dailydevops/forgecms/blob/main/docs/directives.md)
- [Templates and themes](https://github.com/dailydevops/forgecms/blob/main/docs/templates.md)
- [Static export](https://github.com/dailydevops/forgecms/blob/main/docs/static-export.md)
- [Static on demand](https://github.com/dailydevops/forgecms/blob/main/docs/static-on-demand.md)
- [Security](https://github.com/dailydevops/forgecms/blob/main/docs/security.md)
- [Data flow](https://github.com/dailydevops/forgecms/blob/main/docs/data-flow.md)
- [Repository README](https://github.com/dailydevops/forgecms/blob/main/README.md)

---

> [!NOTE]
> **Made with ❤️ by the NetEvolve Team**
> Visit us at [https://daily-devops.net](https://daily-devops.net) for more information about our services and solutions.
