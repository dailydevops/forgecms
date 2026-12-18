# Diagnostics

Broken content never crashes the site and never stops the start (only an invalid `forgecms.yaml` does). Instead the stores and the renderer report a **diagnostic**: a warning with a stable code, the file, optionally line and column, and a message. Problems found while scanning the content are also written to the application log as warnings.

## Where to read them

- **Admin.** The Diagnostics screen (`<prefix>/diagnostics`) lists all current entries, 50 per page, with the severity, the code, the file, the position and the message. A file that is a stored content item gets a link to its editor. When more entries exist than the limits allow, the screen shows how many were dropped. See [Admin](admin.md).
- **Code.** `IContentDiagnostics.GetEntries(sourcePath = null)` returns a snapshot ordered by path, code and line; `DroppedCount` tells how many entries did not fit.
- **Log.** The stores log a warning for each problem they find (for example `Content problem InvalidFrontMatter in 'pages/broken.md' (line 3, column 1): ...`).

Limits: at most 200 entries per source file and 5,000 in total. Every text is cleaned (no control characters), cut at 500 characters, and shown as plain text, never as markup. Diagnostics are internal data; nothing serves them over HTTP.

## Severity

Entries of stored content are `Warning`. Only the draft check of the admin also reports `Error` (an invalid or colliding permalink), which blocks saving.

## Codes

| Code | Reported when | Effect |
| --- | --- | --- |
| `InvalidFrontMatter` | The front matter is invalid YAML, not closed, or a typed key has the wrong type. Line and column are given. | The file is skipped. |
| `IgnoredFile` | A file lost against a higher ranked file for the same address (`a/b/index.md` over `a/b.md` over a section overview) or an `_index.md` lost against a page. | The loser is not served. |
| `DuplicateRoute` | Several files claim one address (same slug in a `{slug}` collection, or two collections with the same address). | None of them is served at that address. |
| `InvalidPermalink` | A `permalink` breaks the rules in [Content](content.md#permalinks). | The permalink is ignored; the page stays at its derived address. |
| `PermalinkCollision` | A permalink or the new address of a moved file collides with another address. | The address answers `404`; the pages are not moved. |
| `InvalidAlias` | An `aliases` value or item breaks the rules in [Content](content.md#aliases), or a limit (32 per page, 10,000 in total) is exceeded. | The value is ignored; the page stays reachable. |
| `AliasCollision` | An alias equals an existing address, or several pages claim the same alias. | An alias equal to an existing address is dropped; an alias claimed by several pages answers `404`. |
| `AssetNotMoved` | A page-local file cannot follow the permalink of its page. | The file is not served. |
| `SymbolicLink` | A symbolic link below the content root. | It is ignored. |
| `MissingFolder` | The `folder` of a collection does not exist. | The collection is empty. |
| `Unreadable` | A file exists but cannot be read. | The last known entry is kept, if there is one. |
| `InvalidPath` | A file name is not a valid content path. | The file is skipped. |
| `BrokenInternalLink` | A Markdown link to an address of the site resolves to no page. A link to a draft is not broken. | None; the link is rendered as written. |
| `BrokenAssetReference` | An image or a link to a file resolves to no asset. | None. |
| `UnknownDirective` | A directive is not registered (reported when the page is rendered). | Rendered as text. |
| `UnknownSlot` | The `slot` of a page or the `defaultSlot` of a collection is not `PageLayout` or `PostLayout` (reported when the page is rendered). | `PageLayout` is used. |
| `DirectiveLimit` | A page exceeds the directive limits (reported when the page is rendered). | The rest is rendered as text. |
| `InvalidTerm` | A `tags` or `categories` value is not a text or a list of texts, an entry is not a text, is empty after the address form is built (no letter or digit, for example only combining marks), or is longer than 64 characters. The file is named. | The entry (or the whole value) is ignored; the rest of the page is unaffected. |
| `TermSpellingCollision` | Two spellings of a tag or category give the same address (`C#` and `C`; not `DotNet` and `dotnet`, which differ only in case). Both files and both spellings are named. | The spellings are merged into one term; its name is the spelling of the first file in sorted order. |
| `TermLimitExceeded` | A page has more than 50 tags or 50 categories, or the site has more than 5,000 distinct tags or categories. The file is named. | The entries beyond the limit are ignored. |
| `TermAddressCollision` | Real content lies at the address of a term page (`/tags/dotnet/`) or an overview (`/tags/`). The file of the real content is named. | The content wins; that term address is not served, listed or exported. |
| `InvalidOwner` | The `owner` of a content file is not a valid subject identifier (empty, longer than 256 characters, a control or white-space character, or not text). | The item reads as having no owner (only an actor who may edit all content can change it). The entry is replaced when the file is read again, so it appears once per file. |
| `BrokenExternalLink` | The optional [external link check](#the-external-link-check) found that an external link of published content answers `404` or `410`. | None. |
| `UnreachableExternalLink` | The external link check could not reach a link in two consecutive runs (network error, time-out, TLS failure, `5xx`, too many redirects, a redirect loop or a redirect from `https` to `http`). | None. |
| `BlockedExternalLink` | The external link check never requests the link: user information, an IP address as host, a port other than 80 and 443, a host that resolves to a non-public address, or a redirect to such a target. The message names a fixed reason. | None. |
| `InvalidCompanion` | A `.meta.json` companion of an asset is too large, not valid JSON, or has no `contentType` string. | The companion is ignored; the type comes from the extension. |
| `DisallowedMediaType` | A companion names a media type that is not on the allow-list. | The companion is ignored. |

The link codes come from a background pass that runs after every rebuild of the index. It parses the Markdown of all pages, drafts included, and looks the targets up in the route index and the asset store. It never requests a URL itself: external links (`http`, `mailto`, any scheme) are only classified and, for published pages, handed to the optional external link check below. At most 1,048,576 characters of Markdown and 5,000 links per page are examined.

Warnings that depend on rendering (`UnknownDirective`, `UnknownSlot`, `DirectiveLimit`) appear once the page has been rendered, and are replaced by the next rendering of the page.

## The external link check

An optional background service that requests the external `http` and `https` links of **published** content and reports the broken ones. **It is off by default.** Set `ForgeCmsOptions.ExternalLinkCheck.Enabled = true` to turn it on. The service is always registered as a regular hosted service but inert: while the switch is off it does nothing at all, so no HTTP client is created, no host name is resolved, no socket is opened, no timer runs and nothing is reported. When on, it starts with the host without delaying or failing the start, waits for the first hand-over of links from the internal pass, and stops with the host: running requests and timers are cancelled. A hand-over before the start is checked at the start; one after the stop is ignored. The static export (`--export`) does not start hosted services, so no request is made there. Links in drafts are never requested. Which addresses are requested cannot be changed by any option, see [Security](security.md#the-external-link-check).

```csharp
builder.Services.AddForgeCms(o =>
{
    o.ExternalLinkCheck.Enabled = true;
    o.ExternalLinkCheck.Interval = TimeSpan.FromHours(12);
});
```

| Option | Default | Range | Meaning |
| --- | --- | --- | --- |
| `Enabled` | `false` | | Turns the check on. |
| `Interval` | 24 h | 1 h to 7 d | Time between two runs. The first run starts when the internal link pass has delivered the links. |
| `RequestTimeout` | 10 s | 1 to 60 s | Limit of one hop (the `HEAD` and the fallback `GET` to one address). A whole link has 20 s, connecting and name resolution 5 s. |
| `MaxConcurrency` | 4 | 1 to 16 | Links checked at the same time. |
| `MinHostInterval` | 1 s | 0.25 to 60 s | Minimum time between two requests to one host. |
| `MaxLinksPerRun` | 1000 | 1 to 10,000 | Distinct links looked at per run, least recently checked first. |
| `SuccessCacheDuration` | 24 h | 1 min to 30 d | A working link is not requested again for this long. |
| `FailureCacheDuration` | 1 h | 1 min to 30 d | A failed link is not requested again for this long. |

A value outside its range is clamped and a warning is logged when the host starts; the values are read once.

How it works:

- **Requests.** `HEAD` first; when that is neither a success nor a redirect, one `GET` for the first byte (`Range: bytes=0-0`). Only the status code is used, the body is never read. Redirects are followed by hand, at most 5, and never from `https` to `http`. Every hop passes all rules again. The request carries no cookies, no credentials and no `Referer`; the user agent is `ForgeCMS-LinkCheck/1.0 (+https://github.com/dailydevops/forgecms)`. TLS certificates are always validated. HTTP/1.1 and HTTP/2 only.
- **Limits.** One request per distinct URL and run, at most 50 requests per host and run. An answer with `Retry-After` of up to 60 seconds is waited for before the next request to that host; a throttling answer (`429`, `503`) without it, or with more, skips the rest of that host for the run.
- **What is reported.** `404` and `410` at once (`BrokenExternalLink`). A network error, time-out, TLS failure, other `5xx`, too many redirects, a loop or a downgrade after two consecutive failed runs (`UnreachableExternalLink`). Other `4xx` and throttling are not reported. A link the rules never request is reported as `BlockedExternalLink`.
- **Messages** show scheme, host and path (no user information, query or fragment), a fixed text and the status code. Nothing of the foreign answer (reason phrase, headers, body), no resolved address and no redirect target is ever shown or logged.
- **Cache.** Results are kept in memory and bounded, so a restart forgets them (including the count of failed runs). The check owns at most 1,000 diagnostic entries; the rest is counted in the dropped count, so external links cannot crowd out other diagnostics.

## The draft check

`IContentDraftCheck.CheckAsync(path, markdown, permalink, ct)` checks one draft with the same rules, without storing anything and without a request leaving the process. The admin runs it on save. It additionally reports as `Error` that the address of the file by its name alone, or an address its page-local files would get under the permalink, is already claimed by another item, and as `Warning` (`AssetNotMoved`) each page-local file that could not follow the permalink and would not be served. The check runs against the index as it is now: a link to a page that is created at the same moment counts as broken.
