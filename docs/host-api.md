# Host API and options

A host is an ASP.NET Core web application (`WebApplication`) that registers ForgeCMS and maps its endpoint. Everything on this page was read from the current code; the C# examples were compiled against it.

## Registration

| Call | Package | Purpose |
| --- | --- | --- |
| `services.AddForgeCms(Action<ForgeCmsOptions>? configure = null)` | `NetEvolve.ForgeCMS` | Registers the core: Markdown, templates, routing, caching, assets, compression, preview, messaging, hot reload (Development only), export, security headers and diagnostics. Returns an `IForgeCmsBuilder`. |
| `.AddFlatFileStore(Action<FlatFileOptions>? configure = null)` | `NetEvolve.ForgeCMS.FlatFile` | The file-based content and asset store, the `forgecms.yaml` loader and the file watcher. |
| `.AddForgeCmsTheme<TTheme>()` | `NetEvolve.ForgeCMS` | Registers the one theme. `TTheme` needs a parameterless constructor. |
| `.ReplaceTemplate<TSlot, TComponent>()` | `NetEvolve.ForgeCMS` | Replaces the component of a slot, see [Templates](templates.md). |
| `.AddDirective<TDirective>(name)` | `NetEvolve.ForgeCMS` | Registers a Markdown directive, see [Directives](directives.md). |
| `services.AddForgeCmsAdmin(configure)` | `NetEvolve.ForgeCMS.Admin` | Registers the admin. The delegate must call `RequirePolicy`, see [Admin](admin.md). |
| `services.Configure<SecurityHeaderOptions>(...)` | `NetEvolve.ForgeCMS` | Adds sources to the Content Security Policy, see [Security](security.md#content-security-policy). |

The builder methods return the same `IForgeCmsBuilder`, so they chain. A host needs the core, a store and exactly one theme; the start fails when the theme is missing or when more than one is registered.

## Request pipeline

```csharp
var builder = WebApplication.CreateBuilder(args);

// The audit log is mandatory and needs a directory outside the project directory, the content root and wwwroot.
// The temporary directory lets the example start; use a persistent directory for a real site.
builder
    .Services.AddForgeCms(o => o.Audit.DataDirectory = Path.Combine(Path.GetTempPath(), "mysite-audit"))
    .AddFlatFileStore()
    .AddForgeCmsTheme<DefaultTheme>();

// Your own authentication scheme goes here; the cookie scheme below only shows where it is registered.
builder.Services.AddAuthentication("Cookies").AddCookie();
builder.Services.AddAuthorization();
builder.Services.AddForgeCmsAdmin(o =>
    {
    o.RequirePolicy(p => p.RequireAuthenticatedUser().RequireClaim("role", "cms-admin"));
    o.MapRoles("role", "cms-admin", AdminRole.Admin);
}
);

var app = builder.Build();

app.UseForgeCmsSecurityHeaders();
app.MapForgeCmsAdmin("/cms");
app.UseRouting();
app.UseAuthentication();
app.UseAuthorization();
app.UseForgeCmsCompression();
app.MapStaticAssets();
app.MapForgeCms();
app.Run();
```

The order matters in these places:

- `UseForgeCmsSecurityHeaders()` first, so every response carries the headers. A host that maps the admin should always call it, see [Admin](admin.md#response-headers-of-the-admin-pages).
- `UseAuthentication()` before `MapForgeCms()`: the core never authenticates, challenges or writes cookies, and the draft preview reads the signed-in user from `HttpContext.User`.
- `UseForgeCmsCompression()` after authentication and before `MapForgeCms()`.
- `MapStaticAssets()` serves the fingerprinted files of the theme. Without it the pages still render, with plain (unfingerprinted) asset addresses.
- `MapForgeCms()` maps the page endpoint as a **fallback** route: it matches only when no other endpoint does. It answers `GET` and `HEAD`; every other method gets `405` with `Allow: GET, HEAD`.
- `MapForgeCmsAdmin("/cms")` mounts the admin as its own pipeline branch below the prefix. The call may come before or after `MapForgeCms()` and with or without `UseRouting()`; an address below the prefix is answered by the admin and never by the page endpoint. The prefix starts with `/`, is not `/`, does not end with `/` and has no white space (default `/admin`). It is matched per segment and ignoring case: `/Admin/x` belongs to the admin, `/administration` does not.

### Page endpoint responses

| Situation | Response |
| --- | --- |
| Published page or overview | `200`, `text/html; charset=utf-8`, `Cache-Control: public, max-age=<ClientCacheMaxAge>, must-revalidate`, a strong `ETag`; a matching `If-None-Match` gives `304` |
| Other form of an address, derived address of a moved page, page 1 of an overview | `301` with `Location` |
| Unknown, reserved, draft (not permitted), broken address | `404` with the rendered not-found page, `Cache-Control: no-store` |
| Draft, permitted request | `200` with `Cache-Control: no-store, private`, no `ETag`, no page cache |
| Method other than `GET` and `HEAD` | `405`, `Allow: GET, HEAD`, `no-store` |
| An exception while rendering | `500` without body, `no-store`; logged at error level |

Rendered pages are kept in an in-memory page cache and invalidated by change events of the content, asset and configuration; see `PageCacheDuration` below.

## `ForgeCmsOptions`

Passed to `AddForgeCms(o => ...)`. These options are **not** bound from configuration files or environment variables; set them in code.

| Property | Type | Default | Meaning |
| --- | --- | --- | --- |
| `Audit.DataDirectory` | `string?` | `null` | **Mandatory for the default file store.** Directory of the audit log, outside the content root and the web root; with that store the host does not start without it. See [Audit log](audit.md). |
| `DisableHtml` | `bool` | `false` | Show raw HTML in Markdown as text instead of rendering it. |
| `StaticOnDemand.Directory` | `string?` | `null` | Stores rendered pages as files below this directory as a second cache level; off when `null`. See [Static on demand](static-on-demand.md). |
| `PageCacheDuration` | `TimeSpan?` | `null` | How long a rendered page stays in the in-memory page cache. `null`: until a change invalidates it. A value that is not positive switches the page cache off. |
| `TermPageSize` | `int` | `10` | Items on one page of a tag or category page. Below 1 counts as 1, above 100 as 100. |
| `FeedEntryCount` | `int` | `20` | Entries of `/feed.xml` and `/rss.xml`. Outside 1 to 100 stops the start. |
| `ClientCacheMaxAge` | `TimeSpan` | `0` | `max-age` of rendered pages. At zero the header is `public, max-age=0, must-revalidate` and clients revalidate with the `ETag`. A negative value counts as zero. |
| `AssetCacheMaxAge` | `TimeSpan` | `0` | `max-age` of delivered assets (`/media` and page-local files). Same default and rule. |
| `ReservedPrefixes` | `IList<string>` | empty | Request path prefixes of your host (for example `/api`) that ForgeCMS never renders, in addition to the fixed ones. An entry starts with `/`, is not `/`, has no trailing slash and contains no `//`, `?` or `#`; at most 64 entries of at most 2048 characters are accepted, an invalid or surplus entry is ignored with a warning. Read once when the host starts; a later change has no effect. Compared per segment, ignoring case. A permalink at or below a reserved prefix is ignored like any invalid permalink, see [Content](content.md#permalinks). The admin prefix needs no entry. |
| `EnableHotReload` | `bool?` | `null` | `null`: on in `Development`. `false`: off. Outside `Development` the feature does not exist; a value of `true` is ignored with a warning. |

### Upload options (`ForgeCmsOptions.Uploads`)

Every `SaveAsset` passes the upload check described in [Security](security.md#uploads-and-content-files-are-untrusted). The options are validated at start; a value outside the range stops the start.

| Property | Type | Default | Meaning and validation |
| --- | --- | --- | --- |
| `Uploads.MaxBytes` | `long` | 10 MB | Largest accepted upload; the content is read into memory up to this value plus one byte. 1 to 100 MB. The core cannot see the limit of the asset store (for the flat-file store `FlatFileOptions.MaxAssetBytes`, which has the same default); keep `MaxBytes` at or below it. |
| `Uploads.ScannerTimeout` | `TimeSpan` | 30 s | How long one `IUploadScanner` may take. More than zero, at most 5 minutes. |

`IUploadLimits` (in `NetEvolve.ForgeCMS.Abstractions.Assets`, `long MaxBytes { get; }`) is the read-only view of `Uploads.MaxBytes` that the core registers; the admin and plugins that offer uploads use it to stop reading a too large file early. `UploadNameNormalizer` (same namespace) is the public helper that builds the stored name: `NormalizeFileName(string)` and `TryBuildPath(string? folder, string clientName, out AssetPath path)`.

`IUploadScanner` (in `NetEvolve.ForgeCMS.Abstractions.Assets`) is the extension point for a virus scanner the host supplies: `ValueTask<UploadScanResult> ScanAsync(AssetPath path, string contentType, Stream content, CancellationToken cancellationToken)`. Register one or more with `services.AddSingleton<IUploadScanner, MyScanner>()` (or scoped). The scanner runs after the path, size and type checks and before the store, gets the type derived from the verified signature and its own seekable stream positioned at the start, and returns `new UploadScanResult(true)` or `new UploadScanResult(false, "reason")`. Without a registered scanner nothing is scanned. A scanner that throws or exceeds `Uploads.ScannerTimeout` refuses the upload. A refused upload throws `UploadRejectedException`; its `Reason` (`UploadRejectionReason`) is a fixed key for a localized message, its message carries no data of the request.

## `FlatFileOptions`

Passed to `AddFlatFileStore(o => ...)` and also bound from the configuration section `ForgeCms` (for example the environment variable `ForgeCms__ContentRoot`). The delegate runs after the binding, so it overrides configuration. The options are validated at start.

| Property | Type | Default | Meaning and validation |
| --- | --- | --- | --- |
| `ContentRoot` | `string` | `content` | The content root. A relative path starts at the application content root (`IHostEnvironment.ContentRootPath`); an absolute path may lie anywhere. Must not be empty, must exist and be readable. |
| `WatchForChanges` | `bool` | `true` | Watch the content root and apply changes while the application runs. Read when the services are registered. With `false`, changes are picked up on the next start. |
| `WatchDebounce` | `TimeSpan` | 200 ms | Bursts of file events are collapsed into one change. Waits on the host's `TimeProvider`. Must not be negative. |
| `MaxDegreeOfParallelism` | `int` | processor count | Files read in parallel while the index is built. At least 1. |
| `MaxAssetBytes` | `long` | 10 MB | Largest asset written through the asset store. At least 1. |

```csharp
builder
    .Services.AddForgeCms(o =>
    {
        o.Audit.DataDirectory = "/var/lib/mysite/audit"; // mandatory
        o.DisableHtml = true;
        o.PageCacheDuration = TimeSpan.FromMinutes(10);
        o.ClientCacheMaxAge = TimeSpan.FromMinutes(5);
        o.AssetCacheMaxAge = TimeSpan.FromHours(1);
        o.ReservedPrefixes.Add("/api");
        o.EnableHotReload = false;
    })
    .AddFlatFileStore(o =>
    {
        o.ContentRoot = "/srv/forgecms/content";
        o.WatchForChanges = true;
        o.WatchDebounce = TimeSpan.FromMilliseconds(500);
        o.MaxAssetBytes = 5 * 1024 * 1024;
    })
    .AddForgeCmsTheme<DefaultTheme>();
```

## `SecurityHeaderOptions`

Lists of extra sources for the Content Security Policy; see [Security](security.md#content-security-policy).

```csharp
builder.Services.Configure<SecurityHeaderOptions>(o =>
{
    o.ImageSources.Add("https://images.example.com");
    o.FontSources.Add("https://fonts.example.com");
});
```

## `ForgeCmsAdminOptions`

`RequirePolicy(Action<AuthorizationPolicyBuilder>)` sets the one policy that guards the admin. See [Admin](admin.md).

`MapRoles(string claimType, string claimValue, params AdminRole[] roles)` maps a claim to the roles `Author`, `Editor` and `Admin`. At least one call is required; the start fails without one. A signed-in user without a mapped role gets `403`. See [Admin: Roles](admin.md#roles).

`SessionRevalidationInterval` (`TimeSpan`, default 5 minutes, 1 minute to 1 hour, otherwise the start fails) is how often an open circuit asks the host's `IAdminSignInValidator` whether the sign-in still holds. The host registers the validator (scoped or singleton); without one nothing is rechecked. The validation has a fixed timeout of 30 seconds; a removed right takes effect after the interval plus that timeout at the latest. See [Admin: Open sessions](admin.md#open-sessions).

`SupportedCultures` (`IList<string>`, default `en` and `de`) lists the languages the admin offers; it matches them against the browser's `Accept-Language` header and falls back to English. Add the name of a language for which you ship texts as satellite assemblies. The list is validated at startup: valid culture names only, at most 32 entries, and `en` is always included; an invalid value stops the start. See [Admin: Language](admin.md#language).

```csharp
builder.Services.AddForgeCmsAdmin(o =>
{
    o.RequirePolicy(p => p.RequireClaim("role", "cms-admin"));
    o.MapRoles("role", "cms-admin", AdminRole.Admin);
    o.SupportedCultures.Add("fr");
});
```

## Draft preview: `IPreviewAuthorizer`

The core asks `IPreviewAuthorizer.MayPreviewAsync(HttpContext, ContentItem, CancellationToken)` only when a request hits a draft. The decision is per item, and an implementation must implement it (there is no default): a draft page is decided through its own item, a file beside a draft page and a redirect of a draft through the page they belong to. Where the core cannot determine that item, it does not ask and answers "not found". The member without item remains on the interface; the core no longer calls it. It fails closed: no registered authorizer, an answer of `false` and every exception all mean "not found". The answer is never cached.

`AddForgeCmsAdmin` registers an authorizer that allows a request only when it satisfies the admin policy and the user holds a mapped role. Every mapped role (Author, Editor, Admin) may preview every draft, whoever owns it; a signed-in user without a mapped role and an anonymous visitor may not. The member without item answers the same way. A host without the admin, or with its own rule, registers its own:

```csharp
public sealed class EditorsMayPreview : IPreviewAuthorizer
{
    public ValueTask<bool> MayPreviewAsync(HttpContext context, CancellationToken ct) =>
        ValueTask.FromResult(context.User.Identity?.IsAuthenticated == true && context.User.IsInRole("editor"));

    public ValueTask<bool> MayPreviewAsync(HttpContext context, ContentItem item, CancellationToken ct) =>
        ValueTask.FromResult(context.User.Identity?.IsAuthenticated == true && context.User.IsInRole("editor"));
}
```

```csharp
builder.Services.AddSingleton<IPreviewAuthorizer, EditorsMayPreview>();
```

The sign-in cookie of the host must be sent to the public addresses of the site, not only to the admin prefix: the cookie must cover the whole site (`Path=/`, which is the default of ASP.NET Core cookie authentication). Otherwise an editor who is signed in to the admin still sees the drafts as "not found".

## Permissions for commands

The commands `SaveContent`, `DeleteContent`, `SaveAsset`, `DeleteAsset` and the review commands `SubmitContentForReview`, `WithdrawContentFromReview`, `ApproveContent` and `RejectContent` (see [Content: Review step](content.md#review-step); they read `ISiteConfigurationProvider.Current.ReviewRequired` on every call) are refused unless two services are registered: an `ICmsAuthorizer` (does the actor hold this `CmsRight`?) and a scoped `ICurrentActorService` (who is the current actor?). `AddForgeCmsAdmin` registers a built-in pair for the admin: the actor is the user who passes the admin policy, holds a mapped role and carries a subject identifier; the authorizer maps the roles (see [Admin: Roles](admin.md#roles)) to `CmsRight`. A host without the admin, or a host that sends commands from its own code, registers its own pair. Without them every writing command throws `PermissionDeniedException`; there is no setting that turns this off.

```csharp
public sealed class SignedInEditors : ICmsAuthorizer
{
    public ValueTask<bool> HasPermissionAsync(CmsActor actor, CmsRight permission, CancellationToken ct) =>
        ValueTask.FromResult(true);
}

public sealed class ActorFromClaims(IHttpContextAccessor accessor) : ICurrentActorService
{
    public ValueTask<CmsActor?> GetActorAsync(CancellationToken ct)
    {
        var sub = accessor.HttpContext?.User.FindFirst("sub")?.Value;
        return ValueTask.FromResult(CmsActor.IsValidSubjectId(sub) ? new CmsActor(sub!) : null);
    }
}
```

```csharp
builder.Services.AddSingleton<ICmsAuthorizer, SignedInEditors>();
builder.Services.AddScoped<ICurrentActorService, ActorFromClaims>();
```

The actor service is asynchronous because the authentication state of an interactive circuit is only available asynchronously; outside a request or circuit it answers `null`. The rules the handlers apply on top of the permissions (drafts, own content, `_index.md`, reserved front matter keys) are described in [Security](security.md#permissions-in-commands).

`IPreviewAuthorizer` has a second member, `MayPreviewAsync(HttpContext, ContentItem, CancellationToken)`, which every implementation must implement (there is no default). The core calls it for a draft page, for a file beside a draft page (the item is the `index.md` beside it) and for a redirect of a draft (the item is the page the redirect leads to); decide per item, for example by `ContentItem.OwnerId`. Where the core cannot determine an item, it answers "not found" without asking.

`ContentQuery` has an optional `OwnerId` that restricts a query to the items of one owner (ordinal comparison).

## Audit log: `IAuditStore`

The core records who changed what and when. A handler turns the existing events `ContentChanged`, `AssetChanged` and `SiteConfigurationChanged` into `AuditEntry` values and appends them to the registered `IAuditStore` (`NetEvolve.ForgeCMS.Abstractions.Audit`). An event with `IsReplayed` set (a change of another instance, or the cache clearing after a lost notification connection) is not recorded. The time comes from `TimeProvider`.

- **Entry:** id, UTC time, subject identifier (or none), source (`Admin` when the event has a subject, `FileSystem` when it has none; a settings change is always `FileSystem`), action (`Created`, `Updated`, `Deleted`), target type (`Content`, `Asset`, `Settings`), target (the path; `forgecms.yaml` for settings), target id and version (none for a deletion and for settings). Every text is bounded and refused when it contains control characters, line breaks or U+2028/U+2029.
- **Store:** `AppendAsync(entry, ct)` and `ReadAsync(query, ct)`. There is no member to change or delete an entry. `ReadAsync` returns one bounded page (1 to 200 entries), newest first, filtered by time range (from inclusive, to exclusive), subject and target type; `AuditPage.HasMore` tells whether older entries follow. The contract knows no files or lines, so a store may use any storage. `AuditStoreContractTests` in the contracts test project is the suite every implementation must pass.
- **Default:** without a store of your own, the core registers the file store (JSON Lines, one file per month, see [Audit log](audit.md)); `ForgeCmsOptions.Audit.DataDirectory` is mandatory for it and the host does not start without it; a store of your own needs no directory (one that is set is still checked). A store you register, before or after `AddForgeCms`, replaces the file store. The admin view is a separate work package.
- **Failures:** only successful changes are recorded; a command the permission check refused leaves no entry. A failing `AppendAsync` never fails the command: the event dispatcher logs an error with the handler, the event and the path, and the change stays. The file store handles an I/O failure itself: error log with the non-sensitive fields and the diagnostic `AuditWriteFailed`.

## Metrics: `IMetricsStore`

`IMetricsStore` (`NetEvolve.ForgeCMS.Abstractions.Metrics`) keeps daily counters: page views per page address, the number of searches and the number of searches without results. The core records page views and ships a file store, see [Page view counters](metrics.md); the dashboard and the search counters are separate work packages.

- **Privacy:** aggregated per UTC day only. No IP address, cookie, identifier, referrer, user agent, status code, single request or search text. The only text in the contract is the key of a page view, an address the route index confirmed; no member can carry other free text.
- **`AddAsync(batch, ct)`:** adds deltas to the counters of `batch.Day`. The caller passes the day in; a store never reads a clock. Atomic per key, commutative (the order of batches does not change the sums) and all-or-nothing. A counter saturates at `long.MaxValue` and never wraps. A PostgreSQL store maps it to `INSERT ... ON CONFLICT DO UPDATE SET n = n + @delta`.
- **Rejected with `ArgumentException`** (`ArgumentOutOfRangeException` for numbers): a page view delta of zero or less, a negative search count, more searches without results than searches, a key that is empty, longer than `MetricsLimits.MaxKeyLength` (256), contains a control character or equals `MetricsLimits.CollectiveKey`, and `null` page views. A search count of 0 is fine. An empty batch is accepted and adds nothing. `MetricsBatch.Validate()` holds the rules for every store.
- **Bounds:** at most `MaxKeysPerDay` (5,000) distinct keys per day; page views of further keys go into the row `MetricsLimits.CollectiveKey` (`(other)`), so the total of a day stays right. Within a batch keys are added in ordinal order, so which keys are kept does not depend on dictionary order; across batches, the keys that arrived first are kept. Keys are case sensitive.
- **`ReadAsync(query, ct)`:** the days with counters in an inclusive range of UTC days, oldest first; days without counters are left out. `From` after `To`, or a range over `MaxDays` (400) days, throws `ArgumentOutOfRangeException`. `MetricsReport.HasMore` is `true` when a store had to cut the result; the in-memory store never does. The result is a copy.
- **Default:** the core registers the file store when `ForgeCmsOptions.Metrics.DataDirectory` is set, otherwise the in-memory store (at most `MaxDays` days, the oldest are dropped; counters are lost on restart). A store you register, before or after `AddForgeCms`, replaces it. `MetricsStoreContractTests` in the contracts test project is the suite every implementation must pass.

## Metrics: `System.Diagnostics.Metrics` of the core

**Experimental until 1.0:** names, units and tags may change before then.

The core publishes figures about its own work on the meter `NetEvolve.ForgeCMS`; the FlatFile project adds `NetEvolve.ForgeCMS.FlatFile`. Every ForgeCMS meter name starts with `NetEvolve.ForgeCMS`, so one wildcard subscribes to all of them (`NetEvolve.ForgeCMS*`); a plugin that publishes metrics should use `NetEvolve.ForgeCMS.<Plugin>`. The meters are created through `IMeterFactory` (the core calls `AddMetrics()`, which a host already did) and carry the assembly version. In OpenTelemetry, subscribe with `AddMeter("NetEvolve.ForgeCMS*")`; the sample host names both meters in `aspire/ForgeCMS.ServiceDefaults`.

| Instrument | Type, unit | Tags |
| --- | --- | --- |
| `forgecms.route.index.build.duration` (FlatFile meter) | histogram, `s` | `outcome`: `success`, `failure` |
| `forgecms.search.index.build.duration` | histogram, `s` | `outcome`: `success`, `failure` |
| `forgecms.search.index.updates` | counter, `{item}` | none |
| `forgecms.markdown.parse.duration` | histogram, `s` | none |
| `forgecms.page.render.duration` | histogram, `s` | `target`, `outcome` |
| `forgecms.page.render.errors` | counter, `{error}` | `target` |
| `forgecms.page.cache.requests` | counter, `{request}` | `result`: `hit`, `miss`, `bypass`, `error` |
| `forgecms.static.requests` | counter, `{request}` | `result`: `hit`, `miss`, `bypass` |

Durations are seconds as a floating point number; the histograms advise second-scale bucket boundaries (1 ms to 60 s).

What is measured:

- **Render:** the whole page render, including documents and the export. A failure is recorded with `outcome=failure` (and counted in `forgecms.page.render.errors`) and the original exception is thrown on unchanged. A cancelled render records nothing. `target` is one of `content`, `overview`, `term`, `term_overview`, `author`, `author_overview`, `search`, `document`, `not_found`, `other` (a target kind not in the list).
- **Page cache:** `miss` means the render function ran (the cache gives no hit signal), `hit` means it did not. When concurrent requests ask for the same key, only the first counts as a miss and the others as hits. `bypass` means the page has no cache key or `PageCacheDuration` is zero; `error` means the cache failed and the page was rendered without it. A failing render is not a cache result.
- **Static on demand:** `hit` means stored bytes were served, `miss` means the page was rendered and written, `bypass` means a signed-in user, a cookie, an inactive store or a page that has no stored form.
- **Markdown:** the whole parse and render of one Markdown text. A fragment served from the cache records nothing, so the figure counts real work.
- **Search index:** a full build records its duration; a build cancelled by a configuration change or the shutdown records nothing. The updates counter adds the items updated outside a full build. File watcher and search queries are not measured.
- **Route index:** every build of the route table, the first one at start included.

Tags only ever carry values from the fixed sets above. No content path, address, language, search text, host, user, status code or exception text is a tag, so the number of series is bounded and no visitor data is involved. Page views and search counters are a different thing: see [Page view counters](metrics.md).

Measuring never changes a result: each record call checks whether anybody listens before it takes a time or builds a tag (nothing is allocated without a listener), and for the record calls of the core itself a listener that throws is logged once per instrument and otherwise ignored.

**Listeners in your host.** A listener you attach to the `IMeterFactory` of your host (a `MeterListener` or an OpenTelemetry reader) also hears the ASP.NET Core and runtime meters. The core cannot guard those calls: an exception thrown in a listener callback propagates into the measured call and can fail or stall the request that triggered it. A throwing callback also starves the other listeners of the same meter (for example OpenTelemetry readers): they receive no measurement of that call. Subscribe only to what you need, with the prefix `NetEvolve.ForgeCMS*`: for a `MeterListener` check `instrument.Meter.Name.StartsWith("NetEvolve.ForgeCMS", StringComparison.Ordinal)` in `InstrumentPublished`, for OpenTelemetry use `AddMeter("NetEvolve.ForgeCMS*")`. Listener callbacks are host code and must not throw.

## Traces: `System.Diagnostics.ActivitySource` of the core

**Experimental until 1.0:** span names and attributes may change before then.

The same measuring points as the metrics are also published as spans, so the Aspire dashboard (or any OpenTelemetry back end) shows a trace per request. The core publishes on the source `NetEvolve.ForgeCMS`; the FlatFile project adds `NetEvolve.ForgeCMS.FlatFile` for the route index. Both are created through `ActivitySourceFactory` (the core calls `AddTracing()`, which a host already did) and carry the assembly version. In OpenTelemetry, name both sources with `AddSource("NetEvolve.ForgeCMS", "NetEvolve.ForgeCMS.FlatFile")`; the sample host does so in `aspire/ForgeCMS.ServiceDefaults`. A plugin that publishes spans should use `NetEvolve.ForgeCMS.<Plugin>`.

All spans have the kind `Internal`.

| Span | Source | Attributes | Status `Error` when |
| --- | --- | --- | --- |
| `forgecms.page.render` | core | `target`, `outcome`: `success`, `failure` | the render failed |
| `forgecms.markdown.parse` | core | none | the parse failed |
| `forgecms.page.cache` | core | `result`: `hit`, `miss`, `bypass`, `error` | the cache failed (`result=error`) or the render inside it failed |
| `forgecms.static.request` | core | `result`: `hit`, `miss`, `bypass` | the request failed |
| `forgecms.search.index.build` | core | `outcome`: `success`, `failure` | the build failed |
| `forgecms.route.index.build` | FlatFile | `outcome`: `success`, `failure` | the build failed |

The attributes use the keys and value sets of the [metrics](#metrics-systemdiagnosticsmetrics-of-the-core) (`target` is one of `content`, `overview`, `term`, `term_overview`, `author`, `author_overview`, `search`, `document`, `not_found`, `other`). No count, address, search text, user, host, status text or exception text is ever an attribute.

What is traced:

- **Page cache:** a span on every page request; the result is the information. The render (and the static layer) runs inside it.
- **Markdown:** a span only when work happens; a fragment served from the cache has none.
- **Not traced:** the updates counter of the search index, the file watcher and search queries.

Parents: the render spans hang under the span that is current when the request enters the core, that is the ASP.NET Core request activity (`Activity.Current`), through `forgecms.page.cache` and `forgecms.static.request`. The core carries the parent across the page cache, which may call the render on another thread. The search index build and the route index build are roots (nobody asks for them); the search build span is started with a back-dated start time (end minus duration), because the indexer only reports a finished build. When concurrent requests ask for the same cache key, only the first one has a render span; the others wait for its result and have a `hit` cache span.

Errors: a failure ends its span with the status `Error` without a description. No exception is recorded and there is no `error.type`; the original exception is thrown on unchanged. A cancellation is not an error.

Cost and safety: before a span is started the source is asked whether anybody listens (without a listener nothing is allocated), and attributes are set only when the span records data. Tracing never changes a result: for the calls of the core itself (starting a span, setting attributes and the status, ending a span) a listener that throws is logged once per kind and otherwise ignored. Sampling belongs to the host; the core never samples.

**Listeners in your host.** An `ActivityListener` you attach in your host (or an OpenTelemetry tracer provider) also hears the ASP.NET Core and HTTP client sources. The core cannot guard those calls: an exception thrown in an `ActivityStarted`, `ActivityStopped` or `Sample` callback propagates into `StartActivity` or `Stop`/`Dispose` of the measured call and can fail or stall the request that triggered it. A listener registered later may not hear an activity that was already started. A throwing `ActivityStarted` callback can also keep a listener registered after it from hearing that activity. Subscribe only to what you need, with the prefix `NetEvolve.ForgeCMS*`: for an `ActivityListener` check `source.Name.StartsWith("NetEvolve.ForgeCMS", StringComparison.Ordinal)` in `ShouldListenTo`, for OpenTelemetry use `AddSource("NetEvolve.ForgeCMS*")`. Listener callbacks are host code and must not throw.

## Hot reload

In `Development` (and unless `EnableHotReload` is `false`) the page endpoint appends a small same-origin script, `/_forgecms/reload.js`, to every page. It opens an event stream at `/_forgecms/reload` and reloads the page when content, assets or the configuration change. Outside `Development` neither the script nor the stream exists; both addresses are reserved and answer `404`.

## Static export

`WebApplication.ExportForgeCmsAsync(...)`, see [Static export](static-export.md).

## Services you can use

These contracts are in `NetEvolve.ForgeCMS.Abstractions` and are documented with XML comments:

| Contract | Use |
| --- | --- |
| `IContentStore` | Read, query, save and delete content items. |
| `IAssetStore` | Read, list, save and delete assets. Writes through `SaveAsset` pass the upload check first. |
| `IUploadLimits` | Read-only upload size limit, registered by the core from `Uploads.MaxBytes`; see [Upload options](#upload-options-forgecmsoptionsuploads). |
| `IUploadScanner` | Optional virus or content scanner for uploads, supplied by the host; see [Upload options](#upload-options-forgecmsoptionsuploads). |
| `IContentRouteIndex` | Resolve an address to content and back, and list the publicly listed items of an overview page. An implementation (a store of your own) must implement `GetListedItemsAsync(collection, folder, sort, page, pageSize, ct)`: it returns the paths of one page in the requested order and the number of listed items over all pages. It owns the visibility rules (a draft, a duplicate route or a page without a public address is not listed). `pageSize` is 1 to 100; `folder` follows `ContentQuery.Folder` and `null` lists the whole collection; the order follows the sort rules of `IContentStore`. The exact rules are in the XML comments of the method. The core builds page count, paging links and the static export from the total it returns. The index also owns the alias rules (see [Content](content.md#aliases)): it answers an alias with a `RouteRedirect` to the declaring page and lists the served aliases through `GetAliasesAsync(ct)`, which the static export reads. `GetAliasesAsync` is a mandatory member without a default implementation: a store that does not implement it fails to compile instead of silently exporting no alias pages. It must also implement `GetTermItemsAsync(kind, slug, page, pageSize, ct)` and `GetTermsAsync(kind, ct)` for tags and categories and serve the term addresses (`TermRoute`, `TermOverviewRoute`); both members are mandatory, so a store that lacks them does not compile. `ReEvaluateAsync(at, ct)` is a mandatory member too: it evaluates the `publishAt` of every page against the instant it is given (the index reads no clock; `PublishAtRules.TryParse` in `NetEvolve.ForgeCMS.Abstractions.Content` holds the format rules) and returns `ReEvaluation(Changed, NextDue)`: the pages whose visibility changed since the previous call (`ScheduledChange(Id, Path, IsPublic)`, in both directions) and the next instant a page becomes visible. Until the first call a page with a `publishAt` is hidden like a draft. The core calls it from a background service, see [Content](content.md#scheduled-publishing). `RefreshAsync(ct)` is a mandatory member as well, without a default implementation: it brings the index up to date with the content store at once. The save and delete commands call it after the file is written and before they publish `ContentChanged`, so a handler of the event sees the change in every answer of the index (address, draft flag, permalink, removal). If it throws, the command logs the error, reports the diagnostic `RouteIndexRefreshFailed` (source: the written file; owner `core.refresh`), still publishes the event and succeeds; the index keeps its old state until its next successful build. An index implementation must clear those entries after every successful build: it calls `ReplaceAll("core.refresh", [])` on the `IContentDiagnosticsSink` (the FlatFile index does so in its rebuild, so a watcher pass, `ReEvaluateAsync` and `RefreshAsync` all clear them). An index that always reads its store at the time of the call completes without work. `TermMap` in `NetEvolve.ForgeCMS.Abstractions.Routing` implements the shared rules (address form, limits, merge of spellings, order) for a store to reuse; see [Content](content.md#tags-and-categories). |
| `ISiteConfigurationProvider` | The current `SiteConfiguration`. |
| `IMarkdownRenderer` | Render Markdown to HTML. |
| `IMarkdownPipelineConfigurator` | Extend the one Markdig pipeline. |
| `IContentDiagnostics` | Read the current diagnostics, see [Diagnostics](diagnostics.md). |
| `IContentDraftCheck` | Check a draft before it is saved. `CheckAsync` checks Markdown and permalink; `CheckPublishAtAsync(path, publishAt, ct)` checks the `publishAt` value (warning `InvalidPublishAt`). Both are mandatory members. |
| `IAssetUsage` | Which content uses an asset (bounded, from the link pass); only status `Current` with an empty list means unused, see [Diagnostics](diagnostics.md#which-content-uses-an-asset). |
| `IPreviewAuthorizer` | Decide who may see drafts. |
| `IAdminSignInValidator` | Optional, from the admin package: recheck the sign-in of an open admin circuit; see [Admin: Open sessions](admin.md#open-sessions). |
| `IProtectedDirectoryProvider` | Announce directories that exports must never write to. |
| `ReservedPrefixSet` | The fixed and the host's reserved prefixes, registered once by the core. A store author resolves it optionally from the service provider and applies `IsReserved` to every permalink and every address a page-local file would move to, so that such a permalink is treated like any invalid permalink (`ReservedPrefixSet.Default` holds only the fixed prefixes). A store that does not apply it stays safe, because the core refuses to serve the address, but the page is then unreachable. |

## The sample's services

The sample host also calls `AddServiceDefaults()` and `MapDefaultEndpoints()` from `aspire/ForgeCMS.ServiceDefaults`. They are not part of ForgeCMS. They add OpenTelemetry (exported over OTLP only when `OTEL_EXPORTER_OTLP_ENDPOINT` is set), a liveness check, service discovery and a resilient `HttpClient` default; they replace the trace tag `url.query` of every span by `[redacted]` and do not export the ASP.NET Core request lines to OpenTelemetry, so that no search text leaves the process; the health endpoints `/health` and `/alive` exist only in `Development`.
