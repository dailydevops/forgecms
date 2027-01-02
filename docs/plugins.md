# Plugins

A plugin is a NuGet package that extends ForgeCMS at compile time. It compiles against `NetEvolve.ForgeCMS.Abstractions` only, is added by one `AddXyz()` call on the builder and is checked while that call runs. Nothing is loaded at run time: there is no assembly scanning and no dynamic loading, and a plugin has no HTTP endpoints of its own.

## Writing a plugin

```csharp
public sealed class WidgetsPlugin : IForgePlugin
{
    public string Name => "widgets";

    public void Configure(IForgePluginBuilder plugin) =>
        plugin
            .AddDirective<WidgetDirective, DefaultWidget>("widget")
            .UseTemplate<WidgetBanner, DefaultWidgetBanner>()
            .AddHeadContribution<WidgetHead>()
            .AddContentSecurityPolicySource(ForgeContentSecurityPolicyDirective.FrameSource, "https://widgets.example.org")
            .AddAdminPages<WidgetsPlugin>()
            .AddAdminNavigationItem("Widgets", "/plugins/widgets/overview");
}

public static class WidgetsPluginExtensions
{
    public static IForgeCmsBuilder AddWidgets(this IForgeCmsBuilder builder) =>
        builder
            .ConfigureServices(services => services.AddSingleton<IEventHandler<ContentChanged>, WidgetsCacheFlusher>())
            .AddForgeCmsPlugin<WidgetsPlugin>();
}
```

- `AddForgeCmsPlugin<TPlugin>()` creates the plugin (public parameterless constructor), runs `Configure` once and checks every contribution immediately. A contribution that breaks a rule throws `ArgumentException` there, so the host does not start. Adding the same plugin type twice is ignored.
- The **name** matches `^[a-z][a-z0-9-]{0,31}$`. It is unique, decides the order in which plugins apply (ordinal) and is the prefix of the plugin's admin addresses.
- `ConfigureServices(Action<IServiceCollection>)` on the builder runs immediately on the host's service collection. Use it for options, services and Pulse event handlers (`IEventHandler<TEvent>`). Static assets of a plugin (a Razor class library) are served like those of a theme, through `MapStaticAssets()`.
- A new member of a public interface in Abstractions has no default implementation: a plugin or theme that implements such an interface must implement every member.

## What a plugin can contribute

| Contribution | Method | Rule |
| --- | --- | --- |
| Directive | `AddDirective<TSlot, TComponent>(name)` | `TSlot` derives from `ForgeDirective<TModel>` and lives in the plugin's assembly; the name has letters, digits and `-`; the plugin must not use a built-in name (`note`) or a name another plugin uses. `TComponent` inherits the slot and renders it by default. |
| Slot component | `UseTemplate<TSlot, TComponent>()` | Only for a slot of the plugin's own assembly or an [optional slot](templates.md#optional-slots), never for a required slot of the theme contract. A slot can be filled by one plugin only. |
| Document | `AddDocument<TSlot, TComponent, TModel>(address, contentType, createModel)` | A document at a fixed address without layout (`/llms.txt`); implies `UseTemplate<TSlot, TComponent>()`. A collision with another document stops the start. See [Documents](documents.md#documents-from-plugins). The registration exposes them as `ForgePluginRegistration.Documents`. |
| Head contribution | `AddHeadContribution<TComponent>()` | See [below](#head-contributions). |
| `robots.txt` rules | `AddRobotsGroup(userAgent, rules)` | See [below](#robotstxt-rules). |
| Content Security Policy source | `AddContentSecurityPolicySource(directive, source)` | See [below](#content-security-policy-sources). |
| Admin pages | `AddAdminPages<TMarker>()` | See [below](#admin-pages). |
| Navigation entry | `AddAdminNavigationItem(title, path, order)` or `AddAdminNavigationItem(title, path, requiredRight, order)` | See [below](#admin-pages). |
| Diagnostic texts | `AddDiagnosticTexts<TResources>(codes)` | See [below](#diagnostic-texts-of-a-plugin). |
| Event handler | `ConfigureServices` and `IEventHandler<TEvent>` | An exception in a handler never fails the command, see [below](#event-handlers). |

## Layers and conflicts

Registrations apply in four layers. The later layer wins, and the order of the `AddXyz()` calls on the builder never matters:

1. core defaults (the components the core itself supplies for optional slots),
2. the theme (`AddForgeCmsTheme<T>()`),
3. plugins, sorted by name (ordinal),
4. the host (`ReplaceTemplate<TSlot, TComponent>()` and `AddDirective<T>(name)`).

A plugin can therefore fill an optional slot the theme already filled, and the host can replace both. A host directive with the name of a plugin directive wins.

These conflicts stop the start (`OptionsValidationException` naming the parties):

- two plugins with the same name,
- two plugins with the same directive name,
- a plugin directive with a built-in directive name,
- two plugins that fill the same slot.

## Head contributions

A head contribution is a component deriving from `HeadContribution` (a `ForgeTemplate<HeadModel>`). Any number of contributions render: ordered by plugin name, then by registration order within the plugin. The core renders each one with its own renderer, so a contribution that throws is left out of the page with a logged warning (`The head contribution ... of the plugin ... failed and is left out of the page.`) and the rest of the page and the other contributions are not affected. What a contribution writes through Razor is HTML-encoded like everything else.

A contribution sees only `HeadModel`, and the core fills it for every page (see [The head model](templates.md#the-head-model)): title, site name, language, page kind, the address of the page, the image, description, publication and modification dates, the authors, the breadcrumb trail, the feed links and the draft flag of a preview. Use that data; do not resolve the page from the request, which would break the static export and the page cache. The texts are plain and not encoded, so a contribution must encode what it writes (Razor does); the addresses are absolute. A contribution that writes `noindex` decides from `Kind` and `IsDraft`; the core has no front matter key for it.

To support plugins, a theme must place `<HeadContributions Model="Model.Head" />` inside its `<head>`; a theme without that line shows no head contribution of any plugin. The [default theme](templates.md#the-default-theme) has it. Because the failure is only logged, it does not appear in the diagnostics list of the admin: the diagnostic codes describe problems of content files and none fits a failing component.

## robots.txt rules

A plugin hands rules for one crawler to the core with `AddRobotsGroup(userAgent, rules)`, where `rules` are `RobotsRule(RobotsRuleKind.Allow | Disallow, path)`. It passes data only; the core serves `/robots.txt` (see [Documents](documents.md#robotstxt)), checks every value, merges the groups of all plugins (by plugin name, then registration order; the same user agent ignoring case becomes one group; a rule is written once) and applies the limits (20 groups, 50 rules per group, 100 in total). Invalid or surplus entries are dropped and reported as `RobotsRuleInvalid` and `RobotsRulesTruncated`; the start never stops. Only a `null` argument throws `ArgumentNullException`. A plugin cannot add raw lines, comments or sitemap lines, and the contributions are static: they are read when the document is built, not per request. The registration exposes them as `ForgePluginRegistration.RobotsGroups`.

## Content Security Policy sources

A plugin may only extend `img-src`, `font-src`, `media-src`, `connect-src`, `frame-src` and `script-src` (`ForgeContentSecurityPolicyDirective`). It cannot name a `style-src`, `default-src` or `form-action` source. Note the trust boundary of `script-src` (`ForgeContentSecurityPolicyDirective.ScriptSource`): a plugin may name an exact https origin for scripts, and the code served from that origin then runs on every page of the site, including `/admin` (one policy for site and admin), without subresource integrity. The host does not have to enable this; check the origins a plugin names before you install it. Each source is an exact origin, `https://host` or `https://host:port`, and nothing else is accepted. These are rejected when the plugin is registered:

- keywords such as `'unsafe-inline'`, `'self'`, `'nonce-...'`, and `*`,
- wildcard host names (`https://*.example.org`),
- other schemes: `http:`, `data:`, `blob:`, `wss:` and a bare scheme such as `https:`,
- paths, queries, fragments and user info (`https://example.org/`, `https://example.org/a`),
- IP addresses of every notation: dotted IPv4, decimal, hexadecimal and octal forms, short forms, and IPv6 literals,
- hosts with empty labels, a trailing dot, labels over 63 or a host over 253 characters, white space, control characters, `;` or `,`,
- non-ASCII hosts: give an internationalized host name as punycode (`xn--...`),
- ports that are `0`, over `65535`, or written with leading zeros.

An accepted source is normalized (lower-case host, the default port `443` dropped) and added to `SecurityHeaderOptions` at start without duplicates. The sources of the plugins add to what the host configures; they never replace it. The plugin's README lists the origins it adds and why. See [Security guidance](security.md#content-security-policy).

## Admin pages

When the admin is installed, `AddAdminPages<TMarker>()` makes the routable components (`@page` or `[Route]`) of the assembly of `TMarker` pages of the admin.

- **Every route of that assembly must start with the segments `/plugins/<name>`** (exact case, at a segment boundary: `/plugins/widgetsx` does not count). Any other route makes `AddAdminPages` throw, so the host does not start. Put the pages of a plugin into an assembly that contains no other routable component.
- The pages are endpoints of the admin's own branch and fall under the admin policy like every admin page: anonymous callers get `401`, callers without the admin role `403`. Commands a page sends run through the command authorization like everyone else's ([Permissions in commands](security.md#permissions-in-commands)). A `SaveAsset` a plugin sends also passes the upload check of the core (path below `media/`, allowed type with matching signature, size, scanners), and a plugin cannot switch it off; a refusal throws `UploadRejectedException`.
- A navigation entry has a title of 1 to 64 characters without control characters (always HTML-encoded when rendered) and a path below `/plugins/<name>` of at most 128 characters using lower-case letters, digits, `-`, `_` and `/`. Plugin entries follow the built-in entries, ordered by `order`, then by title.
- **Required right.** A page can demand one right from the existing `CmsRight` list with `[RequiresAdminRight(CmsRight.ManageSettings)]` (public, in `NetEvolve.ForgeCMS.Abstractions.Plugins`; one per class, inherited). The right belongs to the single page, not to the `/plugins/<name>` prefix; a page without the attribute stays open to every admin user, with no hint at start. For a user without the right the address answers exactly like an unknown admin address (status, headers and body, so not `403`): a direct request is decided before the page renders, inside an open session the router checks on every navigation and renders nothing of the page before the check has finished. A check that throws counts as "no". Anonymous callers still get `401`.
- **Navigation entry with a right.** The interface member `IForgePluginBuilder.AddAdminNavigationItem(string title, string path, CmsRight requiredRight, int order = 1000)` is new (it is mandatory on the interface; the existing overload and all existing calls stay unchanged, and the exposed record `ForgeAdminNavigationItem` gained `RequiredRight`, `null` meaning every admin user). The entry renders only for users who hold the right, fails closed and follows a changed sign-in state. The entry's right is stated explicitly and is not derived from the page: state the same right on both.
- Without the admin installed, admin pages and navigation entries are ignored.

## Diagnostic texts of a plugin

A plugin that reports problems through the diagnostics sink brings its own codes. With `AddDiagnosticTexts<TResources>(params ForgePluginDiagnosticCode[] codes)` it declares them, each with the names of its arguments (`new ForgePluginDiagnosticCode("GitHubFetchFailed", "name")`), and names a resource marker type. The texts live in that type's resources: a neutral English `.resx` and one file per language (`.de.resx`), the key is `Diag.{Code}`, and a text may use `{argumentName}` placeholders for the declared arguments only. There is no `kind` and no `reason` mapping. Only types, strings and resources cross the boundary; no plugin code runs while the admin renders. The registration exposes the declaration as `ForgePluginRegistration.DiagnosticTexts`.

Rules, checked when the plugin is registered (a violation throws `ArgumentException`, a host-code error that stops the start):

- A code matches `^[A-Za-z][A-Za-z0-9]{0,63}$` and starts with the plugin name, ignoring case (hyphens of the name are left out: the plugin `comments-giscus` uses `CommentsGiscus...`).
- A code is never a core code (`ContentDiagnosticCodes`) and is declared once per plugin; a plugin has at most 50 codes.
- An argument name has 1 to 32 ASCII letters or digits and starts with a letter; a code has at most 6 and no name twice.
- A code that two plugins declare stops the start (`PluginConflictValidator`).

The admin looks at the table of the core first and asks the plugin texts only for a code without a core row, so a plugin never changes the text of a core code. The plugin text is cleaned with `ContentDiagnosticText.Clean` and output encoded: markup in a text is shown as text. For a missing key, a placeholder that is not declared or has no value, a culture without resources or an exception of the resources, the admin shows the English `Message` of the entry; a missing text never stops the start. List the codes in the table of [Diagnostics](diagnostics.md#codes-of-plugins).

## Visitor texts of a plugin

A plugin that renders texts to visitors can localize them with `ForgeTexts` (`NetEvolve.ForgeCMS.Abstractions.Plugins`). This is a recommendation: no plugin rule enforces it, and a third-party plugin may localize in its own way. Texts of the dashboard and the admin pages are not covered; they stay on `IStringLocalizer` and the UI culture.

- The texts live in the plugin's own resources: a neutral English `.resx` (the fixed fallback) and `.de.resx` for German. Create a `ResourceManager` for the marker type and call `ForgeTexts.For(resources, language, logger)`.
- The **page language reaches the component through its model, never through the ambient culture.** `ConsentPlaceholderModel`, `GitHubModel` and `NuGetModel` carry `Language`, a BCP 47 tag such as `de-AT`, or `null` for English. The property is optional (`init`); existing constructors are unchanged.
- For a directive, the host sets `Language` on the model when the model has a settable `string Language` property: it is the content language of the page (the same value as `SiteLayoutModel.Language`), also for cached pages and the static export. A model without that property is bound as before.
- The visitor texts of the first-party plugins giscus, GitHub and NuGet are translated this way (English and German); their markers are `GiscusTexts`, `GitHubTexts` and `NuGetTexts`.
- Lookup: tag, then the parent culture (`de-AT` to `de`), then English. An unknown or invalid tag gives English.
- `texts["Key"]` returns the text. A key missing in every language shows the key name and logs one warning, it never throws.
- `texts.Format("Key", args)` fills `{0}`-style placeholders and returns a `RenderFragment`. Arguments are HTML-encoded (a `RenderFragment` argument renders as given) and numbers are written culture-invariant. Use two keys for plural forms.
- First-party plugins check their texts with the shared test setup `PluginTextsCompletenessTests` (tests project): the same keys in English and German, no empty value, the same placeholders, every key used in a `.razor` file, and the culture fallback.

## Event handlers

The core publishes an event only after the write it reports has succeeded. A handler that throws is caught at the one place every event passes (the event dispatcher of the core): the failure is logged as an error naming the handler, the event and the affected content or asset path (none for events without a path, such as a site configuration change), the other handlers still run, and the command counts as successful. This applies to **all** event handlers, not only those of plugins. It does not hide the failure of the write itself or of the authorization, which happen before the event, and a cancelled request still cancels.

## Dropping cached pages

Rendered pages stay in the page cache until a content, asset or configuration change drops them. A directive that shows data from a background service of the plugin (fetched numbers, for example) would show stale data. Inject `ISiteCacheInvalidator` (namespace `NetEvolve.ForgeCMS.Abstractions.Caching`, registered by the core as a singleton; plugins call it and never implement it) and call `InvalidateAllAsync` **after** the data is updated:

```csharp
public sealed class StatsRefresher(StatsStore store, ISiteCacheInvalidator invalidator)
{
    public async Task RefreshAsync(CancellationToken ct)
    {
        store.Update(await FetchAsync(ct)); // update the data first ...
        await invalidator.InvalidateAllAsync(ct); // ... then drop the cached pages
    }
}
```

- **Scope**: all cached rendered pages including feeds and the sitemap, and the files of [static on demand](static-on-demand.md) (the stored files first, then the page cache; an inactive store still clears the page cache). Not the Markdown fragments. There is no narrower scope.
- **No side effects**: no `ContentChanged` event, no audit entry, no search index rebuild.
- **Frequent calls are merged**: the first call clears at once; calls within the following 60 seconds (a fixed time on the host `TimeProvider`, not an option) cause exactly one more clear at the end of that time, so the last change is never lost. The returned task completes when the call is accepted; a merged or delayed call is not visible to the caller.
- **Failures**: a failure of the cache or the file system is logged as an error and never thrown. Only a call whose token is already cancelled throws `OperationCanceledException`; the delayed clear runs without the caller's token.
- **Log**: one information line per executed clear with the number of merged calls.
- **Small window**: a render that started before the call may still store the old data; it stays until the next invalidation. Update the data before the call and refresh again on the next change.
- **Static export** runs no hosted services, so a plugin does not run there; the export renders every page once from the current data.

## GitHub plugin

`NetEvolve.ForgeCMS.Plugins.GitHub` adds the directive `::github{repo="owner/name"}`, registered with `builder.AddGitHub(["owner/name", ...])`. It is the pattern for a plugin that shows data from a service: a hosted background service fetches from one fixed host, the directive reads only an in-memory snapshot and never fetches during a request, the host's allow-list is the only source of names (author input never triggers a request), and `ISiteCacheInvalidator.InvalidateAllAsync` is called after a fetch that changed the figures. The optional token comes from the host configuration only. Rules, schedule, token and data flow: see the [plugin README](../src/NetEvolve.ForgeCMS.Plugins.GitHub/README.md); its codes are in [Diagnostics](diagnostics.md#codes-of-plugins).

<!-- nuget-plugin:begin -->
## First-party plugin: NuGet

`NetEvolve.ForgeCMS.Plugins.NuGet` adds the directive `::nuget{id="Package.Id"}`: one line with the package name as a link to nuget.org, the total downloads and the latest stable version. A hosted background service fetches the figures of the packages the host lists in `AddNuGet([...])` (at most 20) from one fixed `https` host, first shortly after the start and then every 6 hours (10 s timeout, no redirects, 256 KB limit, retries after 1, 5 and 15 minutes). The directive only reads the in-memory result and never fetches while a visitor waits. After a fetch that changed the figures it calls `ISiteCacheInvalidator.InvalidateAllAsync`. A name that is not on the host's list shows the name link only and reports `NuGetPackageNotListed`. See the [plugin README](../src/NetEvolve.ForgeCMS.Plugins.NuGet/README.md) for the rules and the data flow.
<!-- nuget-plugin:end -->

## First-party plugin: Dashboard

`NetEvolve.ForgeCMS.Plugins.Dashboard`, registered with `builder.AddDashboard()`, adds one admin page `/plugins/dashboard` with a navigation item. It needs the right `ViewDiagnostics` through `[RequiresAdminRight]` and the matching `AddAdminNavigationItem` right; without it the address answers like an unknown address (see [Admin pages](#admin-pages)). It shows content and file totals, page views of the last 30 UTC days with the top 20 addresses and `(other)`, searches when there are any, and a short list of built-in runtime and ASP.NET Core meters collected since start. The page is read-only and sends nothing anywhere. See the [plugin README](../src/NetEvolve.ForgeCMS.Plugins.Dashboard/README.md) and [Page view counters](metrics.md#the-dashboard).

## Data flow

The core itself sends nothing outward. A plugin that contacts a service, loads something from another origin or passes data to a third party must say so: **every plugin states its data flow in its README** (what is sent, to whom, when, and the origins it adds to the Content Security Policy). Operators decide on that statement; see [Data flow](data-flow.md).

## First-party plugin: SEO

`NetEvolve.ForgeCMS.Plugins.Seo`, registered with `builder.AddSeo(o => ...)`, writes search engine metadata from the [head model](templates.md#the-head-model) only (nothing from the request, no script, no third-party resource). The head contribution writes `<meta name="description">`; Open Graph (`og:title`, `og:description`, `og:type` = `article` for `Kind = Article` else `website`, `og:url` from `CanonicalUrl ?? Url`, `og:site_name`, `og:locale` and `og:locale:alternate`, `og:image`, and for articles `article:published_time` / `article:modified_time`); `twitter:card` (`summary_large_image` with an image, else `summary`); `<meta name="robots" content="noindex">` for the search page, the not-found page and a draft preview; feed discovery links from `Head.Feeds`; and JSON-LD (`Article`, `BreadcrumbList` from two items, `WebSite` on the start page). `canonical` and `hreflang` stay with the theme. Through `AddRobotsGroup` it adds `User-agent: *` with `Disallow: /search` to [`/robots.txt`](documents.md#robotstxt).

`SeoOptions` (host code, read at start, not a site settings section; a value out of range stops the start): `OpenGraph`, `JsonLd`, `FeedLinks`, `Robots` (the `robots.txt` rules only; the `noindex` tag is always written and cannot be switched off), all on by default; `DefaultImage` (absolute `http`/`https` or site-relative like front matter `image`; used when a page has no image); `DescriptionMaxLength` (160, 50 to 300; shortens `og:description` at a word boundary); `RobotsDisallow` (at most 20 more `Disallow` paths, checked by the core, invalid ones reported as `RobotsRuleInvalid`). An unusable `DefaultImage` or page image is left out and reported as `SeoImageInvalid`; it never throws. See the [plugin README](../src/NetEvolve.ForgeCMS.Plugins.Seo/README.md) for the data flow and [Diagnostics](diagnostics.md).

`NetEvolve.ForgeCMS.Plugins.Geo`, registered with `builder.AddGeo(o => ...)`, serves [`/llms.txt`](documents.md#documents-from-plugins) as a plugin document (`text/plain`, replaceable slot `LlmsTemplate`), writes `<link rel="alternate" type="text/plain">` to it in the head and adds `robots.txt` groups for AI crawlers (`Allow: /` by default, `Disallow: /` for names in `DisallowedCrawlers`). `GeoOptions` (host code, read at start, not a site settings section): `Description`, `MaxItems` (200, 1 to 1000), `HeadLink`, `Robots`. See the [plugin README](../src/NetEvolve.ForgeCMS.Plugins.Geo/README.md).

## First-party plugin: giscus comments

`NetEvolve.ForgeCMS.Plugins.Comments.Giscus`, registered with `builder.AddGiscus(o => ...)`, fills the `Comments` slot with comments from [giscus](https://giscus.app) (GitHub Discussions). It fills the optional `ConsentPlaceholder` slot too, so a visitor first sees a notice, the provider name, a privacy policy link and one "Load comments" button (two-click flow). Until the click the page makes no request to giscus. The same-origin loader script (`/_content/NetEvolve.ForgeCMS.Plugins.Comments.Giscus/giscus-loader.js`, a static web asset of the plugin) injects `https://giscus.app/client.js` only after the click. The click is the only condition; nothing is stored (no cookie, no `localStorage`). The texts of the placeholder are English; plugins have no text mechanism.

Data flow: after the click the visitor's browser contacts `giscus.app` and GitHub; the core sends nothing. The plugin registers exactly `script-src https://giscus.app` and `frame-src https://giscus.app` through `AddContentSecurityPolicySource` (see [Security](security.md)).

`GiscusOptions` (host code; a missing or invalid value throws `ArgumentException` from `AddGiscus`; `AddGiscus` also registers the flat options as the typed site settings section `giscus`, so the admin can validate and edit them; values saved in the admin apply to the rendered placeholder without a restart, a stored key overrides the value given to `AddGiscus`, and an unset or invalid stored section falls back to the host-code values with a warning in the log; `PrivacyPolicyUrl` is not a flat type and stays host code): required `Repo` (`owner/name`), `RepoId`, `Category`, `CategoryId` (copy them from the giscus configuration page); optional `Mapping` (`pathname`, `url`, `title` or `og:title`; default `pathname`), `ReactionsEnabled` (true), `InputPosition` (`bottom` or `top`), `Theme` (a giscus theme name, default `preferred_color_scheme`; no custom CSS address) and `PrivacyPolicyUrl` (default: the GitHub general privacy statement). The language is `CommentsModel.Language`. The settings reach the loader as `data-*` attributes of the placeholder, see the [consent placeholder contract](templates.md#consent-placeholder-contract).

A plugin that registers its options with `AddSiteSettings<T>` reads the effective values per render through `ISiteSettings<T>` (`NetEvolve.ForgeCMS.Abstractions.Settings`): stored keys override the instance of `T` that host code registered (otherwise `new T()`), the result is cached for 5 seconds and dropped on every save through `ISiteSettings.SaveAsync`, which also publishes `SiteConfigurationChanged`, so cached pages are rendered again (a `SiteConfigurationChanged` event, for example one replayed from another instance, drops it too; a store changed by another process without such an event shows after the 5 seconds), and it never throws for stored data: an invalid section is logged as a warning and the defaults are used. When the store cannot be read (for example a syntax error in `forgecms.yaml`), the section of the last valid site configuration is used, and a reloaded configuration drops the cached value. The returned instance is shared; treat it as read-only.

## First-party plugin: Mermaid diagrams

`NetEvolve.ForgeCMS.Plugins.Diagrams.Mermaid`, registered with `builder.AddMermaid()` (no options).

- **Directive.** A fenced code block with the language `mermaid`. Without JavaScript, or when a diagram does not parse, the code block with the source stays visible.
- **Loading.** The plugin adds one small same-origin script to the page head; mermaid.js (a static web asset of the plugin) is requested only when the page contains a `mermaid` code block.
- **Theme.** The diagram follows `data-theme` of the page and `prefers-color-scheme` and renders again when either changes.
- **CSP.** The plugin adds no Content Security Policy source. Mermaid runs with `securityLevel: "strict"` and its styles are applied through the CSSOM, so the default `style-src 'self'` holds. Checked by hand in Chromium, Firefox and WebKit (see the README); only Chromium is checked automatically.
- **Update policy.** The vendored mermaid file changes only through a deliberate pull request that updates the pinned hash and size in the test and in `ORIGIN.md`; the how-to is in the README of the package.

## First-party plugin: Kroki diagrams

`NetEvolve.ForgeCMS.Plugins.Diagrams.Kroki`, registered with `builder.AddKroki(o => ...)`.

- **Directives.** A fenced code block whose language is one of `KrokiOptions.Languages` (default: `plantuml`, `c4plantuml`, `graphviz`, `dot`, `d2`, `ditaa`, `erd`, `nomnoml`, `pikchr`, `svgbob`, `blockdiag`, `seqdiag`, `wavedrom`, `vega`, `vegalite`; `mermaid` is not in the list on purpose). The block is sent to the service and replaced by the returned SVG inside `<div class="forge-diagram">`, once per content version (the SVG is part of the cached fragment).
- **Options.** `BaseUrl` (default `http://kroki`, only the effective address is ever requested), `Languages` (lower case names), `Timeout` (10 s), `MaxSvgBytes` (1 MiB). The plugin uses the named `HttpClient` `KrokiOptions.HttpClientName`, so a proxy or handler can be configured through `AddHttpClient`.
- **`BaseUrl`.** Resolved in this order: an explicit `BaseUrl`; then the configuration key `services:kroki:http:0` (the AppHost provides it, so a host with Aspire needs no `BaseUrl`); then the default `http://kroki` with one warning at startup. The Markdown pipeline is synchronous and `HttpClient.Send` does not pass the service discovery handler, so the default does not resolve in DNS and the source stays.
- **CSP.** No source is added; the SVG is part of the page. The default `style-src 'self'` blocks inline `style` attributes, so the plugin turns those of the SVG into presentation attributes (`stroke`, `fill`, ...) and its background into a rectangle. Other declarations are dropped. `<style>` elements inside an SVG are not rewritten and stay blocked.
- **Failure.** An unreachable service, an error answer, a timeout, an oversized answer or an unsafe SVG leaves the source visible and logs one warning (language and reason, never the source). A transient failure (no connection, timeout, 408, 429, 5xx) is not cached: fragment, page cache and on-demand files skip it and the service is asked again after 30 seconds. Every other failure is cached with the fragment until the content changes.
- **Memo.** Rendered SVGs are kept in memory (at most 256 diagrams or 8 million characters), so the admin preview does not ask again for an unchanged diagram.
- **Temporary results.** A Markdown pipeline configurator that produced a temporary result sets the document data `"NetEvolve.ForgeCMS.DoNotCache"` to `true` (`document.SetData`); the core then keeps the result out of its caches.
- **Element ids.** Every SVG `id` and its references (`href="#x"`, `url(#x)`) get a deterministic prefix from a hash of language and source plus the position in the document, so several diagrams on one page do not clash.
