# Page view counters

The core counts how often published pages are viewed, per address and per UTC day. The counters live in an [`IMetricsStore`](host-api.md#metrics-imetricsstore). Without a directory they are kept in memory and are lost on restart; with a directory they are kept in files.

## Configuration

```csharp
builder.Services.Configure<ForgeCmsOptions>(o =>
{
    o.Metrics.DataDirectory = "/var/lib/mysite/metrics"; // optional, default: memory only
    o.Metrics.RetentionMonths = 24;                      // optional, default: keep everything
});
```

- **`Metrics.DataDirectory`:** without it the in-memory store is used. A directory that is set but not allowed stops the start. The directory must not be, contain or lie inside the content root, the web root (`wwwroot`), the application directory, the [static on demand](static-on-demand.md) directory, the [audit](audit.md) directory or a directory of a store, and it must not be or be reached through a symbolic link or junction. The same check as for the audit directory is used; the export, static on demand and the audit log use it against the metrics directory too, so a target inside it, above it or the directory itself is refused. No route serves it.
- It is created when missing; on Unix with mode `0700`, files with `0600` (owner only). On Windows the permissions of the parent apply.
- **Only one host process may use a directory.** There is no lock file; two processes would overwrite each other's counters.
- **`Metrics.RetentionMonths` (1 to 120):** month files older than the current month minus this number are deleted when the host starts and when a new month begins, together with their damaged copies. The value is checked at every start, with or without a directory; a wrong value stops the start. The option applies to the file store; the PostgreSQL store takes its retention in the constructor, see [PostgreSQL stores](../src/NetEvolve.ForgeCMS.PostgreSql/README.md#retention).
- A store registered by the host, before or after `AddForgeCms`, replaces both core stores. Page views of an address that is no valid key (see below) are then not stored, because the contract cannot carry the collective row.

## What is counted

A view is counted when a visitor gets a **published page**: content pages including the start page, the overview of a collection, term pages and the term overview, author pages and the author overview. A follow-up page folds into the address of its first page: `/blog/page/2/` counts on `/blog/`, `/tags/dotnet/page/2/` on `/tags/dotnet/`. The query string never enters the key.

- Only **GET** requests. `HEAD` is not a view.
- Status **200** and **304** count. A browser that already has the page asks with `If-None-Match` and gets `304`; that is a view as well, so returning readers are counted. A `301`, `404`, `405`, `500` or any other status is not counted.
- It is counted after the response was written. If writing fails (the browser went away), the view is not counted. A `304` counts once its status is set.
- **Not counted:** assets (`/media/...`, files next to a page), draft previews, the search page, sitemap, feeds and `robots.txt`, redirects, and every address the route index does not confirm (so a probe such as `/wp-login.php` creates no key).
- The key is the address exactly as the route index returns it: case and trailing slash are not changed, `/About` and `/about` are two keys only if the index knows both. A page of the default language that is served at the prefixed address of a language without translation counts on the address of the default language.
- Crawlers are not told apart from people; the figures include them.
- An address that is no valid key (longer than 256 characters, a control character) is counted in the collective row `(other)`, so the totals stay right. So are the views of addresses beyond 5,000 per day.

## What counts as a search

The search page counts per UTC day how many searches were made and how many of them had no results. The text of the search is never counted, stored, logged or used as a key; only the two numbers are kept.

- Only **GET** requests, like page views. `HEAD` is not a search.
- Only the **first result page** of a query (no `page` or `page=1`). `page=2` and later count nothing.
- **Without results** means `TotalCount` is 0 on that first page. A search answered while the index is still being built (state `Building`) counts as a search but never as without results, because the answer may be incomplete.
- Not counted: the empty form page, rejected queries (too short, too long, repeated parameter), an invalid `page`, and a search that is off or hidden by content at the search address.
- The counters go through the same in-memory counting, flush and failure handling as page views and never fail or slow the search request.

Counting only increments a counter in memory. The counters are handed to the store every 60 seconds and once when the host stops, so with the in-memory store a view shows up in a read after at most a minute. If the store fails, the counters are kept and stored with the next attempt; the failure is logged with the kind of the error and never with an address. A failing store never fails or slows a request.

## What is stored

Per day: the number of views per address, the number of searches and the number of searches without results. Nothing else: no IP address, user agent, referrer, query string, cookie, visitor identifier or search text. See [Data flow](data-flow.md).

## File format

One JSON file per month, `metrics-2031-05.json`, version 1:

```json
{"version":1,"days":{"2031-05-06":{"pageViews":{"/":12,"/about":3,"(other)":1},"searches":0,"searchesWithoutResults":0}}}
```

Every write rewrites the whole month into a temporary file and renames it over the old one, so a crash leaves the old or the new file. A temporary file left by a crash is removed at the next start.

## Damaged files

A file counts as damaged as a whole, and is never repaired entry by entry, when it is not valid JSON of this shape, has another version, holds a negative or non-integer count, an invalid or repeated key, a day outside its month, more than 5,000 addresses for a day, or is larger than 64 MiB. The start never stops for it. A warning in the application log names the file (never its content), and counting continues from empty for that month. Before the first write the damaged file is renamed to `metrics-2031-05.json.damaged-<UTC timestamp>`; at most three such files are kept per month, the oldest are deleted.

The admin shows the diagnostic `MetricsFileDamaged` ([diagnostics](diagnostics.md)): one entry per month that has a set-aside file, with the file name `metrics-2031-05.json` and a reason word (`invalidJson`, `wrongVersion`, `negativeCount`, `invalidKey`, `tooManyAddresses`, `tooLarge`, or `unknown` for a file set aside before the last start). The entry exists as long as a `.damaged-*` file of that month exists. It is evaluated at start, after a file is set aside and after the retention; delete the file and restart to clear it. It never shows a count, address or content.

## Failures of the file system

If the directory cannot be prepared at start, a warning is logged and the first write reports the failure. A failed write leaves the state as it was and is tried again after 60 seconds.

## The dashboard

The [Dashboard plugin](../src/NetEvolve.ForgeCMS.Plugins.Dashboard/README.md) shows the counters in the admin: one read of the last 30 UTC days (far below the limit of 400 days), the 20 most viewed addresses plus the row `(other)`, a notice when the read reports `HasMore`, and the searches with their share without results once a day has searches. It states that the figures include crawlers and that a `304` counts as a view, and shows a notice when the counters are kept in memory only. It never writes to the store.
