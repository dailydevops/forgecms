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

Notes:

- The Markdig pipeline is synchronous, so a request blocks one thread until it ends (at most `Timeout`), once per content version and diagram. The rendered fragment, including a fallback to the source, is cached until the content changes.
- The admin preview renders without the fragment cache and therefore asks the service on every preview.
- Visitor-facing texts: none. The plugin writes no text of its own.
- No Content Security Policy source is added, because the SVG is part of the page.
