# Data flow

What ForgeCMS stores, what it sends, and what it sets in the browser. This page describes the packages of Milestone 1 and the sample host. Your own host adds whatever you add to it.

## What is stored

| Where | What | Notes |
| --- | --- | --- |
| The content root (files) | Pages as Markdown with front matter, `forgecms.yaml`, page-local files, `media/` | Read by the flat-file store. Written only by the admin (Markdown files) and by code that uses the asset store (below `media/` only). Writes are atomic. |
| Memory of the process | The index of all content, rendered Markdown fragments, rendered pages, the diagnostics | In-process (`HybridCache` without a second level). The core registers no `IDistributedCache`; if your host registers one, HybridCache can use it as its second level, so decide that deliberately. The core writes nothing to disk for caching. The core raises the global `HybridCacheOptions.MaximumPayloadBytes` to 17 MiB (the 16 MiB output bound plus headroom), which also covers your own cache entries; a value you configure wins. |
| The application log | Content problems with file paths, rejected addresses (cleaned of control characters), render errors | Paths come from your content. |
| The metrics directory (files), only if `ForgeCmsOptions.Metrics.DataDirectory` is set | Per UTC day: page views per page address, number of searches, number of searches without results | No IP address, user agent, referrer, query string, cookie, visitor identifier or search text. Without a directory the counters live in memory only. See [Page view counters](metrics.md). |
| The host | The authentication cookie, the data protection keys | Not part of ForgeCMS. See [Security](security.md). |

ForgeCMS has no database in Milestone 1 and keeps no visitor data of its own: no visitor accounts and no tracking of single visitors. It counts page views per address and day, in aggregate (see [Page view counters](metrics.md)). Consent is not needed for this: the counting uses no cookie, no browser storage and no identifier, and nothing is sent to a third party. The only cookie of the core on public pages is the antiforgery cookie of a page with a form (see below).

## What is sent

- **To visitors**: HTML pages, the theme's static files, assets from the content root, and the response headers described in [Security](security.md). The default theme loads nothing from another origin: stylesheet, scripts and the syntax highlighter come from the site itself.
- **To third parties**: nothing by default. The ForgeCMS packages make no outgoing HTTP request. Only if you turn on the optional external link check (`ForgeCmsOptions.ExternalLinkCheck.Enabled`, off by default) does the core request the external links of published content, with `HEAD`/`GET`, without cookies, credentials or `Referer`, and only public addresses; the server then sends the link addresses and its own IP address to those sites, see [Security](security.md#the-external-link-check). The internal link pass itself never requests a URL.
- **`/robots.txt`**: a public text document with the address of the sitemap (from the configured `baseUrl`, never from the request) and the crawler rules that plugins contribute as data. It names no visitor and sends nothing elsewhere; see [Documents](documents.md#robotstxt).
- **Plugins**: the core adds nothing outward for them. A [plugin](plugins.md) can contact services and add origins to the Content Security Policy; each plugin states its data flow in its README, and you decide per plugin.
- **Telemetry**: only the sample host, through `aspire/ForgeCMS.ServiceDefaults`, sets up OpenTelemetry. It exports over OTLP **only** when the environment variable `OTEL_EXPORTER_OTLP_ENDPOINT` is set; otherwise nothing is sent. If you copy these defaults to your host, check what the sources named there (ASP.NET Core, Kestrel, `HttpClient`) put into traces, metrics and logs before you point them at a collector. The sample defaults replace `url.query` of every span by `[redacted]` and do not export the request lines of `Microsoft.AspNetCore.Hosting.Diagnostics`; your own telemetry must redact itself.
- **Metrics (`System.Diagnostics.Metrics`)**: the core and the FlatFile project publish durations and counters about their own work (render, caches, index builds) on the meters `NetEvolve.ForgeCMS` and `NetEvolve.ForgeCMS.FlatFile`. They stay in the process; they leave it only if your host exports them (for example the sample through OpenTelemetry). No tag carries a path, address, search text or visitor data. Experimental until 1.0, see [Host API](host-api.md#metrics-systemdiagnosticsmetrics-of-the-core).
- **Traces (`System.Diagnostics.ActivitySource`)**: the same measuring points are published as spans on the sources `NetEvolve.ForgeCMS` and `NetEvolve.ForgeCMS.FlatFile`. They stay in the process; they leave it only if your host exports them. No attribute carries a path, address, search text, user or exception text. Experimental until 1.0, see [Host API](host-api.md#traces-systemdiagnosticsactivitysource-of-the-core).
- **In Development only**: a same-origin event stream (`/_forgecms/reload`) that tells the open browser tab to reload.

## Cookies and browser storage

| Name | Set by | When | Purpose |
| --- | --- | --- | --- |
| none | the ForgeCMS core | on pages without a form | The core sets no cookie on public pages that contain no form. Visiting such a page does not set a cookie. |
| `.AspNetCore.Antiforgery.*` | the ForgeCMS core (ASP.NET Core antiforgery) | on pages that contain a form, and on the form POST | Protects the form against cross-site requests. It is set only there, see [Forms](forms.md#operating-notes). |
| `.AspNetCore.Antiforgery.*` | the admin (ASP.NET Core antiforgery) | on admin pages | Protects forms of the admin against cross-site requests. |
| your authentication cookie | the host's authentication scheme | at sign-in | ForgeCMS does not write it. It must cover the whole site so the draft preview works, see [Security](security.md). |
| `localStorage` key `forgecms-theme` | the default theme (`theme.js`) | when a visitor uses the light/dark toggle | Remembers `light` or `dark` in the visitor's browser. It is never sent to the server. |
| `localStorage` key `forgecms-consent` | the default theme (`consent.js`), only when `consent:` is configured | when a visitor chooses in the consent banner | Remembers `accepted` or `declined`, the date and the version of the banner text for the configured months. It is never sent to the server and no cookie is set. See [site configuration](site-configuration.md#consent). |

## Where untrusted data comes from

Content files, the front matter, `forgecms.yaml` and uploaded assets are data that the operator or editors supply; treat them as untrusted. The code validates them where they enter: content paths, permalinks, request paths, URL schemes of Markdown links, media types of assets, and the CSS class names of the default theme. Raw HTML in Markdown is the deliberate exception, see [Security](security.md#raw-html-in-markdown).
