# Static on demand

Static on demand stores rendered public pages as files and reads them back later. The files are a second cache level below the in-memory page cache: the ForgeCMS endpoint itself serves them, not a static file middleware. It is off by default.

```csharp
builder.Services.AddForgeCms(o => o.StaticOnDemand.Directory = "/var/cache/forgecms-pages");
```

## How it works

1. The endpoint resolves the request through the route index, as always.
2. On a page cache miss, and only for a request that qualifies (below), it looks for the stored page of the confirmed route. If the file is there, its bytes are the page.
3. Otherwise the page is rendered, answered and written to the directory.

The answer is built the same way for a stored and a rendered page: the same `Content-Type`, `ETag` (a hash of the bytes), `Cache-Control`, security headers, `HEAD` and `304` handling. Only the source of the bytes differs. After a restart the page cache is empty, so a page is rendered again at its first request (the directory is emptied at start, see below).

## Configuration

| Option | Type | Default | Meaning |
| --- | --- | --- | --- |
| `StaticOnDemand.Directory` | `string?` | `null` | The target directory. `null` switches the feature off. |

The limits are fixed: at most 10,000 files and 256 MB in total. Beyond that, further pages are served from memory only and the host logs one warning (until the next change). A single page above 16 MB is not stored.

`PageCacheDuration` applies to the files too: a file older than the duration is rendered again and replaced. A value that is not positive switches the page cache off, and with it the files.

## What the directory must be

The host does not start (a host configuration error with a message that names the rule) when the directory

- lies inside the content root, equals or contains it, or equals or lies inside the application directory, a directory announced through `IProtectedDirectoryProvider`, or the web root (`wwwroot`, as configured and the default one). These are the checks of the [static export](static-export.md) (one shared implementation) plus the web root;
- is a symbolic link or junction, or has one anywhere on its path;
- directly contains a `forgecms.yaml`;
- is not empty and does not carry the ForgeCMS marker file `forgecms-static.marker` with its exact text;
- is marked, but holds an entry other than the marker and `pages/`, a symbolic link below `pages/`, or a file below `pages/` that is not named `index.html` (or a leftover `.<id>.tmp`). Nothing is deleted in these cases.

A missing or empty directory is created and marked. At every start the files that ForgeCMS wrote (everything below `pages/`) are deleted and the store is rebuilt on demand. A link is never followed while deleting.

Layout: `pages/c/<address>/index.html` for pages, `pages/o/<page>/<address>/index.html` for overviews. The path comes from the address the route index confirms for the content, written through the same output path rules as the export (safe segments, at most 240 characters); the raw request path is never used. Every write is checked to lie inside `pages/`, also after resolving links. Writes go to a temporary file in the same directory and are renamed, so a reader never sees a half-written file, and parallel requests for one page leave one complete file.

## What is never written and never served from files

- Drafts and preview responses.
- Requests of signed-in users, and responses that set a cookie (`Set-Cookie` before or after rendering).
- `404`, redirects, error responses and every method other than `GET` and `HEAD`.
- Anything that is not a published page or overview (assets, media, admin).
- Everything in the `Development` environment: the feature is switched off there with a warning, because development pages carry the hot reload script and must never end up in files that a production start could serve. (Production starts delete the directory's files anyway; the rule keeps development output out of any shared directory.)

A write or read error never fails a request: the page is rendered normally and the host logs a warning.

## Changes

Every content, asset or site configuration change removes all stored pages and then clears the page cache once more. This is deliberately coarse: menus and overviews of other pages depend on the change. The watcher of the flat-file store and admin saves both publish these change events. The files are rebuilt by the following requests. A page that was rendered before a change and finishes after it is not written.

A plugin can also drop everything on its own through `ISiteCacheInvalidator`, see [Plugins: Dropping cached pages](plugins.md#dropping-cached-pages): the stored pages are removed first, then the page cache is cleared, with the same coalescing (60 seconds) as there. It publishes no content event.

Only the pages written in this process are read: a file that appears in the directory by other means is never served.

## Operations notes

- Put the directory on a local disk of the host that runs ForgeCMS. Two hosts must not share one directory; each start deletes what is in it.
- It is a cache. Delete nothing by hand while the host runs; stopping the host and emptying the directory is safe (the marker is recreated for an empty directory).
- On a case-insensitive file system, two addresses that differ only in case share one file; the first keeps it and the other is served from memory.
- The files sit below the memory cache, so a request meets them only after a memory miss (an expired or evicted entry, or a change followed by a request whose page was not yet rendered again). After a change all files are gone until pages are rendered again.
