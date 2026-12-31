# NetEvolve.ForgeCMS.Plugins.Diagrams.Kroki

Renders diagrams on the server. A fenced code block whose language is a diagram type (for example `plantuml`, `graphviz`, `d2`) is sent to a [Kroki](https://kroki.io) service and replaced by the returned SVG, inline, inside a `<div class="forge-diagram">`. The SVG is part of the cached Markdown fragment (one request per content version); the page needs no client JavaScript.

```csharp
builder.Services.AddForgeCms()
    .AddFlatFileStore()
    .AddKroki(o => o.BaseUrl = new Uri("https://kroki.example.org"));
```

````markdown
```plantuml
Alice -> Bob: Hello
```
````

## Options

| Option | Default | Meaning |
| --- | --- | --- |
| `BaseUrl` | `http://kroki` | Base address of the service. Precedence: an explicit `BaseUrl`, then the configuration key `services:kroki:http:0` (environment `services__kroki__http__0`, what Aspire hands to a project that references the `kroki` resource), then the default; with neither set the default is used and one warning is logged at startup. Only the effective address is ever requested. |
| `Languages` | `plantuml`, `c4plantuml`, `graphviz`, `dot`, `d2`, `ditaa`, `erd`, `nomnoml`, `pikchr`, `svgbob`, `blockdiag`, `seqdiag`, `wavedrom`, `vega`, `vegalite` | Code block languages that are rendered; lower case, the Kroki diagram type. Mermaid is not in the list on purpose (the Mermaid plugin renders it in the browser). |
| `Timeout` | 10 s | Time one request may take. |
| `MaxSvgBytes` | 1 MiB | Larger answers are refused. |

The plugin uses the named `HttpClient` `KrokiOptions.HttpClientName`; configure it through `AddHttpClient` for a proxy or a handler.

## Failure behavior

If the service is unreachable, answers with an error, times out, or returns something that is not a safe SVG (no `<svg>` root, `<script>`, `<foreignObject>`, `<iframe>`, `<embed>`, `<object>`, event handler attributes or `javascript:`), the code block stays as it was (the diagram source is shown) and one warning is logged with the language and the reason, never the source. The rendering of the page never fails.

A transient failure (no connection, timeout, 408, 429, 5xx) is not cached: the fragment cache, the page cache and the on-demand page files skip the result, the response is sent with `private, no-cache`, and the service is asked again after 30 seconds. Every other failure is cached with the fragment until the content changes.

Verified against the pinned Kroki container (0.39.0) and Chromium, Firefox and WebKit under the default CSP (`style-src 'self'`):

- **Service discovery.** `HttpClient.Send` (the Markdig pipeline is synchronous) does not pass the service discovery handler, so a name such as `http://kroki` would be looked up in DNS and fail. The plugin therefore reads the resolved address from the configuration key `services:kroki:http:0` (the `services__kroki__http__0` setting of the AppHost) when `BaseUrl` is not set, so a host with Aspire needs no `BaseUrl`. Without the key and without `BaseUrl` the default `http://kroki` is used and one warning is logged at startup; the default does not resolve, so the diagram source stays. Blocking on the async path is not done: the repository analyzers forbid it.
- **Inline styles.** The browser blocks `style` attributes under `style-src 'self'`, and PlantUML draws its lines and arrows with them. The plugin therefore turns them into presentation attributes (`stroke`, `fill`, `stroke-width`, ...) before the SVG is inlined, and the background of the diagram into a rectangle; other declarations are dropped, as are `url(...)` values that point outside the SVG. `<style>` elements inside an SVG are not rewritten and stay blocked (PlantUML emits none). Only PlantUML was checked in a browser. No CSP source is added.
- **Element ids.** Every `id` of the SVG and the references to it (`href="#x"`, `xlink:href`, `url(#x)`) get the prefix `kroki-<hash of language and source>-<position in the document>-`, so several diagrams on one page do not clash. The output is deterministic. Selectors inside an SVG `<style>` element are not rewritten (PlantUML does not emit any), and the same diagram source twice in one fragment is told apart by its position only; two fragments that both start with the same diagram on one page (for example a list of excerpts) would still share ids.

Notes:

- The Markdig pipeline is synchronous, so a request blocks one thread until it ends (at most `Timeout`) for every diagram that is not in the memo. The pause after a transient failure is per diagram: while the service hangs, a page with several diagrams can block for up to their number times `Timeout`, about every 30 seconds.
- Rendered SVGs are kept in memory (at most 256 diagrams or 8 million characters), so the admin preview, which renders without the fragment cache, does not ask again for an unchanged diagram.
- Visitor-facing texts: none. The plugin writes no text of its own.
- No Content Security Policy source is added, because the SVG is part of the page.
