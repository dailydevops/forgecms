# NetEvolve.ForgeCMS.Plugins.Dashboard

A statistics page for the administration: content and file figures, page views per day, the most viewed addresses, searches and a short list of technical figures.

```csharp
builder.Services
    .AddForgeCms()
    .AddDashboard();
```

The page is `/plugins/dashboard` below the admin prefix, with a navigation item "Dashboard". It needs the right **see diagnostics** (the roles Editor and Admin). For a user without it the address answers exactly like an unknown address and the navigation item is not rendered. The page is read-only: it has no form, no button, no parameter and no write path, and the range is fixed (it is never taken from the address).

## What the page shows

- **Content and files:** content items in total and published (summed over all collections), and files in total. Each figure is read with page size 1 and `TotalCount`. A figure that cannot be read shows a neutral message, never the cause.
- **Page views per day:** the last 30 UTC days (today included), newest first, read from the [metrics store](../../docs/metrics.md) in one read. Days are labeled UTC. A notice appears when the store holds more data than the read returned (`HasMore`).
- **Top pages:** the 20 most viewed addresses over those 30 days and the row `(other)`: the collective row of the store plus all addresses beyond the top 20.
- **Searches:** shown only if at least one of the 30 days has searches: searches and searches without results per day, and the share without results over the period. The search text is never counted anywhere.
- **Technical figures since start:** process memory (working set), total bytes allocated on the GC heap, GC collections of generation 0, 1 and 2, thread pool threads and queue length, requests handled, mean request duration and active requests. They are collected in memory by a `MeterListener` that starts with the host, so the page says "since start". The figures come from the built-in meters `System.Runtime` (`dotnet.process.memory.working_set`, `dotnet.gc.heap.total_allocated`, `dotnet.gc.collections`, `dotnet.thread_pool.thread.count`, `dotnet.thread_pool.queue.length`) and `Microsoft.AspNetCore.Hosting` (`http.server.request.duration`, `http.server.active_requests`); the names were checked on .NET 11. No tag value (route, status code) is read or shown. The measurement callbacks never throw into the measured call: a failure is logged once per kind as a warning and the figures collected so far are kept.
- Bars are `<meter>` elements with the number always next to them. The page uses no script, no inline style and no stylesheet of its own.

The page states that the page views **include crawlers**, that a repeated cache revalidation (`304`) **counts as a view**, and, when the counters are kept in memory only, that they are lost on restart. Texts are available in English and German; addresses and all other values are encoded.

## Internals

The plugin reads the internal `MetricsStorageState` of the core to tell whether the counters are persistent; the core grants this through `InternalsVisibleTo` for this assembly only. There is no contract change. A metrics store the host registers itself is shown as "memory only", because the state only knows the core's file store.

## Data flow

Nothing leaves the server. The plugin sends no request, loads nothing into the page and adds no Content Security Policy source. It reads the counters of the metrics store (see [Data flow](../../docs/data-flow.md)), the totals of the content and asset stores and the in-process meters; it stores nothing and writes nothing.
