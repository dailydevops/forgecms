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
| `BaseUrl` | `http://kroki` | Base address of the service. The default is the name of the `kroki` resource of the AppHost and needs service discovery (`AddServiceDefaults()`). Only this address is ever requested. |
| `Languages` | `plantuml`, `c4plantuml`, `graphviz`, `dot`, `d2`, `ditaa`, `erd`, `nomnoml`, `pikchr`, `svgbob`, `blockdiag`, `seqdiag`, `wavedrom`, `vega`, `vegalite` | Code block languages that are rendered; lower case, the Kroki diagram type. Mermaid is not in the list on purpose (the Mermaid plugin renders it in the browser). |
| `Timeout` | 10 s | Time one request may take. |
| `MaxSvgBytes` | 1 MiB | Larger answers are refused. |

The plugin uses the named `HttpClient` `KrokiOptions.HttpClientName`; configure it through `AddHttpClient` for a proxy or a handler.

## Failure behavior

If the service is unreachable, answers with an error, times out, or returns something that is not a safe SVG (no `<svg>` root, `<script>`, `<foreignObject>`, `<iframe>`, `<embed>`, `<object>`, event handler attributes or `javascript:`), the code block stays as it was (the diagram source is shown) and one warning is logged with the language and the reason, never the source. The rendering of the page never fails.

Verified against the pinned Kroki container (0.39.0) and Chromium under the default CSP (`style-src 'self'`):

- **Service discovery.** `HttpClient.Send` (the Markdig pipeline is synchronous) does not pass the service discovery handler, so the default `http://kroki` is looked up in DNS and fails; no exception escapes, the source stays and a warning is logged. Set `BaseUrl` to the resolved address of the service, as the sample does with the setting `services:kroki:http:0` that the AppHost provides. Blocking on the async path instead is not done here: the repository analyzers forbid it, and a contract with the Markdown pipeline would be a separate issue.
- **Inline styles.** The PlantUML SVG carries `style` attributes. The browser blocks them under `style-src 'self'` and logs one console error per attribute; the diagram keeps its geometry (`width`, `height` and the presentation attributes), only decoration from `style` is lost. No CSP source is added for this (a contract change would need its own issue).
- **Element ids.** Every `id` of the SVG and the references to it (`href="#x"`, `xlink:href`, `url(#x)`) get the prefix `kroki-<hash of language and source>-<position in the document>-`, so several diagrams on one page do not clash. The output is deterministic. Selectors inside an SVG `<style>` element are not rewritten (PlantUML does not emit any), and the same diagram source twice in one fragment is told apart by its position only; two fragments that both start with the same diagram on one page (for example a list of excerpts) would still share ids.

Notes:

- The Markdig pipeline is synchronous, so a request blocks one thread until it ends (at most `Timeout`), once per content version and diagram. The rendered fragment, including a fallback to the source, is cached until the content changes.
- The admin preview renders without the fragment cache and therefore asks the service on every preview.
- Visitor-facing texts: none. The plugin writes no text of its own.
- No Content Security Policy source is added, because the SVG is part of the page.
